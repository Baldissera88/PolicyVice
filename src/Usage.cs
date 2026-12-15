namespace PolicyVice
{
    using System;

    // Usage data (opt-in). Package B owns this file.
    public static class UsageHooks
    {
        // Hook: called by Program.Main once the window path is chosen (not for the command line). Package B fills this.
        public static void Begin()
        {
        }

        // Hook: called by the two unhandled exception handlers in Program.Main. Package B fills this.
        public static void Crashed(Exception ex)
        {
        }
    }
}
