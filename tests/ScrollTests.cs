namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The UI kit logic that has no window: scroll maths, fit rules, key navigation, screen reader names, readable colours.
    public static class ScrollTests
    {
        public static void Run()
        {
            Thumb();
            Wheel();
            Fit();
            Columns();
            Header();
            Keys();
            Access();
            Colours();
        }

        static void Thumb()
        {
            int start, length;
            T.Check(!ScrollMath.Thumb(300, 400, 400, 0, 28, out start, out length), "scroll: nothing to scroll when the content fits");
            T.Check(!ScrollMath.Thumb(0, 100, 400, 0, 28, out start, out length), "scroll: no track, no thumb");
            T.Check(ScrollMath.Thumb(300, 100, 400, 0, 28, out start, out length) && start == 0 && length == 75, "scroll: the thumb is the share that is visible, at the top");
            T.Check(ScrollMath.Thumb(300, 100, 400, 300, 28, out start, out length) && start == 225 && length == 75, "scroll: at the end the thumb is at the end");
            T.Check(ScrollMath.Thumb(300, 100, 400, 9999, 28, out start, out length) && start == 225, "scroll: past the end is the end");
            T.Check(ScrollMath.Thumb(300, 10, 4000, 0, 28, out start, out length) && length == 28, "scroll: the thumb is never shorter than the minimum");
            T.Equal(0, ScrollMath.Position(300, 100, 400, 0, 75), "scroll: the thumb at the top is position 0");
            T.Equal(300, ScrollMath.Position(300, 100, 400, 225, 75), "scroll: the thumb at the end is the last position");
            T.Equal(300, ScrollMath.Position(300, 100, 400, 9999, 75), "scroll: a thumb dragged past the end stops at the end");
            T.Equal(0, ScrollMath.Position(300, 100, 400, -20, 75), "scroll: and before the start");
            T.Equal(0, ScrollMath.Position(300, 400, 400, 50, 75), "scroll: nothing to scroll is position 0");
        }

        static void Wheel()
        {
            T.Equal(80, ScrollMath.Wheel(120, 80), "wheel: a notch moves a step");
            T.Equal(-160, ScrollMath.Wheel(-240, 80), "wheel: two notches the other way");
            T.Equal(10, ScrollMath.Wheel(15, 80), "wheel: a touchpad sends less than a notch and still moves the content");
            T.Check(ScrollMath.Wheel(1, 80) == 0 && ScrollMath.Wheel(2, 80) == 1, "wheel: the smallest deltas are not lost to rounding more than a pixel");
        }

        static void Fit()
        {
            T.Check(NarrowFit.AccessoryUnder(600, 400, true, 200), "fit: a wide control under the text when the row asks for it");
            T.Check(!NarrowFit.AccessoryUnder(900, 120, true, 200), "fit: a small control stays beside the text");
            T.Check(NarrowFit.AccessoryUnder(300, 120, false, 200), "fit: any row puts the control under once the text would be narrower than the least");
            T.Check(!NarrowFit.AccessoryUnder(420, 120, false, 200), "fit: the text keeps exactly what it needs");
            T.Check(!NarrowFit.AccessoryUnder(300, 0, true, 200) && !NarrowFit.AccessoryUnder(0, 100, true, 200), "fit: no control, no room: not under");
            bool[] h = NarrowFit.Hidden(new int[] { 100, 100, 100 }, new int[] { 0, 1 }, 40, 250);
            T.Check(h[0] && !h[1] && !h[2], "fit: the first item in the fold order folds first, and no more than it takes");
            bool[] all = NarrowFit.Hidden(new int[] { 100, 100 }, new int[] { 0 }, 40, 500);
            T.Check(!all[0] && !all[1], "fit: nothing folds when everything fits");
            T.Equal(300, NarrowFit.Capped(500, 300), "fit: a dialog is not wider than the screen");
            T.Equal(500, NarrowFit.Capped(500, 0), "fit: no known screen leaves the size");
            T.Equal(100, NarrowFit.Inside(900, 400, 0, 500), "fit: a window that would pass the right edge moves in");
            T.Equal(0, NarrowFit.Inside(-50, 400, 0, 500), "fit: and the left");
            T.Check(NarrowFit.TwoColumns(1000, 300, 12, 60) && !NarrowFit.TwoColumns(700, 300, 12, 60), "fit: two columns only when the narrower one keeps its minimum");
            int[] rows = RowFit.Rows(new int[] { 100, 140, 140 }, 8, 300);
            T.Check(rows[0] == 0 && rows[1] == 0 && rows[2] == 1 && RowFit.RowCount(rows) == 2, "rows: the button that does not fit starts a new row");
            T.Equal(1, RowFit.RowCount(RowFit.Rows(new int[] { 100, 100 }, 10, 210)), "rows: a row may be exactly full");
            T.Equal(2, RowFit.RowCount(RowFit.Rows(new int[] { 100, 100 }, 10, 209)), "rows: one pixel less wraps");
            Func<string, int> m = delegate (string s) { return s.Length * 10; };
            T.Equal("Device setup", RowFit.Ellipsis("Device setup", 200, m), "ellipsis: a title that fits is kept");
            T.Equal("Account…", RowFit.Ellipsis("Account setup", 80, m), "ellipsis: a long title is cut with an ellipsis");
            T.Check(m(RowFit.Ellipsis("Microsoft 365 Apps for enterprise", 150, m)) <= 150, "ellipsis: never wider than the room");
            T.Equal("", RowFit.Ellipsis("Apps", 5, m), "ellipsis: no room for even the dots gives nothing");
        }

        static void Columns()
        {
            ColumnFit.Spec[] cols = { new ColumnFit.Spec(80, 160, 1, 0, 3), new ColumnFit.Spec(60, 120, 2, 2, 1), new ColumnFit.Spec(60, 100, 3, 1, 0) };
            ColumnFit.Plan wide = ColumnFit.Fit(cols, 900);
            int sum = 0;
            for (int i = 0; i < 3; i++) sum += wide.Widths[i];
            T.Check(!wide.Hidden[0] && !wide.Hidden[1] && !wide.Hidden[2] && sum == 900, "columns: in a wide list the columns share the whole width");
            ColumnFit.Plan mid = ColumnFit.Fit(cols, 300);
            T.Check(!mid.Hidden[0] && mid.Widths[0] >= 160, "columns: the important column gets its preferred width first");
            ColumnFit.Plan narrow = ColumnFit.Fit(cols, 200);
            T.Check(narrow.Hidden[2] && !narrow.Hidden[0], "columns: the lowest hide order goes first in a narrow list");
            ColumnFit.Plan tiny = ColumnFit.Fit(cols, 50);
            T.Check(!tiny.Hidden[0] && tiny.Widths[0] >= 80, "columns: the column that never hides keeps its minimum and the list scrolls sideways");
            T.Equal(140, ColumnFit.FillFloor(300), "columns: a column that takes what is left never goes under 140");
            T.Equal(90, ColumnFit.FillFloor(90), "columns: nor over its own width");
        }

        static void Header()
        {
            int[] widths = { 80, 80, 80 };
            NarrowFit.HeaderPlan p = NarrowFit.Header(widths, new int[] { 0, 1, 2 }, 30, 400, new int[] { 100, 40, 0 });
            T.Check(p.Badge == 0 && !p.Hidden[0], "header: with room, the whole badge and every button");
            p = NarrowFit.Header(widths, new int[] { 0, 1, 2 }, 30, 300, new int[] { 100, 40, 0 });
            T.Check(p.Badge >= 0 && NarrowFit.Used(widths, p.Hidden, 30) + new int[] { 100, 40, 0 }[p.Badge] <= 300, "header: badge and buttons never take more than the room");
            NarrowFit.HeaderPlan none = NarrowFit.Header(widths, new int[] { 0 }, 0, 100, null);
            T.Equal(-1, none.Badge, "header: no badge is -1");
            NarrowFit.ChipPlan chips = NarrowFit.Chips(new int[] { 120, 120, 120 }, new int[] { 80, 80, 80 }, 100, 800);
            T.Check(chips.RowCount == 1 && chips.Widths[0] == 120, "chips: everything fits in one row at its natural width");
            chips = NarrowFit.Chips(new int[] { 120, 120, 120 }, new int[] { 80, 80, 80 }, 100, 380);
            T.Check(chips.RowCount == 1 && chips.Widths[0] < 120 && chips.Widths[0] >= 80, "chips: they shrink towards the minimum before they wrap");
            chips = NarrowFit.Chips(new int[] { 120, 120, 120 }, new int[] { 80, 80, 80 }, 100, 200);
            T.Check(chips.RowCount > 1 && chips.Rows[3] == chips.RowCount - 1, "chips: past that they wrap, and the support box has a row of its own");
        }

        static void Keys()
        {
            T.Equal(1, KeyNav.Step(5, 0, NavKey.Next, false), "keys: Right goes to the next tab");
            T.Equal(4, KeyNav.Step(5, 4, NavKey.Next, false), "keys: Right stays on the last tab");
            T.Equal(0, KeyNav.Step(5, 4, NavKey.Next, true), "keys: Ctrl+Tab on the last goes to the first");
            T.Equal(4, KeyNav.Step(5, 0, NavKey.Previous, true), "keys: Ctrl+Shift+Tab on the first goes to the last");
            T.Equal(0, KeyNav.Step(5, 0, NavKey.Previous, false), "keys: Left stays on the first tab");
            T.Equal(0, KeyNav.Step(5, 3, NavKey.First, false), "keys: Home");
            T.Equal(4, KeyNav.Step(5, 1, NavKey.Last, false), "keys: End");
            T.Equal(-1, KeyNav.Step(0, 0, NavKey.Next, true), "keys: no items");
            T.Equal(1, KeyNav.Step(5, -3, NavKey.Next, false), "keys: an unknown current item starts from the first");
        }

        static void Access()
        {
            T.Equal("Settings", AccessText.FromTip("Settings: history to read, ... (Ctrl+,)"), "access: the name of an icon button, up to the colon");
            T.Equal("Back", AccessText.FromTip("Back (Alt+Left, ...)"), "access: and up to the bracket");
            T.Equal("", AccessText.FromTip(null), "access: no tip, no name");
            T.Check(AccessText.OnlyIcon("") && AccessText.OnlyIcon("  ") && !AccessText.OnlyIcon("Settings") && !AccessText.OnlyIcon(""), "access: an icon character is not a name");
            T.Equal("Intune (164), 2 of 5", AccessText.Item("Intune (164)", 1, 5), "access: an item says its place in the group");
        }

        static void Colours()
        {
            foreach (Palette p in Palettes.All())
            {
                foreach (int back in new int[] { p.AccentSoft, p.Hover, p.Card, p.Pressed })
                    foreach (int fore in new int[] { p.ErrFg, p.OkFg, p.WarnFg, p.Accent, p.Text3, p.Text2, p.Text })
                    {
                        int r = Palettes.Readable(fore, back, 4.5);
                        T.Check(Palettes.Contrast(r, back) >= 4.5, p.Name + ": " + fore.ToString("X6") + " on " + back.ToString("X6") + " reads at " + Palettes.Contrast(r, back).ToString("0.00"));
                        if (Palettes.Contrast(fore, back) >= 4.5) T.Equal(fore, r, p.Name + ": a colour that reads already is kept");
                    }
                foreach (int back in new int[] { p.Bg, p.Card, p.CardAlt, p.Header, p.Field })
                    foreach (int fore in new int[] { p.Text, p.Text2, p.Text3 })
                        T.Check(Palettes.Contrast(fore, back) >= 4.5, p.Name + ": text " + fore.ToString("X6") + " on " + back.ToString("X6") + " reads at " + Palettes.Contrast(fore, back).ToString("0.00"));
                T.Check(Palettes.Contrast(p.Text, p.AccentSoft) >= 4.5 && Palettes.Contrast(p.Text, p.Hover) >= 4.5, p.Name + ": text on a selected and a hovered row");
                T.Check(Palettes.Contrast(p.OnAccent, p.Accent) >= 4.5, p.Name + ": text on the accent");
            }
            T.Check(Palettes.Contrast(Palettes.Readable(0x777777, 0x777777, 4.5), 0x777777) >= 4.5, "readable: grey on the same grey becomes black or white");
            int dark = Palettes.Readable(0x404040, 0x101010, 4.5);
            T.Check(Palettes.Contrast(dark, 0x101010) >= 4.5 && dark > 0x404040, "readable: on a dark back it moves towards white");
        }
    }
}
