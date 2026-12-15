namespace PolicyVice.Tests
{
    using System;

    // Package C owns this file: UI kit, settings, offline, collect, IME.
    public static class PlatformTests
    {
        public static void Run()
        {
            ScrollTests.Run();
            OfflineTests.Run();
            CollectTests.Run();
            int i = 0;
            T.Check(!StartExtras.Take(new string[] { "--unknown" }, ref i) && i == 0, "Platform: an unknown option is not taken by the start hook");
        }
    }
}
