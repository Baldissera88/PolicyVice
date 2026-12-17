namespace PolicyVice.Tests
{
    using System;

    public static class VersionStatusTests
    {
        static VersionFacts Facts()
        {
            VersionFacts f = new VersionFacts();
            f.Version = "3.1.0";
            f.BuildDate = "16 December 2026";
            f.Msi = true;
            f.CheckedLocal = new DateTime(2026, 12, 16, 8, 41, 0);
            return f;
        }

        public static void Run()
        {
            T.Equal("Installed: 3.1.0 (MSI), 16 December 2026", VersionStatus.InstalledLine("3.1.0", true, "16 December 2026"), "installed line, MSI");
            T.Equal("Installed: 3.1.0 (exe), 16 December 2026", VersionStatus.InstalledLine("3.1.0", false, "16 December 2026"), "installed line, exe");
            T.Equal("Installed: 3.1.0 (exe)", VersionStatus.InstalledLine("3.1.0", false, ""), "installed line without a date");
            T.Equal("08:41", VersionStatus.Clock(new DateTime(2026, 12, 16, 8, 41, 59)), "clock is HH:mm");
            T.Equal("07:05", VersionStatus.Clock(new DateTime(2026, 12, 16, 7, 5, 0)), "clock keeps the leading zero");

            // Before the first answer, and while a check runs: Checking, and the check button is off.
            VersionFacts f = Facts();
            VersionStatus s = VersionStatus.Decide(f);
            T.Equal(VersionState.Checking, s.State, "no answer yet is Checking");
            T.Equal("Checking for updates\u2026", s.Headline, "checking text");
            T.Check(!s.CheckEnabled && !s.ShowUpdate && !s.ShowWhatsNew, "checking: no Update, no What's new, check button off");
            T.Equal("Installed: 3.1.0 (MSI), 16 December 2026", s.Installed, "card carries the installed line");

            f.HasResult = true;
            f.Checking = true;
            T.Equal(VersionState.Checking, VersionStatus.Decide(f).State, "a new check shows Checking over an old answer");

            f.Checking = false;
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.UpToDate, s.State, "up to date");
            T.Equal("Up to date, checked at 08:41", s.Headline, "up to date text");
            T.Check(s.CheckEnabled && s.CheckText == "Check now" && !s.ShowUpdate, "up to date: Check now, no Update");

            f.Newer = true;
            f.Latest = "3.2.0";
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.Ready, s.State, "newer is Ready");
            T.Equal("3.2.0 is ready", s.Headline, "ready text");
            T.Check(s.ShowUpdate && s.ShowWhatsNew && s.CheckText == "Check now", "ready: Update, What's new and Check now");

            f.InstallBlockedReason = "Installing updates from PolicyVice is turned off in Settings.";
            s = VersionStatus.Decide(f);
            T.Check(s.ShowUpdate && s.Detail == f.InstallBlockedReason, "ready but not installable here: Update opens the window that says why");

            f.PolicyInstall = true;
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.Ready, s.State, "DisableUpdateInstall: still says it is ready");
            T.Check(!s.ShowUpdate && s.ShowWhatsNew && s.Detail.IndexOf("organization", StringComparison.Ordinal) > 0, "DisableUpdateInstall: no Update, a reason");
            f.PolicyInstall = false;
            f.InstallBlockedReason = null;

            f.Newer = false;
            f.Publishing = true;
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.Publishing, s.State, "files not attached yet");
            T.Check(s.Headline == "3.2.0 is being published" && !s.ShowUpdate && s.CheckText == "Check again", "publishing: no Update, Check again");

            f.Publishing = false;
            f.Failed = true;
            f.Error = "GitHub could not be reached.";
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.Unreachable, s.State, "failed check");
            T.Equal("GitHub could not be reached", s.Headline, "unreachable text");
            T.Check(s.CheckText == "Check again" && s.CheckEnabled && !s.ShowUpdate, "unreachable: Check again");
            T.Equal("", s.Detail, "the same words are not said twice");
            f.Error = "No release has been published yet.";
            T.Equal("No release has been published yet.", VersionStatus.Decide(f).Detail, "another error is the detail");

            // The policy wins over everything, also over a made-up answer.
            f.PolicyCheck = true;
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.Managed, s.State, "DisableUpdateCheck is Managed");
            T.Equal("Updates are managed by your organization", s.Headline, "managed text");
            T.Check(!s.ShowUpdate && !s.ShowWhatsNew && s.CheckText == "Check now", "managed: Check now stays on the card");
            f.PolicyCheck = false;

            // The setting or a quiet place: Off, with the reason.
            f = Facts();
            f.BlockedReason = "No update check while PolicyVice runs as SYSTEM.";
            s = VersionStatus.Decide(f);
            T.Equal(VersionState.Off, s.State, "a quiet place is Off");
            T.Check(s.Detail == f.BlockedReason && s.CheckText == "Check now", "off: the reason and Check now");
            f.HasResult = true;
            f.Newer = true;
            T.Equal(VersionState.Off, VersionStatus.Decide(f).State, "an old answer is not shown in a quiet place");

            T.Equal(VersionState.Checking, VersionStatus.Decide(null).State, "no facts at all do not fail");

            // When a check may start: never because of the time of an earlier one.
            T.Equal(6, VersionStatus.RepeatHours, "every 6 hours while open");
            T.Check(VersionStatus.MayCheck(null, false, false), "may check at open");
            T.Check(VersionStatus.MayCheck("", false, false), "an empty reason is no reason");
            T.Check(!VersionStatus.MayCheck("No update check in Windows PE.", false, false), "gate says no");
            T.Check(!VersionStatus.MayCheck(null, true, false), "Collect diagnostics holds the check");
            T.Check(!VersionStatus.MayCheck(null, false, true), "one check at a time");
        }
    }
}
