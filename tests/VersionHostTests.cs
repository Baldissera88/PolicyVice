namespace PolicyVice.Tests
{
    using System;
    using System.IO;
    using Vice.Shared;

    // PolicyVice's side of the version card: the updater's answers in the card's words, what Update installs, the quiet
    // places, the pictures, and that the Start page shows the card.
    public static class VersionHostTests
    {
        public static void Run()
        {
            Answers();
            Pick();
            Quiet();
            Shots();
            Manual();
            Wired();
        }

        static UpdateInfo Info(string latest, bool newer, string error, bool publishing)
        {
            UpdateInfo r = new UpdateInfo();
            r.Latest = latest;
            r.Newer = newer;
            r.Error = error;
            r.Publishing = publishing;
            r.CheckedUtc = new DateTime(2026, 12, 16, 7, 41, 0, DateTimeKind.Utc);
            return r;
        }

        static void Answers()
        {
            T.Check(VersionHost.ToCard(null) == null, "card: no answer gives none");
            VersionCheck c = VersionHost.ToCard(Info("3.2.0", true, null, false));
            T.Check(c.Latest == "3.2.0" && c.Newer && c.Error == null && c.CheckedUtc.Hour == 7, "card: a newer release");
            c = VersionHost.ToCard(Info(null, true, "GitHub could not be reached.", false));
            T.Check(!c.Newer && c.Error == "GitHub could not be reached.", "card: an error is never news");
            c = VersionHost.ToCard(Info("3.2.0", false, "PolicyVice 3.2.0 is being published. Its files are added a few minutes after the release; check again then.", true));
            T.Check(c.Newer && c.Error == null && c.Latest == "3.2.0", "card: a release still being published is ready");
        }

        static void Pick()
        {
            UpdateInfo shown = Info("3.2.0", true, null, false);
            UpdateInfo later = Info("3.2.1", true, null, false);
            T.Check(VersionHost.PickForInstall(shown, later) == later, "Update: the release looked at again is installed");
            T.Check(VersionHost.PickForInstall(shown, null) == shown, "Update: a look that failed keeps the card's release");
            T.Check(VersionHost.PickForInstall(shown, Info(null, false, "GitHub could not be reached.", false)) == shown, "Update: a look with an error keeps it too");
            T.Check(VersionHost.PickForInstall(shown, Info("3.1.0", false, null, false)) == null, "Update: nothing when GitHub now says this is the latest");
            UpdateInfo pub = Info("3.2.0", false, "being published", true);
            T.Check(VersionHost.PickForInstall(pub, pub) == null, "Update: nothing to install while the release is still being published");
            T.Check(VersionHost.PickForInstall(pub, later) == later, "Update: the files arrived, the release is installed");
        }

        static void Quiet()
        {
            UpdateContext c = new UpdateContext();
            c.Window = true;
            c.Policy = true;
            T.Check(VersionHost.Quiet(c) == null && c.Policy, "card: the policy is not a quiet place, the card says it by itself");
            c.WinPE = true;
            T.Check(VersionHost.Quiet(c) == "No update check in Windows PE.", "card: Windows PE is quiet");
            c = new UpdateContext();
            T.Check(VersionHost.Quiet(c) == UpdateGate.NoWindow, "card: no window, no check");
            T.Check(VersionHost.Quiet(null) == UpdateGate.NoWindow, "card: no context, no check");
            foreach (string what in new string[] { "System", "TaskSequence", "Oobe", "Screenshot" })
            {
                UpdateContext q = new UpdateContext();
                q.Window = true;
                typeof(UpdateContext).GetField(what).SetValue(q, true);
                T.Check(VersionHost.Quiet(q) != null, "card: quiet when " + what);
            }
        }

        sealed class Host : IVersionHost
        {
            public string Product { get { return "PolicyVice"; } }
            public string Version { get { return "3.1.0"; } }
            public string BuildDate { get { return "17 December 2026"; } }
            public bool IsMsi { get { return true; } }
            public VersionCardColors Colors { get { return new VersionCardColors(); } }
            public string Quiet { get { return null; } }
            public bool PolicyOff { get { return false; } }
            public bool InstallOff { get { return false; } }
            public bool CheckOn { get { return true; } }
            public void CheckNow(Action<VersionCheck> done) { }
            public void Install(VersionCheck shown, Action<VersionCheck> resolved) { }
            public void WhatsNew() { }
        }

        static void Shots()
        {
            DateTime day = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Local);
            string[] want = { "Checking for updates\u2026", "Up to date, checked at 08:41", "3.2.0 is ready", "GitHub could not be reached", "Update check is off", "Updates are managed by your organization", "3.2.0 is ready" };
            for (int k = 0; k < VersionHost.ShotStates.Length; k++)
            {
                VersionCardModel m = new VersionCardModel(new Host());
                VersionHost.Shot(m, VersionHost.ShotStates[k], "3.1.0", day);
                T.Equal(want[k], m.View().Status, "picture of the card: " + VersionHost.ShotStates[k]);
            }
            VersionCardModel d = new VersionCardModel(new Host());
            VersionHost.Shot(d, null, "3.1.0", day);
            T.Check(d.State == VersionCardState.UpToDate, "picture of the card: up to date when no state is given");
            T.Check(VersionHost.NextMinor("3.1.0") == "3.2.0" && VersionHost.NextMinor("x") == "3.2.0" && VersionHost.NextMinor("4.9.1") == "4.10.0", "picture of the card: the next version");
            StartArgs a = StartArgs.Parse(new string[] { "--update", "Available", "--shot", "x.png" });
            T.Check(a.Update == "available" && a.Shot == "x.png" && a.Rest.Length == 0, "--update is a window option, in lower case");
        }

        // Check now asks while the setting is off; the policy and the quiet places still stop it. No time gap between checks.
        static void Manual()
        {
            Func<string, string> oldPref = Updater.GetPref;
            Func<string, bool> oldPolicy = Updater.Policy;
            Func<string> oldGate = Updater.Gate;
            try
            {
                Updater.GetPref = delegate (string n) { return n == "UpdateCheck" ? "0" : null; };
                Updater.Policy = delegate (string n) { return false; };
                Updater.Gate = null;
                T.Check(Updater.CheckBlocked != null, "setting off: the timer does not ask");
                T.Check(Updater.BlockedFor(true) == null, "setting off: Check now on the card still asks");
                Updater.Policy = delegate (string n) { return n == Updater.PolicyCheck; };
                T.Check(Updater.BlockedFor(true) != null, "policy: Check now does not ask");
                Updater.Policy = delegate (string n) { return false; };
                Updater.Gate = delegate { return "No update check in Windows PE."; };
                T.Check(Updater.BlockedFor(true) != null, "quiet place: Check now does not ask");
            }
            finally { Updater.GetPref = oldPref; Updater.Policy = oldPolicy; Updater.Gate = oldGate; }
        }

        static string Src(string name)
        {
            return File.ReadAllText(Path.Combine("src", name));
        }

        static void Wired()
        {
            T.Check(Src("Ui.MainForm.cs").Contains("WireVersionCard();") && Src("Ui.VersionHost.cs").Contains("overview.Card = c;"), "card on the Start page");
            string up = Src("Ui.UpdateHost.cs");
            T.Check(up.Contains("OpenVersionCard();") && !up.Contains("updateTimer"), "the check at open is the card's, with no timer of its own");
            T.Check(!Src("Updater.cs").Contains("DueAt") && !up.Contains("MinGap"), "no minimum gap between checks");
            T.Check(Src("Ui.VersionHost.cs").Contains("if (VersionSample) return;"), "no check in a picture or the demo");
        }
    }
}
