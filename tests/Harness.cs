namespace PolicyVice.Tests
{
    using System;

    public static class T
    {
        public static int Passed, Failed;

        public static void Check(bool ok, string what)
        {
            if (ok) Passed++;
            else
            {
                Failed++;
                Console.WriteLine("FAIL: " + what);
            }
        }

        public static void Equal(object expected, object actual, string what)
        {
            Check(Equals(expected, actual), what + ": expected " + (expected ?? "null") + ", got " + (actual ?? "null"));
        }
    }

    public static class Program
    {
        public static int Main(string[] args)
        {
            CoreTests.Run(args);
            DeviceTests.Run();
            CatalogTests.Run();
            ImeTests.Run();
            EnrichTests.Run();
            ReviewTests.Run();
            NamesTests.Run();
            IntuneTests.Run();
            HistoryTests.Run();
            UpdaterTests.Run();
            Vice.Shared.Tests.VersionCardTests.Run(T.Check);
            VersionHostTests.Run();
            ThemeTests.Run();
            FeedbackTests.Run();
            SettingsTests.Run();
            GovernanceTests.Run();
            BrowserSignInTests.Run();
            OverviewTests.Run();
            Phase2Tests.Run();
            Round3Tests.Run();
            DevicesTests.Run();
            RemoteTests.Run();
            RemoteUiTests.Run();
            ShellTests.Run();
            PlatformTests.Run();
            ToolsTests.Run();
            Console.WriteLine(T.Passed + " passed, " + T.Failed + " failed");
            return T.Failed == 0 ? 0 : 1;
        }
    }
}
