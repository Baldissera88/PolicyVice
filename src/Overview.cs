namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // Where a row of the Overview leads. Kind is tab, setting, ime, filter, event, settings, help, about, history, profile or signin. Arg is a tab id, a
    // setting key, an item ID or a finding kind, depending on Kind. The window turns it into an action.
    public sealed class OverviewLink
    {
        public readonly string Kind, Arg, Text;

        public OverviewLink(string kind, string arg, string text)
        {
            Kind = kind;
            Arg = arg;
            Text = text;
        }
    }

    // One line of a card: a title, a sentence under it, a tag such as "Error" and where it leads.
    public sealed class OverviewRow
    {
        public string Glyph = "info";
        public string Title = "", Detail = "", Tag = "";
        // 2 is red, 1 is amber, 0 is plain.
        public int Level;
        public OverviewLink Link;
    }

    // A titled group of rows. Phase 2 adds cards such as "Since last time" and "Intune profiles with errors".
    public sealed class OverviewCard
    {
        public string Id = "", Title = "";
        public readonly List<OverviewRow> Rows = new List<OverviewRow>();
        // A link under the rows, such as "Show all 14".
        public OverviewLink More;
        // Cards sort by this: 100 Needs a look, 200 Device, 300 Recent MDM errors, 900 Start here. Extra cards pick their own.
        public int Order = 500;
        // How many things the card stands for, when it shows only the first few. 0 when it shows them all.
        public int Count;
    }

    // What the Overview page says, worked out from a snapshot. No window is needed to test it.
    public sealed class OverviewData
    {
        public bool HasData;
        public string Computer = "";
        public int Settings, Mdm, Gpo, Enrollments, Conflicts, Errors, Orphans, Unmanaged, Failed, MdmErrors, NeedAttention;
        public string Headline = "", Lead = "";
        public readonly List<OverviewCard> Cards = new List<OverviewCard>();

        public OverviewCard Card(string id)
        {
            foreach (OverviewCard c in Cards) if (c.Id == id) return c;
            return null;
        }
    }

    // What a card builder gets to work with.
    public sealed class OverviewContext
    {
        public Snapshot Snapshot;
        public DateTime NowUtc;
        public bool Demo, FromFile;
        // What changed since the last saved read. Null when no history is kept for this read (a snapshot file, or history is off).
        public HistorySummary Since;
        // The Entra sign-in, for the sign-in card. SignInOff is the policy that turns sign-in off.
        public bool SignedIn, SignInOff;
    }

    public static class OverviewBuilder
    {
        public const string NeedsLook = "needs", DeviceCard = "device", Errors = "errors", Start = "start";
        public const int MaxListed = 50;

        // Extra cards, such as the ones phase 2 adds. A builder returns null or a card with no rows when it has nothing to say.
        public static readonly List<Func<OverviewContext, OverviewCard>> Extra = new List<Func<OverviewContext, OverviewCard>>();

        public static OverviewData From(OverviewContext ctx)
        {
            OverviewData o = new OverviewData();
            Snapshot s = ctx == null ? null : ctx.Snapshot;
            if (s == null)
            {
                o.Headline = "Nothing read yet";
                o.Lead = "PolicyVice has not read this device yet. Press Refresh.";
                AddStart(o);
                return o;
            }
            o.HasData = true;
            o.Computer = s.Computer ?? "";
            o.Settings = s.Settings.Count;
            o.Mdm = s.CountLayer(Layers.Mdm);
            o.Gpo = s.CountSource(Sources.GroupPolicy);
            o.Enrollments = s.Enrollments.Count;
            o.Conflicts = s.Count(FindingKinds.Conflict);
            o.Errors = s.Count(FindingKinds.Error);
            o.Orphans = s.Count(FindingKinds.Orphan);
            o.Unmanaged = s.Count(FindingKinds.Unmanaged);
            foreach (ImeItem i in s.Intune) if (i != null && i.Failed) o.Failed++;
            o.MdmErrors = CountErrors(s);

            OverviewCard needs = Needs(s, o);
            // A setting counts once, however many findings it has.
            int things = o.Failed;
            foreach (PolicySetting p in s.Settings)
                if (p.Has(FindingKinds.Error) || p.Has(FindingKinds.Conflict) || p.Has(FindingKinds.Orphan) || p.Has(FindingKinds.Unmanaged)) things++;
            o.NeedAttention = things;
            if (things == 0) o.Headline = "Nothing needs a look";
            else o.Headline = things + (things == 1 ? " thing needs a look" : " things need a look");
            o.Lead = Lead(s, o);
            if (needs.Rows.Count > 0) o.Cards.Add(needs);
            o.Cards.Add(Device(s));
            OverviewCard errs = RecentErrors(s, ctx.NowUtc);
            if (errs.Rows.Count > 0) o.Cards.Add(errs);
            foreach (Func<OverviewContext, OverviewCard> b in Extra.ToArray())
            {
                OverviewCard c = null;
                try { c = b(ctx); }
                catch (Exception) { }
                if (c != null && c.Rows.Count > 0) o.Cards.Add(c);
            }
            AddStart(o);
            // A stable sort: cards with the same order keep the order they were added in.
            List<OverviewCard> sorted = new List<OverviewCard>();
            foreach (OverviewCard c in o.Cards)
            {
                int at = sorted.Count;
                while (at > 0 && sorted[at - 1].Order > c.Order) at--;
                sorted.Insert(at, c);
            }
            o.Cards.Clear();
            o.Cards.AddRange(sorted);
            return o;
        }

        static int CountErrors(Snapshot s)
        {
            int n = 0;
            foreach (MdmError e in s.Errors) if (e.Level == "Error") n++;
            return n;
        }

        static string Lead(Snapshot s, OverviewData o)
        {
            StringBuilder b = new StringBuilder();
            b.Append(o.Computer.Length > 0 ? o.Computer + ": " : "");
            b.Append(o.Mdm).Append(o.Mdm == 1 ? " MDM setting" : " MDM settings").Append(", ");
            b.Append(o.Gpo).Append(o.Gpo == 1 ? " Group Policy value" : " Group Policy values").Append(", ");
            b.Append(o.Enrollments).Append(o.Enrollments == 1 ? " enrollment." : " enrollments.");
            if (o.Settings == 0) return "No policy was found on this device.";
            return b.ToString();
        }

        // What the Overview lists first, and how many rows the card shows before it points to the tabs.
        public const int NeedsShown = 6;

        static OverviewCard Needs(Snapshot s, OverviewData o)
        {
            OverviewCard c = new OverviewCard();
            c.Id = NeedsLook;
            c.Title = "Needs a look";
            c.Order = 100;
            List<PolicySetting> errs = new List<PolicySetting>(), conflicts = new List<PolicySetting>();
            foreach (PolicySetting p in s.Settings)
            {
                if (p.Has(FindingKinds.Error)) errs.Add(p);
                else if (p.Has(FindingKinds.Conflict)) conflicts.Add(p);
            }
            Comparison<PolicySetting> byName = delegate (PolicySetting a, PolicySetting b) { return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase); };
            errs.Sort(byName);
            conflicts.Sort(byName);
            List<OverviewRow> all = new List<OverviewRow>();
            foreach (PolicySetting p in errs) all.Add(SettingRow(p, FindingKinds.Error));
            List<ImeItem> failed = new List<ImeItem>();
            foreach (ImeItem i in s.Intune) if (i != null && i.Failed) failed.Add(i);
            failed.Sort(delegate (ImeItem a, ImeItem b) { return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase); });
            foreach (ImeItem i in failed)
            {
                OverviewRow r = new OverviewRow();
                r.Glyph = "apps";
                r.Title = i.DisplayName ?? "";
                r.Detail = (i.Kind ?? "") + (string.IsNullOrEmpty(i.Status) ? "" : " · " + i.Status) + (string.IsNullOrEmpty(i.ErrorCode) ? "" : " · " + i.ErrorCode);
                r.Tag = "Failed";
                r.Level = 2;
                r.Link = new OverviewLink("ime", i.Id, "Open");
                all.Add(r);
            }
            foreach (PolicySetting p in conflicts) all.Add(SettingRow(p, FindingKinds.Conflict));
            if (o.Orphans > 0)
            {
                OverviewRow r = new OverviewRow();
                r.Glyph = "history";
                r.Title = o.Orphans + (o.Orphans == 1 ? " orphan" : " orphans");
                r.Detail = "MDM values that no provider sends any more.";
                r.Level = 1;
                r.Link = new OverviewLink("filter", FindingKinds.Orphan, "Show");
                all.Add(r);
            }
            if (o.Unmanaged > 0)
            {
                OverviewRow r = new OverviewRow();
                r.Glyph = "history";
                r.Title = o.Unmanaged + (o.Unmanaged == 1 ? " unmanaged value" : " unmanaged values");
                r.Detail = "Policy registry values that no GPO and no MDM setting claims, often tattooed.";
                r.Level = 1;
                r.Link = new OverviewLink("filter", FindingKinds.Unmanaged, "Show");
                all.Add(r);
            }
            int n = 0;
            foreach (OverviewRow r in all)
            {
                if (++n > NeedsShown) break;
                c.Rows.Add(r);
            }
            if (all.Count > NeedsShown)
                c.More = new OverviewLink("tab", IdSettingsTab, "The other " + (all.Count - NeedsShown) + " are on the Settings and Intune tabs");
            c.Count = all.Count;
            return c;
        }

        // The tab id the window uses for the Settings tab.
        public const string IdSettingsTab = "settings";

        static OverviewRow SettingRow(PolicySetting p, string kind)
        {
            OverviewRow r = new OverviewRow();
            r.Glyph = "warning";
            r.Title = p.DisplayName;
            string msg = FirstMessage(p, kind);
            r.Detail = (string.IsNullOrEmpty(p.Source) ? "" : p.Source + " · ") + msg;
            r.Tag = kind == FindingKinds.Error && p.Has(FindingKinds.Conflict) ? "Error, conflict" : kind;
            r.Level = 2;
            r.Link = new OverviewLink("setting", p.Key, "Open");
            return r;
        }

        static string FirstMessage(PolicySetting p, string kind)
        {
            foreach (Finding f in p.Findings) if (f.Kind == kind && !string.IsNullOrEmpty(f.Message)) return Txt.Short(f.Message, 220);
            return "";
        }

        static OverviewCard Device(Snapshot s)
        {
            OverviewCard c = new OverviewCard();
            c.Id = DeviceCard;
            c.Title = "This device";
            c.Order = 200;
            DeviceInfo d = s.Device ?? new DeviceInfo();
            string join = d.Get("Join type");
            string tenant = d.Get("Tenant name");
            string tenantId = d.Get("Tenant ID");
            if (!string.IsNullOrEmpty(join))
                c.Rows.Add(Row("device", "Join type", join, string.IsNullOrEmpty(tenant) ? tenantId : tenant + (string.IsNullOrEmpty(tenantId) ? "" : " · " + tenantId)));
            string enr = d.Get("Intune enrollment");
            if (!string.IsNullOrEmpty(enr))
            {
                string user = d.Get("Enrolled user");
                c.Rows.Add(Row("sync", "Intune enrollment", enr, string.IsNullOrEmpty(user) ? null : "Enrolled by " + user));
            }
            string ok = d.Get("Last successful sync"), tried = d.Get("Last sync attempt");
            if (!string.IsNullOrEmpty(ok) || !string.IsNullOrEmpty(tried))
                c.Rows.Add(Row("clock", "Last successful sync", ok ?? "Never", !string.IsNullOrEmpty(tried) && tried != ok ? "Last attempt " + tried : null));
            c.Rows.Add(Row("settings", "MDMWinsOverGP", s.MdmWinsOverGp ? "On" : "Off", s.MdmWinsOverGp ? "MDM wins when MDM and Group Policy set the same setting." : "Group Policy wins when MDM and Group Policy set the same setting."));
            c.More = new OverviewLink("tab", "device", "All device details");
            return c;
        }

        static OverviewRow Row(string glyph, string title, string value, string detail)
        {
            OverviewRow r = new OverviewRow();
            r.Glyph = glyph;
            r.Title = title;
            r.Tag = value ?? "";
            r.Detail = detail ?? "";
            return r;
        }

        static OverviewCard RecentErrors(Snapshot s, DateTime nowUtc)
        {
            OverviewCard c = new OverviewCard();
            c.Id = Errors;
            c.Title = "Recent MDM errors";
            c.Order = 300;
            List<MdmError> list = new List<MdmError>(s.Errors);
            list.Sort(delegate (MdmError a, MdmError b) { return b.Time.CompareTo(a.Time); });
            int n = 0;
            foreach (MdmError e in list)
            {
                if (++n > 5) break;
                OverviewRow r = new OverviewRow();
                r.Glyph = "warning";
                r.Title = string.IsNullOrEmpty(e.Setting) ? "Event " + e.EventId.ToString(CultureInfo.InvariantCulture) : e.Setting;
                DateTime utc = e.Time.Kind == DateTimeKind.Utc ? e.Time : e.Time.ToUniversalTime();
                r.Detail = (e.Result ?? Txt.Short(e.Message, 160)) + " · " + Times.Ago(utc, nowUtc);
                r.Tag = e.Level ?? "";
                r.Level = e.Level == "Error" ? 2 : 1;
                r.Link = new OverviewLink("event", e.Time.Ticks.ToString(CultureInfo.InvariantCulture) + "|" + e.EventId, "Open");
                c.Rows.Add(r);
            }
            if (list.Count > 5) c.More = new OverviewLink("tab", "events", "Show all " + list.Count);
            return c;
        }

        static void AddStart(OverviewData o)
        {
            OverviewCard c = new OverviewCard();
            c.Id = Start;
            c.Title = "Start here";
            c.Order = 900;
            OverviewRow find = new OverviewRow();
            find.Glyph = "info";
            find.Title = "What the findings mean";
            find.Detail = "Conflict: MDM and Group Policy both set it. Error: Windows logged a failure applying it. Orphan: an MDM value that no provider sends any more. Unmanaged: a policy registry value that no GPO or MDM setting claims.";
            c.Rows.Add(find);
            OverviewRow help = new OverviewRow();
            help.Glyph = "help";
            help.Title = "Help";
            help.Detail = "Report a problem, suggest a feature, tell the author you use PolicyVice, or read about PolicyVice and the command line.";
            help.Link = new OverviewLink("help", null, "Help");
            c.Rows.Add(help);
            OverviewRow set = new OverviewRow();
            set.Glyph = "settings";
            set.Title = "Settings";
            set.Detail = "The theme, how many days of MDM events are read, sign-in for names from Intune, updates and where LogVice is.";
            set.Link = new OverviewLink("settings", null, "Settings");
            c.Rows.Add(set);
            o.Cards.Add(c);
        }

        // A short text that changes when the page would say something different, so it is not built again for nothing.
        public static string Signature(OverviewData o)
        {
            StringBuilder b = new StringBuilder(o.Headline + "|" + o.Lead + "|" + o.HasData);
            foreach (OverviewCard c in o.Cards)
            {
                b.Append('#').Append(c.Id).Append(c.More != null ? c.More.Text : "");
                foreach (OverviewRow r in c.Rows) b.Append(';').Append(r.Title).Append('|').Append(r.Detail).Append('|').Append(r.Tag).Append(r.Level);
            }
            return b.ToString();
        }
    }

    // Where the user was: a tab and maybe the item selected on it.
    public sealed class NavEntry
    {
        public string Tab;
        public string Key;

        public NavEntry(string tab, string key)
        {
            Tab = tab;
            Key = key;
        }

        public bool Same(NavEntry o)
        {
            return o != null && string.Equals(o.Tab ?? "", Tab ?? "", StringComparison.Ordinal) && string.Equals(o.Key ?? "", Key ?? "", StringComparison.Ordinal);
        }
    }

    // Back and Forward, like a browser: a new place cuts off what was forward.
    public sealed class NavHistory
    {
        public const int Max = 50;
        readonly List<NavEntry> list = new List<NavEntry>();
        int at = -1;

        public NavEntry Current
        {
            get { return at >= 0 ? list[at] : null; }
        }

        public bool CanBack { get { return at > 0; } }
        public bool CanForward { get { return at >= 0 && at < list.Count - 1; } }
        public int Count { get { return list.Count; } }

        public void Go(NavEntry e)
        {
            if (e == null || (Current != null && Current.Same(e))) return;
            if (at < list.Count - 1) list.RemoveRange(at + 1, list.Count - at - 1);
            list.Add(e);
            if (list.Count > Max) list.RemoveAt(0);
            at = list.Count - 1;
        }

        public NavEntry Back()
        {
            if (!CanBack) return null;
            return list[--at];
        }

        public NavEntry Forward()
        {
            if (!CanForward) return null;
            return list[++at];
        }
    }
}
