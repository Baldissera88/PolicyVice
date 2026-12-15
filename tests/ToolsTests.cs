namespace PolicyVice.Tests
{
    using System;

    // Package B owns this file: updates, usage, Vice tools, policy.
    public static class ToolsTests
    {
        public static void Run()
        {
            UsageHooks.Crashed(null);
            T.Check(true, "Tools: the usage hooks do nothing yet");
        }
    }
}
