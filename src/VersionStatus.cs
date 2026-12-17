namespace PolicyVice
{
    using System;
    using System.Globalization;

    // The version card of the Start page: what it says and which buttons it has. This file has no window code and no
    // dependency on the rest of the program, so the same file can be copied to every Vice app. Ui.VersionCard.cs draws it.

    public enum VersionState
    {
        // No check is made here: the setting is off, or this is the command line, Windows PE, SYSTEM, setup or a task sequence.
        Off,
        Checking,
        UpToDate,
        // A newer published release is there.
        Ready,
        // A newer release is there, but its files are not attached yet.
        Publishing,
        Unreachable,
        // The policy DisableUpdateCheck is on.
        Managed
    }

    // What the card knows. The window fills it from the updater, the demo from made-up values.
    public sealed class VersionFacts
    {
        public string Product = "PolicyVice";
        public string Version = "";
        // As written on the card, for example "16 December 2026". Empty when not known.
        public string BuildDate = "";
        public bool Msi;
        // The policy DisableUpdateCheck and the policy DisableUpdateInstall.
        public bool PolicyCheck;
        public bool PolicyInstall;
        // Why this run does not check (the setting, the gate), or null when it may.
        public string BlockedReason;
        // Why an update cannot be installed now (the gate, the missing files), or null when it can.
        public string InstallBlockedReason;
        // A check is running now.
        public bool Checking;
        // The answer of the last check in this run.
        public bool HasResult;
        public bool Failed;
        public bool Publishing;
        public bool Newer;
        public string Latest = "";
        // What the updater said when the check failed.
        public string Error = "";
        // When the check was made, in local time.
        public DateTime CheckedLocal;
    }

    // The decision: one state, the texts and the buttons.
    public sealed class VersionStatus
    {
        public const int RepeatHours = 6;
        public const string CheckNowText = "Check now";
        public const string CheckAgainText = "Check again";
        public const string UpdateText = "Update";
        public const string WhatsNewText = "What's new";

        public VersionState State;
        // The installed version, as one line: "Installed: 3.1.0 (MSI), 16 December 2026".
        public string Installed = "";
        // The answer in a few words, shown in the pill.
        public string Headline = "";
        // One more line under it, or empty.
        public string Detail = "";
        public string Latest = "";
        public bool ShowUpdate, ShowWhatsNew;
        // The text of the button that checks again: Check now, or Check again after a failure. It is always on the card.
        public string CheckText = CheckNowText;
        // False while a check runs.
        public bool CheckEnabled = true;
        // 0 grey, 1 warning, 3 good, 4 accent: the tones of the pills in the tables.
        public int Tone;

        public static string InstalledLine(string version, bool msi, string buildDate)
        {
            string s = "Installed: " + (version ?? "") + " (" + (msi ? "MSI" : "exe") + ")";
            if (!string.IsNullOrEmpty(buildDate)) s += ", " + buildDate;
            return s;
        }

        public static string Clock(DateTime local)
        {
            return local.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static VersionStatus Decide(VersionFacts f)
        {
            if (f == null) f = new VersionFacts();
            VersionStatus s = new VersionStatus();
            s.Installed = InstalledLine(f.Version, f.Msi, f.BuildDate);
            s.Latest = f.Latest ?? "";
            if (f.PolicyCheck)
            {
                s.State = VersionState.Managed;
                s.Headline = "Updates are managed by your organization";
                return s;
            }
            if (!string.IsNullOrEmpty(f.BlockedReason))
            {
                s.State = VersionState.Off;
                s.Headline = "Not checking for updates";
                s.Detail = f.BlockedReason;
                return s;
            }
            if (f.Checking || !f.HasResult)
            {
                s.State = VersionState.Checking;
                s.Headline = "Checking for updates\u2026";
                s.CheckEnabled = false;
                return s;
            }
            if (f.Failed)
            {
                s.State = VersionState.Unreachable;
                s.Headline = "GitHub could not be reached";
                s.Detail = f.Error ?? "";
                if (s.Detail == s.Headline + ".") s.Detail = "";
                s.CheckText = CheckAgainText;
                s.Tone = 1;
                return s;
            }
            if (f.Publishing)
            {
                s.State = VersionState.Publishing;
                s.Headline = f.Latest + " is being published";
                s.Detail = "Its files are added a few minutes after the release. Check again then.";
                s.CheckText = CheckAgainText;
                s.Tone = 4;
                return s;
            }
            if (f.Newer)
            {
                s.State = VersionState.Ready;
                s.Headline = f.Latest + " is ready";
                s.Tone = 4;
                s.ShowWhatsNew = true;
                // Update opens the update window, which says why an install is not possible and offers the release page instead.
                if (f.PolicyInstall) s.Detail = "Your organization has turned off installing updates.";
                else
                {
                    s.ShowUpdate = true;
                    s.Detail = f.InstallBlockedReason ?? "";
                }
                return s;
            }
            s.State = VersionState.UpToDate;
            s.Headline = "Up to date, checked at " + Clock(f.CheckedLocal);
            s.Tone = 3;
            return s;
        }

        // True when a check may start now: the gate allows it, nothing runs that must not be interrupted, and no other check runs.
        // It does not look at the time of an earlier check: PolicyVice asks at every start, however recent the last check was.
        public static bool MayCheck(string blockedReason, bool onHold, bool alreadyChecking)
        {
            return string.IsNullOrEmpty(blockedReason) && !onHold && !alreadyChecking;
        }
    }
}
