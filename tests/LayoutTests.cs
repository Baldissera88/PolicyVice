namespace PolicyVice.Tests
{
    using System;

    // Package A owns this file: the layout choice. Run from ShellTests.Run.
    public static class LayoutTests
    {
        public static void Run()
        {
            T.Equal(LayoutChoice.New, LayoutChoice.Norm(" NEW "), "Layout: Norm ignores case and spaces");
            T.Check(LayoutChoice.Norm("") == null && LayoutChoice.Norm(null) == null && LayoutChoice.Norm("wide") == null, "Layout: Norm of nothing or junk is null");
            T.Check(LayoutChoice.Picked("classic", "classic") == null, "Layout: no switch when it already shows");
            T.Equal(LayoutChoice.New, LayoutChoice.Picked("classic", "new"), "Layout: a saved new switches to new");
            T.Equal(LayoutChoice.Classic, LayoutChoice.Picked("new", null), "Layout: a reset switches to classic");
            T.Check(LayoutChoice.CanSwitch(null) && LayoutChoice.CanSwitch("junk"), "Layout: switching is on without a policy");
            T.Check(!LayoutChoice.CanSwitch("new") && !LayoutChoice.CanSwitch("classic"), "Layout: a policy fixes the layout");
            T.Equal("Layout", LayoutChoice.PrefKey, "Layout: the pref name");
        }
    }
}
