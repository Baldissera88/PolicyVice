namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class OverviewTests
    {
        public static void Run()
        {
            Empty();
            Counts();
            Cap();
            Extra();
            Nav();
        }

        static PolicySetting Setting(string name, params string[] kinds)
        {
            PolicySetting p = new PolicySetting();
            p.Layer = Layers.Mdm;
            p.Name = name;
            p.Source = Sources.Intune;
            foreach (string k in kinds) p.Findings.Add(new Finding(k, "Contoso " + k));
            return p;
        }

        static Snapshot Snap()
        {
            Snapshot s = new Snapshot();
            s.Computer = "CONTOSO-PC-01";
            s.TakenUtc = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
            return s;
        }

        static OverviewContext Ctx(Snapshot s)
        {
            OverviewContext c = new OverviewContext();
            c.Snapshot = s;
            c.NowUtc = new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);
            return c;
        }

        static void Empty()
        {
            OverviewData o = OverviewBuilder.From(Ctx(null));
            T.Check(!o.HasData, "no snapshot: no data");
            T.Equal("Nothing read yet", o.Headline, "no snapshot: the headline says so");
            T.Check(o.Card(OverviewBuilder.Start) != null, "no snapshot: the start card is still there");
            o = OverviewBuilder.From(null);
            T.Check(!o.HasData, "a null context does not throw");
            o = OverviewBuilder.From(Ctx(Snap()));
            T.Equal("Nothing needs a look", o.Headline, "an empty snapshot needs nothing");
            T.Check(o.Card(OverviewBuilder.NeedsLook) == null, "no needs card without findings");
            T.Check(o.Card(OverviewBuilder.DeviceCard) != null, "the device card is always there");
        }

        static void Counts()
        {
            Snapshot s = Snap();
            s.Settings.Add(Setting("A", FindingKinds.Error, FindingKinds.Conflict));
            s.Settings.Add(Setting("B", FindingKinds.Conflict));
            s.Settings.Add(Setting("C", FindingKinds.Orphan));
            s.Settings.Add(Setting("D"));
            OverviewData o = OverviewBuilder.From(Ctx(s));
            T.Equal(4, o.Settings, "all settings are counted");
            T.Equal(2, o.Conflicts, "two conflicts");
            T.Equal(1, o.Errors, "one error");
            T.Equal(3, o.NeedAttention, "a setting with two findings counts once");
            T.Equal("3 things need a look", o.Headline, "the headline");
            s.Settings.RemoveRange(1, 3);
            T.Equal("1 thing needs a look", OverviewBuilder.From(Ctx(s)).Headline, "one thing, singular");
            OverviewCard needs = OverviewBuilder.From(Ctx(s)).Card(OverviewBuilder.NeedsLook);
            T.Check(needs != null && needs.Rows.Count == 1, "one row in the needs card");
            T.Check(needs.Order < OverviewBuilder.From(Ctx(s)).Card(OverviewBuilder.DeviceCard).Order, "needs come before the device");
            T.Check(OverviewBuilder.Signature(OverviewBuilder.From(Ctx(s))).Length > 0, "a signature for change detection");
        }

        static void Cap()
        {
            Snapshot s = Snap();
            for (int i = 0; i < 10; i++) s.Settings.Add(Setting("Setting " + i, FindingKinds.Error));
            OverviewCard c = OverviewBuilder.From(Ctx(s)).Card(OverviewBuilder.NeedsLook);
            T.Equal(OverviewBuilder.NeedsShown, c.Rows.Count, "the card shows six rows");
            T.Check(c.More != null && c.More.Text.Contains("4"), "the link says how many more");
        }

        static void Extra()
        {
            int before = OverviewBuilder.Extra.Count;
            try
            {
                OverviewBuilder.Extra.Add(delegate (OverviewContext x)
                {
                    OverviewCard c = new OverviewCard();
                    c.Id = "late";
                    c.Title = "Late";
                    c.Order = 1000;
                    OverviewRow r = new OverviewRow(); r.Title = "Row";
                    c.Rows.Add(r);
                    return c;
                });
                OverviewBuilder.Extra.Add(delegate (OverviewContext x)
                {
                    OverviewCard c = new OverviewCard();
                    c.Id = "early";
                    c.Title = "Early";
                    c.Order = 50;
                    OverviewRow r = new OverviewRow(); r.Title = "Row";
                    c.Rows.Add(r);
                    return c;
                });
                OverviewBuilder.Extra.Add(delegate (OverviewContext x) { throw new InvalidOperationException("broken"); });
                OverviewBuilder.Extra.Add(delegate (OverviewContext x) { return new OverviewCard(); });
                OverviewData o = OverviewBuilder.From(Ctx(Snap()));
                T.Equal("early", o.Cards[0].Id, "an extra card sorts by Order");
                T.Equal("late", o.Cards[o.Cards.Count - 1].Id, "and the last one goes last");
                T.Equal(o.Cards.Count, new HashSet<OverviewCard>(o.Cards).Count, "a failing or empty builder adds nothing");
            }
            finally { while (OverviewBuilder.Extra.Count > before) OverviewBuilder.Extra.RemoveAt(OverviewBuilder.Extra.Count - 1); }
        }

        static void Nav()
        {
            NavHistory h = new NavHistory();
            T.Check(!h.CanBack && !h.CanForward && h.Back() == null && h.Forward() == null, "nothing to go back to at first");
            h.Go(new NavEntry("overview", null));
            h.Go(new NavEntry("settings", "a"));
            h.Go(new NavEntry("settings", "a"));
            T.Equal(2, h.Count, "the same place twice is one");
            h.Go(new NavEntry("settings", "b"));
            T.Check(h.CanBack && !h.CanForward, "back, not forward");
            NavEntry e = h.Back();
            T.Equal("a", e.Key, "back goes to the place before");
            T.Check(h.CanForward, "forward is possible after back");
            h.Go(new NavEntry("registry", null));
            T.Check(!h.CanForward, "a new place cuts off forward");
            T.Equal(3, h.Count, "and removes b");
            for (int i = 0; i < 80; i++) h.Go(new NavEntry("settings", "m" + i));
            T.Equal(NavHistory.Max, h.Count, "the history is limited");
            T.Equal("m79", h.Current.Key, "the newest is current");
        }
    }
}
