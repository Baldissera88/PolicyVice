namespace PolicyVice.Tests
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;

    // What TrackVice's agent depends on. It starts PolicyVice as
    //   PolicyVice.exe /snapshot "<file>"        (exit code 0 or 2 means saved; as SYSTEM; within 180 seconds)
    // and opens the window as PolicyVice.exe "<file>" --theme <name>. Downloaded releases need the same three file names.
    // These tests fail when a change in PolicyVice 3.0 or later would break that.
    public static class SnapshotContractTests
    {
        public static void Run()
        {
            string snap = @"C:\ProgramData\TrackVice\agent\policyvice-snapshot.json";

            // /snapshot with and without --theme: the window options are taken out, the command line mode stays whole.
            StartArgs plain = StartArgs.Parse(new string[] { "/snapshot", snap });
            T.Check(plain.Rest.Length == 2 && plain.Rest[0] == "/snapshot" && plain.Rest[1] == snap, "/snapshot <file> reaches the command line unchanged");
            T.Check(StartRoute.IsCommandLine(plain.Rest), "/snapshot is a command line run: no window, no update check, no usage question");
            StartArgs themed = StartArgs.Parse(new string[] { "/snapshot", snap, "--theme", "vice" });
            T.Check(themed.Rest.Length == 2 && themed.Rest[0] == "/snapshot" && themed.Rest[1] == snap && themed.Theme == "vice", "--theme after /snapshot is taken out");
            T.Check(StartRoute.IsCommandLine(themed.Rest), "/snapshot with --theme is still a command line run");
            StartArgs first = StartArgs.Parse(new string[] { "--theme", "dark", "/snapshot", snap });
            T.Check(first.Rest.Length == 2 && first.Rest[0] == "/snapshot" && StartRoute.IsCommandLine(first.Rest), "--theme in front of /snapshot too");
            StartArgs layout = StartArgs.Parse(new string[] { "/snapshot", snap, "--layout", "new", "--fold", "--range", "7d", "--scale", "125" });
            T.Check(layout.Rest.Length == 2 && layout.Rest[1] == snap && layout.Layout == "new", "--layout new and the other window options are taken out of /snapshot");

            // The window: a first .json is the snapshot to open, with the theme, and no layout of its own is needed.
            StartArgs window = StartArgs.Parse(new string[] { snap, "--theme", "vice" });
            T.Check(window.Rest.Length == 1 && window.Rest[0] == snap && window.Theme == "vice" && !StartRoute.IsCommandLine(window.Rest), "a snapshot file opens in the window with the theme");
            StartArgs layoutWindow = StartArgs.Parse(new string[] { "--layout", "new" });
            T.Check(layoutWindow.Rest.Length == 0 && !StartRoute.IsCommandLine(layoutWindow.Rest), "PolicyVice.exe --layout new opens the window");
            StartArgs unknown = StartArgs.Parse(new string[] { "--bogus" });
            T.Check(unknown.Rest.Length == 1 && StartRoute.IsCommandLine(unknown.Rest), "an unknown option still goes to the command line, which exits 1");
            T.Check(!StartRoute.IsCommandLine(new string[] { "--demo" }) && !StartRoute.IsCommandLine(new string[0]), "--demo and no arguments open the window");
            T.Check(StartArgs.Parse(new string[] { "--theme", "nonsense", "/snapshot", snap }).Theme == null, "a theme that is not known is ignored");

            // Exit codes: 0 and 2 mean saved, nothing else does.
            T.Check(StartRoute.ExitCode(0, 0, 0, 0) == 0 && StartRoute.ExitCode(1, 0, 0, 0) == 2 && StartRoute.ExitCode(0, 3, 0, 0) == 2 && StartRoute.ExitCode(0, 0, 1, 1) == 2, "exit code 0 without findings, 2 with");
            T.Check(StartRoute.IsSavedExitCode(0) && StartRoute.IsSavedExitCode(2) && !StartRoute.IsSavedExitCode(1) && !StartRoute.IsSavedExitCode(3), "TrackVice reads 0 and 2 as saved");

            // The version is plain SemVer that TrackVice can parse, and it is newer than the agent's minimum.
            T.Check(Regex.IsMatch(AppInfo.Version, @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$"), "the version is major.minor.patch: " + AppInfo.Version);
            T.Check(!Updater.IsNewer("2.1.0", AppInfo.Version), "TrackVice's minimum version 2.1.0 is not newer than this one");

            // Nothing else runs in a command line run.
            T.Check(!UpdateJob.Is(new string[] { "/snapshot", snap }), "/snapshot is not an update helper run");
            Usage.Reset();
            Usage.Count("starts");
            T.Check(!Usage.Running, "usage data does not start before the window starts it");
            UsageHooks.Crashed(new InvalidOperationException("x"));
            T.Check(!Usage.Running, "a crash on the command line is not recorded");
            T.Check(UpdateGate.Reason(null) != null && UpdateGate.UsageReason(null) != null, "no window gate: no update check, no usage data");
            T.Check(UpdateGate.Reason(new UpdateContext()) != null, "a context that is not a window does not check");

            // Files the agent and the updater depend on.
            string root = PolicyTests.Root();
            string wxs = File.ReadAllText(Path.Combine(root, "PolicyVice.wxs"));
            T.Check(wxs.Contains("InstallDir"), "the MSI writes InstallDir under HKLM\\Software\\PolicyVice");
            T.Check(Regex.IsMatch(wxs, @"Software\\PolicyVice") || wxs.Contains("Software\\\\PolicyVice") || wxs.Contains("SOFTWARE\\PolicyVice"), "the MSI key is Software\\PolicyVice");
            T.Check(wxs.Contains("App Paths\\PolicyVice.exe"), "the MSI registers App Paths\\PolicyVice.exe");
            string wf = File.ReadAllText(Path.Combine(root, Path.Combine(".github", Path.Combine("workflows", "build.yml"))));
            T.Check(wf.Contains("PolicyVice.exe") && wf.Contains("PolicyVice.msi") && wf.Contains("SHA256SUMS.txt"), "the release has PolicyVice.exe, PolicyVice.msi and SHA256SUMS.txt");
            T.Check(wf.Contains("gh release upload") && !wf.Contains("--prerelease"), "the files are attached to the release, which is not a pre-release");
            T.Equal("PolicyVice.exe", Updater.ExeName, "asset name exe");
            T.Equal("PolicyVice.msi", Updater.MsiName, "asset name msi");
            T.Equal("SHA256SUMS.txt", Updater.SumsName, "asset name sums");
            T.Equal("Baldissera88/PolicyVice", Updater.Repo, "the repository TrackVice downloads from");
            T.Check(Governance.DisableUpdateCheck == "DisableUpdateCheck", "the policy value TrackVice reads before it downloads");
        }
    }
}
