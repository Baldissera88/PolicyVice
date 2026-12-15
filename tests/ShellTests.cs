namespace PolicyVice.Tests
{
    using System;

    // Package A owns this file: layout, shell and pages.
    public static class ShellTests
    {
        public static void Run()
        {
            T.Equal(LayoutChoice.Classic, LayoutChoice.Resolve(null, null, null, false), "Shell: the layout is classic when nothing is set");
        }
    }
}
