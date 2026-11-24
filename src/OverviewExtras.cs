namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The cards that come with the history and the Intune sign-in: since last time, Intune profiles and the sign-in prompt.
    // Their links use these kinds: history (the changes since last time), profile (an Intune profile, by ID), signin, and
    // the kinds the Overview already has.
    public static class OverviewExtras
    {
        public const string SinceCard = "since", ProfilesCard = "profiles", SignInCard = "signin";
        public const int MaxChanges = 5, MaxProfiles = 5;
        static bool registered;

        // Adds the three cards to the Overview. Calling it again does nothing.
        public static void Register()
        {
            if (registered) return;
            registered = true;
            OverviewBuilder.Extra.Add(Since);
            OverviewBuilder.Extra.Add(Profiles);
            OverviewBuilder.Extra.Add(SignIn);
        }

        public static OverviewCard Since(OverviewContext ctx)
        {
            if (ctx == null || ctx.Since == null || ctx.FromFile) return null;
            HistorySummary h = ctx.Since;
            OverviewCard c = new OverviewCard();
            c.Id = SinceCard;
            c.Title = "Since last time";
            c.Order = 150;
            OverviewRow head = new OverviewRow();
            head.Glyph = "history";
            if (!h.HasPrevious)
            {
                head.Title = "This is the first read PolicyVice saved";
                head.Detail = "It keeps the reads of the last 30 days on this PC. The next read shows what changed.";
                c.Rows.Add(head);
                return c;
            }
            head.Title = h.Total == 0 ? "Nothing changed" : h.Total + (h.Total == 1 ? " change" : " changes");
            head.Detail = h.Text;
            head.Level = h.Total == 0 ? 0 : 1;
            head.Tag = h.Total == 0 ? "" : "Changed";
            if (h.Total > 0) head.Link = new OverviewLink("history", null, "Open in Changes");
            c.Rows.Add(head);
            int shown = 0;
            foreach (Change ch in h.Changes)
            {
                if (shown >= MaxChanges) break;
                OverviewRow r = new OverviewRow();
                r.Glyph = "settings";
                r.Title = ch.Setting;
                r.Detail = ChangeText(ch);
                r.Tag = ch.Kind;
                string key = KeyOf(ctx.Snapshot, ch);
                if (key != null) r.Link = new OverviewLink("setting", key, "Open");
                c.Rows.Add(r);
                shown++;
            }
            if (h.Changes.Count > shown) c.More = new OverviewLink("history", null, "Show all " + h.Changes.Count + " changes");
            c.Count = h.Changes.Count;
            return c;
        }

        static string ChangeText(Change ch)
        {
            if (ch.Kind == Differ.Added) return "Now " + Show(ch.NewValue) + (string.IsNullOrEmpty(ch.NewSource) ? "" : " from " + ch.NewSource);
            if (ch.Kind == Differ.Removed) return "Was " + Show(ch.OldValue) + (string.IsNullOrEmpty(ch.OldSource) ? "" : " from " + ch.OldSource);
            if (ch.OldValue == ch.NewValue && ch.OldSource != ch.NewSource) return "Source " + ch.OldSource + " to " + ch.NewSource;
            return Show(ch.OldValue) + " to " + Show(ch.NewValue);
        }

        static string Show(string v)
        {
            if (string.IsNullOrEmpty(v)) return "(empty)";
            return Txt.Short(Names.AdmxValue(v) ?? v, 60);
        }

        // The key of the setting a change is about, when this device still has it.
        public static string KeyOf(Snapshot snap, Change ch)
        {
            if (snap == null || ch == null) return null;
            foreach (PolicySetting p in snap.Settings)
                if (p.Layer == ch.Layer && string.Equals(p.Area, ch.Area, StringComparison.OrdinalIgnoreCase) && string.Equals(p.Name, ch.Name, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrEmpty(ch.Scope) || p.Scope == ch.Scope)) return p.Key;
            return null;
        }

        public static OverviewCard Profiles(OverviewContext ctx)
        {
            Snapshot s = ctx == null ? null : ctx.Snapshot;
            if (s == null || s.IntuneProfiles == null || s.IntuneProfiles.Count == 0) return null;
            OverviewCard c = new OverviewCard();
            c.Id = ProfilesCard;
            c.Title = "Intune profiles";
            List<IntuneProfile> bad = new List<IntuneProfile>();
            foreach (IntuneProfile p in s.IntuneProfiles) if (p.IsProblem) bad.Add(p);
            IntuneReport.SortForDisplay(bad);
            // With problems the card goes up beside Needs a look. Without, it is a short note lower down.
            c.Order = bad.Count > 0 ? 130 : 260;
            int n = s.IntuneProfiles.Count;
            if (bad.Count == 0)
            {
                OverviewRow ok = new OverviewRow();
                ok.Glyph = "accept";
                ok.Title = n + (n == 1 ? " profile applies" : " profiles apply") + ", none with a problem";
                ok.Detail = IntuneState.ReadText(s, ctx.SignedIn, ctx.NowUtc);
                ok.Link = new OverviewLink("tab", "profiles", "Open");
                c.Rows.Add(ok);
            }
            else
            {
                c.Title = "Intune profiles with problems";
                for (int i = 0; i < bad.Count && i < MaxProfiles; i++)
                {
                    IntuneProfile p = bad[i];
                    OverviewRow r = new OverviewRow();
                    r.Glyph = "warning";
                    r.Title = p.Name;
                    r.Detail = p.Kind + (p.MatchedSettings > 0 ? ", " + p.MatchedSettings + (p.MatchedSettings == 1 ? " setting on this device" : " settings on this device") : "")
                        + (ProfileView.LastReport(p).Length > 0 ? ", last report " + ProfileView.LastReport(p) : "");
                    r.Tag = p.StateText;
                    r.Level = p.State == ProfileStates.Error ? 2 : 1;
                    r.Link = new OverviewLink("profile", p.Id, "Open");
                    c.Rows.Add(r);
                }
                if (bad.Count > MaxProfiles) c.More = new OverviewLink("tab", "profiles", "All " + n + " profiles");
                c.Count = bad.Count;
            }
            int twice = 0;
            foreach (PolicySetting p in s.Settings) if (p.Has(FindingKinds.SetTwice)) twice++;
            if (twice > 0)
            {
                OverviewRow r = new OverviewRow();
                r.Glyph = "warning";
                r.Title = twice + (twice == 1 ? " setting is set by two profiles" : " settings are set by two or more profiles");
                r.Detail = "Intune does not say which one wins when the values differ. Check that the profiles agree.";
                r.Tag = FindingKinds.SetTwice;
                r.Level = 1;
                r.Link = new OverviewLink("filter", FindingKinds.SetTwice, "Show");
                c.Rows.Add(r);
            }
            if (s.IntuneProblems != null && s.IntuneProblems.Count > 0)
            {
                OverviewRow r = new OverviewRow();
                r.Glyph = "shield";
                r.Title = "Not everything could be read from Intune";
                r.Detail = Txt.Short(string.Join(" ", s.IntuneProblems.ToArray()), 240);
                r.Tag = "Partly read";
                r.Level = 1;
                c.Rows.Add(r);
            }
            return c;
        }

        public static OverviewCard SignIn(OverviewContext ctx)
        {
            if (ctx == null || ctx.SignedIn || ctx.SignInOff || ctx.FromFile || ctx.Snapshot == null) return null;
            OverviewCard c = new OverviewCard();
            c.Id = SignInCard;
            c.Title = "Intune";
            c.Order = 250;
            OverviewRow r = new OverviewRow();
            r.Glyph = "contact";
            bool saved = ctx.Snapshot.IntuneReadUtc.Year > 2000;
            r.Title = "Sign in to see which Intune profile sets each setting";
            r.Detail = saved
                ? "The profiles shown are the ones saved on " + ctx.Snapshot.IntuneReadUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ". Signing in reads them again, and the device and the names of apps and scripts."
                : "PolicyVice signs in read-only with your own account, then shows the profiles that apply to this device, the device as Intune sees it and the names of apps and scripts.";
            r.Link = new OverviewLink("signin", null, "Sign in");
            c.Rows.Add(r);
            return c;
        }
    }
}
