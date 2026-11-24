namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // The sign-in cards of the Overview, the Intune state on a snapshot, the profile filter, the catalog lookup and the demo profiles.
    public static class Phase2Tests
    {
        static readonly DateTime Now = new DateTime(2026, 11, 25, 9, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Views();
            State();
            Filter();
            LookupText();
            Demo();
            Baseline();
            Cards();
            Catalog();
        }

        static void Catalog()
        {
            T.Equal(SettingsCatalog.Names, SettingsCatalog.Find("account").Page, "the account row is under Names and sign-in");
            T.Equal(SettingsCatalog.Names, SettingsCatalog.Find("stayin").Page, "Stay signed in is under Names and sign-in");
            T.Check(SettingsCatalog.Find("history").Resettable, "the history switch can be reset");
            MemorySettingStore store = new MemorySettingStore();
            store.Set("KeepHistory", "0");
            T.Equal(1, SettingsCatalog.ChangedOn(SettingsCatalog.Data, store).Count, "turning history off marks Data and privacy");
            T.Check(SettingsCatalog.Find("needsnames").More.Contains("DeviceManagementManagedDevices.Read.All"), "What you need names the managed devices permission");
            foreach (string p in SignInConfig.Permissions)
                T.Check(SettingsCatalog.Find("clientid").More.Contains(p), "the client ID text names " + p);
        }

        static PolicySetting Setting(string area, string name, string value)
        {
            PolicySetting p = new PolicySetting();
            p.Layer = Layers.Mdm;
            p.Scope = "Device";
            p.Area = area;
            p.Name = name;
            p.Value = value;
            p.Source = Sources.Intune;
            p.CspUri = "./Device/Vendor/MSFT/Policy/Config/" + area + "/" + name;
            return p;
        }

        static Snapshot Snap()
        {
            Snapshot s = new Snapshot();
            s.Computer = "CONTOSO-LT0417";
            s.TakenUtc = Now;
            s.Settings.Add(Setting("Defender", "AllowRealtimeMonitoring", "1"));
            s.Settings.Add(Setting("Defender", "CloudBlockLevel", "2"));
            s.Settings.Add(Setting("Update", "ConfigureDeadlineForQualityUpdates", "2"));
            s.Settings.Add(Setting("WindowsLogon", "HideFastUserSwitching", "1"));
            s.Device = new DeviceInfo();
            s.Device.Add("MDM", "Intune device ID", "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a");
            return s;
        }

        static OverviewContext Ctx(Snapshot s)
        {
            OverviewContext c = new OverviewContext();
            c.Snapshot = s;
            c.NowUtc = Now;
            return c;
        }

        static void Views()
        {
            Snapshot s = Snap();
            T.Equal("", ProfileView.Column(s.Settings[0]), "no profile: empty column");
            DemoIntune.Build(s, Now, "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a", "3f9e2c41-7b6a-4d58-a1e3-52c7d9f0b8a6");
            T.Equal("Windows - Defender baseline", ProfileView.Column(s.Settings[0]).Replace("2 profiles: Endpoint security - Antivirus, ", "").Replace("2 profiles: ", ""), "the column names the profile");
            T.Check(ProfileView.Column(s.Settings[0]).StartsWith("2 profiles: "), "two profiles: the column says how many first");
            T.Equal("Custom - Sign-in screen", ProfileView.Column(s.Settings[3]), "a custom profile sets the logon setting");
        }

        static void State()
        {
            Snapshot s = Snap();
            T.Check(!IntuneState.Has(s), "a new snapshot has no Intune data");
            DemoIntune.Build(s, Now, "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a", null);
            T.Check(IntuneState.Has(s), "the demo read puts Intune data on the snapshot");
            int twice = 0;
            foreach (PolicySetting p in s.Settings) if (p.Has(FindingKinds.SetTwice)) twice++;
            T.Equal(2, twice, "two settings are set by two profiles");
            // Reading again does not double the findings.
            DemoIntune.Build(s, Now, "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a", null);
            int findings = 0;
            foreach (Finding f in s.Settings[1].Findings) if (f.Kind == FindingKinds.SetTwice) findings++;
            T.Equal(1, findings, "a second apply keeps one Set twice finding");
            T.Check(ProfileMatcher.ValuesDiffer(s.Settings[1]), "the cloud block level is set to two values");
            T.Check(!ProfileMatcher.ValuesDiffer(s.Settings[0]), "the real-time monitoring value is the same in both profiles");

            List<InfoItem> items = IntuneState.DeviceItems(s);
            bool intune = false, local = false;
            foreach (InfoItem i in items)
            {
                if (i.Group == "Intune (Graph)") intune = true;
                if (i.Group == "MDM") local = true;
            }
            T.Check(intune && local, "the device items hold the local and the Intune group");
            T.Equal(1, s.Device.Items.Count, "the local device items are not changed");

            IntuneState.Clear(s);
            T.Check(!IntuneState.Has(s), "Clear removes the Intune data");
            T.Check(!s.Settings[1].Has(FindingKinds.SetTwice) && s.Settings[1].Profiles.Count == 0, "Clear removes the profiles and the findings of a setting");

            Snapshot unread = Snap();
            T.Equal("Not read from Intune.", IntuneState.ReadText(unread, false, Now), "not read, signed out");
            T.Equal("Reading from Intune…", IntuneState.ReadText(unread, true, Now), "not read, signed in");
            unread.IntuneReadUtc = Now.AddMinutes(-1);
            T.Equal("Read from Intune just now.", IntuneState.ReadText(unread, true, Now), "read a minute ago");
            unread.IntuneReadUtc = Now.AddDays(-2);
            T.Check(IntuneState.ReadText(unread, false, Now).StartsWith("Saved read from Intune, ") && IntuneState.ReadText(unread, false, Now).EndsWith("Sign in to read again."), "saved read, signed out");
        }

        static void Filter()
        {
            Snapshot s = Snap();
            DemoIntune.Build(s, Now, "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a", null);
            List<IntuneProfile> all = s.IntuneProfiles;
            T.Equal(8, all.Count, "the demo has eight profiles");
            List<IntuneProfile> shown = ProfileView.Filter(all, null, null, false);
            T.Equal(DemoIntune.UpdateId, shown[0].Id, "an error comes first");
            T.Equal(DemoIntune.AntivirusId, shown[1].Id, "then a conflict");
            T.Equal(2, ProfileView.Filter(all, null, null, true).Count, "problems only");
            T.Equal(1, ProfileView.Filter(all, "onedrive", null, false).Count, "words in the name");
            T.Equal(1, ProfileView.Filter(all, "ring broad", null, false).Count, "words in any order");
            T.Equal(2, ProfileView.Filter(all, null, ProfileKinds.Template, false).Count, "one kind");
            T.Equal(0, ProfileView.Filter(all, "onedrive", ProfileKinds.Custom, false).Count, "name and kind together");
            T.Equal(0, ProfileView.Filter(null, "a", null, false).Count, "null list");
            T.Check(ProfileView.Kinds(all).Contains(ProfileKinds.AdministrativeTemplate), "the kinds list has every kind");
            T.Equal(2, ProfileView.Problems(s), "two profiles have a problem");

            List<PolicySetting> mine = ProfileView.SettingsOf(s, DemoIntune.AntivirusId);
            T.Equal(2, mine.Count, "the antivirus profile sets two settings here");
            T.Equal(2, ProfileView.SettingsOf(s, "{" + DemoIntune.AntivirusId.ToUpperInvariant() + "}").Count, "the profile ID may have braces and capitals");
            T.Equal(0, ProfileView.SettingsOf(s, null).Count, "no ID, no settings");
            foreach (IntuneProfile p in all)
                if (p.Id == DemoIntune.AntivirusId) T.Equal(2, p.MatchedSettings, "the matched count is on the profile");
        }

        static void LookupText()
        {
            CspCatalog cat = CspCatalog.Embedded();
            List<CspEntry> hits = cat.Search("AllowRealtimeMonitoring", 3);
            T.Check(hits.Count > 0 && hits[0].Name == "AllowRealtimeMonitoring", "the lookup finds Defender AllowRealtimeMonitoring first");
            CspEntry e = hits[0];
            string uris = Lookup.Uris(e);
            T.Check(uris.Contains("./Device/Vendor/MSFT/Policy/Config/Defender/AllowRealtimeMonitoring"), "the CSP URI has the device form");
            bool hasName = false, hasValues = false;
            foreach (KeyValuePair<string, string> f in Lookup.Fields(e))
            {
                if (f.Key == "Name" && f.Value == "Defender/AllowRealtimeMonitoring") hasName = true;
                if (f.Key == "Values") hasValues = true;
            }
            T.Check(hasName, "the fields have the name");
            T.Check(hasValues, "the fields list the values");
            Snapshot s = Snap();
            T.Equal(1, Lookup.OnDevice(s, e).Count, "the setting is on this device");
            T.Check(Lookup.OnDeviceText(s, e).StartsWith("Set on this device: 1"), "the sentence has the value");
            T.Equal("This device has not been read yet.", Lookup.OnDeviceText(null, e), "no snapshot");
            T.Check(Lookup.OnDeviceText(new Snapshot(), e).StartsWith("Not set"), "an empty device does not have it");
            string text = Lookup.Explain(cat, "AllowRealtimeMonitoring", null);
            T.Check(text != null && text.Contains("CSP URI:") && text.Contains("Group Policy:"), "Explain writes the fields");
            T.Check(!text.Contains("On this device"), "Explain without a device says nothing about it");
            T.Check(Lookup.Explain(cat, "zzzz no such setting qqqq", null) == null, "Explain returns null when nothing is found");
            T.Check(Lookup.Explain(cat, "   ", null) == null, "an empty question finds nothing");
            T.Check(Lookup.Explain(cat, "AllowRealtimeMonitoring", s).Contains("On this device: Set on this device"), "Explain with a device says if it is set");
        }

        static void Demo()
        {
            Snapshot s = Snap();
            IntuneResult r = DemoIntune.Build(s, Now, "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a", "3f9e2c41-7b6a-4d58-a1e3-52c7d9f0b8a6");
            T.Equal("compliant", r.Device.ComplianceState, "the demo device is compliant");
            T.Check(r.Device.LastSyncUtc > Now.AddHours(-1), "the demo dates follow the clock given");
            int err = 0, conflict = 0;
            foreach (IntuneProfile p in r.Profiles) { if (p.State == ProfileStates.Error) err++; if (p.State == ProfileStates.Conflict) conflict++; }
            T.Equal(1, err, "one profile has an error");
            T.Equal(1, conflict, "one profile has a conflict");
            T.Equal(DemoIntune.UpdateId, ProfileMatcherId(s, 2), "the update deadline setting belongs to the update ring");
        }

        static string ProfileMatcherId(Snapshot s, int index)
        {
            return s.Settings[index].Profiles.Count > 0 ? s.Settings[index].Profiles[0].ProfileId : null;
        }

        static void Baseline()
        {
            string dir = Path.Combine(Path.GetTempPath(), "policyvice-p2-" + Guid.NewGuid().ToString("N"));
            try
            {
                History h = new History(dir);
                HistoryEntry e;
                T.Check(h.Newest(out e) == null && e == null, "no history, no baseline");
                Snapshot a = Snap();
                a.TakenUtc = Now.AddDays(-1);
                T.Check(h.SaveIfChanged(a, Now.AddDays(-1)) != null, "the first read is saved");
                Snapshot b = Snap();
                b.Settings[0].Value = "0";
                b.Settings.RemoveAt(3);
                Snapshot last = h.Newest(out e);
                T.Check(last != null && e != null, "the newest read loads");
                HistorySummary sum = History.Compare(last, e.TakenUtc, b);
                T.Check(sum.HasPrevious && sum.Changed == 1 && sum.Removed == 1, "compare counts a change and a removal");
                T.Check(!History.Compare(null, Now, b).HasPrevious, "no earlier read, no summary");
                // SinceLast is the same as Compare with the newest.
                T.Equal(sum.Text, h.SinceLast(b).Text, "SinceLast and Compare agree");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        static void Cards()
        {
            OverviewExtras.Register();
            OverviewExtras.Register();
            int n = 0;
            foreach (Func<OverviewContext, OverviewCard> f in OverviewBuilder.Extra) if (f == (Func<OverviewContext, OverviewCard>)OverviewExtras.Since) n++;
            T.Equal(1, n, "Register twice adds the cards once");

            // Signed out, nothing saved: the sign-in card.
            Snapshot s = Snap();
            OverviewContext c = Ctx(s);
            OverviewData o = OverviewBuilder.From(c);
            OverviewCard card = o.Card(OverviewExtras.SignInCard);
            T.Check(card != null && card.Rows[0].Link.Kind == "signin", "signed out: the sign-in card links to signin");
            T.Check(card.Rows[0].Detail.StartsWith("PolicyVice signs in read-only"), "no saved read: the card says what signing in gives");
            T.Check(o.Card(OverviewExtras.ProfilesCard) == null, "no profiles, no profile card");
            T.Check(o.Card(OverviewExtras.SinceCard) == null, "no history, no since card");
            c.SignedIn = true;
            T.Check(OverviewBuilder.From(c).Card(OverviewExtras.SignInCard) == null, "signed in: no sign-in card");
            c.SignedIn = false;
            c.SignInOff = true;
            T.Check(OverviewBuilder.From(c).Card(OverviewExtras.SignInCard) == null, "policy: no sign-in card");
            c.SignInOff = false;
            c.FromFile = true;
            T.Check(OverviewBuilder.From(c).Card(OverviewExtras.SignInCard) == null, "a snapshot file: no sign-in card");

            // With profiles that were saved: the card says so and the profile card shows the problems.
            DemoIntune.Build(s, Now, "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a", null);
            c = Ctx(s);
            o = OverviewBuilder.From(c);
            T.Check(o.Card(OverviewExtras.SignInCard).Rows[0].Detail.StartsWith("The profiles shown are the ones saved on"), "saved read: the card says when");
            card = o.Card(OverviewExtras.ProfilesCard);
            T.Equal("Intune profiles with problems", card.Title, "profile card title");
            T.Equal(130, card.Order, "problems put the card up");
            T.Equal(2, card.Count, "two problem profiles");
            T.Equal(2, CountLevel(card, 2, 1), "an error row and a conflict row");
            T.Equal("profile", card.Rows[0].Link.Kind, "a profile row links to the profile");
            T.Equal(DemoIntune.UpdateId, card.Rows[0].Link.Arg, "the error comes first");
            bool twiceRow = false;
            foreach (OverviewRow r in card.Rows) if (r.Tag == FindingKinds.SetTwice && r.Link.Kind == "filter") twiceRow = true;
            T.Check(twiceRow, "a row for the settings set twice");
            s.IntuneProblems.Add("Scripts could not be read (HTTP 403).");
            T.Check(OverviewBuilder.From(c).Card(OverviewExtras.ProfilesCard).Rows[card.Rows.Count].Tag == "Partly read", "a read that was not complete is said");

            // No problem: a short note lower down.
            foreach (IntuneProfile p in s.IntuneProfiles) { p.State = ProfileStates.Succeeded; p.StateText = "Succeeded"; }
            IntuneState.RemoveSetTwice(s);
            s.IntuneProblems.Clear();
            c.SignedIn = true;
            card = OverviewBuilder.From(c).Card(OverviewExtras.ProfilesCard);
            T.Equal(260, card.Order, "no problem: the card goes down");
            T.Equal("8 profiles apply, none with a problem", card.Rows[0].Title, "no problem: the note");

            // Since last time.
            c = Ctx(s);
            c.Since = new HistorySummary();
            card = OverviewBuilder.From(c).Card(OverviewExtras.SinceCard);
            T.Check(card != null && card.Rows[0].Title == "This is the first read PolicyVice saved", "no earlier read: first read note");
            Snapshot before = Snap();
            before.TakenUtc = Now.AddDays(-1);
            Snapshot after = Snap();
            after.Settings[0].Value = "0";
            after.Settings.Add(Setting("Privacy", "LetAppsAccessCamera", "0"));
            c.Snapshot = after;
            c.Since = History.Compare(before, Now.AddDays(-1), after);
            card = OverviewBuilder.From(c).Card(OverviewExtras.SinceCard);
            T.Equal("2 changes", card.Rows[0].Title, "two changes");
            T.Equal("history", card.Rows[0].Link.Kind, "the head row opens the changes");
            T.Equal(3, card.Rows.Count, "one head row and a row for each change");
            bool toSetting = false;
            foreach (OverviewRow r in card.Rows) if (r.Link != null && r.Link.Kind == "setting" && r.Link.Arg == after.Settings[0].Key) toSetting = true;
            T.Check(toSetting, "a change row opens the setting");
            c.Since = History.Compare(before, Now.AddDays(-1), before);
            card = OverviewBuilder.From(c).Card(OverviewExtras.SinceCard);
            T.Equal("Nothing changed", card.Rows[0].Title, "no change");
            T.Check(card.Rows[0].Link == null, "nothing to open when nothing changed");
            c.FromFile = true;
            T.Check(OverviewBuilder.From(c).Card(OverviewExtras.SinceCard) == null, "a snapshot file has no history card");
        }

        static int CountLevel(OverviewCard card, params int[] levels)
        {
            int n = 0;
            foreach (OverviewRow r in card.Rows)
                foreach (int l in levels) if (r.Level == l && r.Link != null && r.Link.Kind == "profile") { n++; break; }
            return n;
        }
    }
}
