namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Text;
    using Microsoft.Win32;

    public static class Dpi
    {
        public static float Scale = 1f;

        public static int S(float v)
        {
            return (int)Math.Round(v * Scale);
        }
    }

    // The same palettes as the other Vice apps, so the tools look like one family.
    public sealed class Theme
    {
        public bool IsDark, MonoNumbers;
        public float Corners = 1f;
        public string Name = "";
        public Color Bg, Card, CardAlt, Stroke, Divider, Text, Text2, Text3;
        public Color Accent, AccentHover, OnAccent, AccentSoft;
        public Color Hover, Pressed, Field, FieldStroke;
        public Color ErrBg, ErrFg, WarnBg, WarnFg, OkFg, Zebra, Header;

        public static Theme Light() { return From(Palettes.Light()); }
        public static Theme Dark() { return From(Palettes.Dark()); }
        public static Theme Vice() { return From(Palettes.Vice()); }
        public static Theme Terminal() { return From(Palettes.Terminal()); }
        public static Theme Amber() { return From(Palettes.Amber()); }
        public static Theme Synthwave() { return From(Palettes.Synthwave()); }

        public static Theme From(Palette p)
        {
            Theme t = new Theme();
            t.Name = p.Name;
            t.IsDark = p.IsDark;
            t.Corners = p.Corners;
            t.MonoNumbers = p.MonoNumbers;
            t.Bg = Hex(p.Bg);
            t.Card = Hex(p.Card);
            t.CardAlt = Hex(p.CardAlt);
            t.Stroke = Hex(p.Stroke);
            t.Divider = Hex(p.Divider);
            t.Text = Hex(p.Text);
            t.Text2 = Hex(p.Text2);
            t.Text3 = Hex(p.Text3);
            t.Accent = Hex(p.Accent);
            t.AccentHover = Hex(p.AccentHover);
            t.OnAccent = Hex(p.OnAccent);
            t.AccentSoft = Hex(p.AccentSoft);
            t.Hover = Hex(p.Hover);
            t.Pressed = Hex(p.Pressed);
            t.Field = Hex(p.Field);
            t.FieldStroke = Hex(p.FieldStroke);
            t.ErrBg = Hex(p.ErrBg);
            t.ErrFg = Hex(p.ErrFg);
            t.WarnBg = Hex(p.WarnBg);
            t.WarnFg = Hex(p.WarnFg);
            t.OkFg = Hex(p.OkFg);
            t.Zebra = Hex(p.Zebra);
            t.Header = Hex(p.Header);
            // In Vice a failure is red, well away from the magenta accent, so it never looks like a selection.
            if (p.Name == "Vice")
            {
                t.ErrBg = Hex(0x47151F);
                t.ErrFg = Hex(0xFF6464);
                t.Pressed = Mix(t.Card, Hex(0xFF78DC), 0.15f);
            }
            return t;
        }

        // System, or a name that is not known, follows the Windows app mode.
        public static Theme Named(string name)
        {
            Palette p = Palettes.Find(name);
            if (p != null) return From(p);
            return SystemPrefersDark() ? Dark() : Light();
        }

        // The theme name saved in Settings, or Vice when none is saved yet.
        public static string SavedName()
        {
            return Palettes.SavedName(Prefs.Get("Theme", null));
        }

        // How round the corners of the theme in use are. Set when a control takes a theme, read by Shapes.
        public static float CornerScale = 1f;

        // A number, time or duration in the theme's font for numbers: the monospace font in Terminal and Amber.
        public Font Num(Font normal)
        {
            if (!MonoNumbers || normal == null) return normal;
            if (normal == Fonts.Title) return Fonts.MonoTitle;
            if (normal == Fonts.Small || normal == Fonts.SmallSemibold) return Fonts.MonoSmall;
            if (normal == Fonts.UiSemibold) return Fonts.MonoSemibold;
            return Fonts.Mono;
        }

        public static Color Hex(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }

        // fore, or as near to it as reaches 4.5:1 on back (Palettes.Readable).
        public static Color Readable(Color fore, Color back)
        {
            return Hex(Palettes.Readable(fore.ToArgb() & 0xFFFFFF, back.ToArgb() & 0xFFFFFF, 4.5));
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static bool SystemPrefersDark()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null);
                if (v is int) return (int)v == 0;
            }
            catch (Exception) { }
            return false;
        }
    }

    public static class Fonts
    {
        public static Font Ui, UiSemibold, Small, SmallSemibold, Title, Mono, MonoSmall, MonoSemibold, MonoTitle, Icons, IconsSmall;
        public static string UiName = "", MonoName = "";

        public static void Init()
        {
            Dictionary<string, bool> installed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (InstalledFontCollection c = new InstalledFontCollection())
                {
                    foreach (FontFamily f in c.Families) installed[f.Name] = true;
                }
            }
            catch (Exception) { }
            string ui = Pick(installed, SystemFonts.MessageBoxFont.FontFamily.Name, "Segoe UI Variable Text", "Segoe UI");
            string semi = Pick(installed, null, "Segoe UI Variable Text Semibold", "Segoe UI Semibold");
            string disp = Pick(installed, null, "Segoe UI Variable Display Semibold", "Segoe UI Semibold");
            string mono = Pick(installed, null, "Cascadia Mono", "Consolas", "Lucida Console");
            string icons = Pick(installed, null, "Segoe Fluent Icons", "Segoe MDL2 Assets");
            Ui = new Font(ui, 9.75f);
            UiSemibold = semi != null ? new Font(semi, 9.75f) : new Font(ui, 9.75f, FontStyle.Bold);
            Small = new Font(ui, 8.25f);
            SmallSemibold = semi != null ? new Font(semi, 8.25f) : new Font(ui, 8.25f, FontStyle.Bold);
            Title = disp != null ? new Font(disp, 14f) : new Font(ui, 14f, FontStyle.Bold);
            Mono = mono != null ? new Font(mono, 9.25f) : new Font(FontFamily.GenericMonospace, 9.25f);
            MonoSmall = mono != null ? new Font(mono, 8.25f) : new Font(FontFamily.GenericMonospace, 8.25f);
            MonoSemibold = new Font(Mono.FontFamily, 9.25f, FontStyle.Bold);
            MonoTitle = new Font(Mono.FontFamily, 13f, FontStyle.Bold);
            Icons = icons != null ? new Font(icons, 10.5f) : null;
            IconsSmall = icons != null ? new Font(icons, 7.5f) : null;
            UiName = Ui.Name;
            MonoName = Mono.Name;
        }

        static string Pick(Dictionary<string, bool> installed, string fallback, params string[] names)
        {
            foreach (string n in names) if (installed.ContainsKey(n)) return n;
            return fallback;
        }
    }

    public static class Glyphs
    {
        public const string Refresh = "";
        public const string Save = "";
        public const string Compare = "";
        public const string Watch = "";
        public const string Export = "";
        public const string Log = "";
        public const string Theme = "";
        public const string Info = "";
        public const string Shield = "";
        public const string Copy = "";
        public const string Search = "";
    }

    // More glyphs from Segoe Fluent Icons and Segoe MDL2 Assets, by code point.
    public static class Glyphs2
    {
        public const string Sync = "";
        public const string Settings = "";
        public const string Back = "";
        public const string Palette = "";
        public const string Calendar = "";
        public const string Folder = "";
        public const string Reset = "";
        public const string Keyboard = "";
        public const string Code = "";
        public const string Apps = "";
        public const string Device = "";
        public const string Help = "";
        public const string Clock = "";
    }

    // More glyphs, by code point.
    public static class Glyphs3
    {
        public const string Delete = "\uE74D";
        public const string Warning = "\uE7BA";
        public const string Accept = "\uE8FB";
        public const string History = "\uE81C";
        public const string Network = "\uE968";
        public const string Server = "\uE7F4";
        public const string Play = "\uE768";
        public const string Contact = "\uE77B";
    }
}
