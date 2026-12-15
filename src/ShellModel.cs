namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The ids of the classic tabs, which the new layout reuses as its sub-pages. "reports" is a page of the new layout only.
    public static class ShellTabs
    {
        public const string Overview = "overview", Settings = "settings", Profiles = "profiles", Intune = "intune", Events = "events",
            Device = "device", Devices = "devices", Enroll = "enroll", Admx = "admx", Changes = "changes", Registry = "registry",
            Denied = "denied", Reports = "reports", AppSettings = "appsettings";

        public static readonly string[] Classic = { Overview, Devices, Settings, Profiles, Intune, Events, Device, Enroll, Admx, Changes, Registry, Denied };

        public static bool Is(string id)
        {
            return id != null && (id == Reports || id == AppSettings || Array.IndexOf(Classic, id) >= 0);
        }
    }

    // The pages of the sidebar, in order. Each page holds one or more classic tabs.
    public static class ShellPlaces
    {
        public const string Home = "home", Policies = "policies", Intune = "intune", Events = "events", ThisPc = "thispc",
            Devices = "devices", Reports = "reports";
        public static readonly string[] All = { Home, Policies, Intune, Events, ThisPc, Devices, Reports };

        public static bool Is(string id)
        {
            return id != null && Array.IndexOf(All, id) >= 0;
        }

        public static string Label(string id)
        {
            switch (id)
            {
                case Home: return "Home";
                case Policies: return "Policies";
                case Intune: return "Intune";
                case Events: return "Events";
                case ThisPc: return "This PC";
                case Devices: return "Devices";
                case Reports: return "Reports";
                default: return id ?? "";
            }
        }

        // The sidebar label: "This PC" becomes the name of the PC that is open over the network.
        public static string Label(string id, string remoteName)
        {
            if (id == ThisPc && !string.IsNullOrEmpty(remoteName)) return remoteName;
            return Label(id);
        }

        // The classic tabs of a page, in order.
        public static string[] TabsOf(string place)
        {
            switch (place)
            {
                case Home: return new string[] { ShellTabs.Overview };
                case Policies: return new string[] { ShellTabs.Settings, ShellTabs.Registry, ShellTabs.Admx, ShellTabs.Denied };
                case Intune: return new string[] { ShellTabs.Profiles, ShellTabs.Intune, ShellTabs.Enroll };
                case Events: return new string[] { ShellTabs.Events, ShellTabs.Changes };
                case ThisPc: return new string[] { ShellTabs.Device };
                case Devices: return new string[] { ShellTabs.Devices };
                case Reports: return new string[] { ShellTabs.Reports };
                default: return new string[0];
            }
        }

        // The page that holds a tab. An unknown tab belongs to Home.
        public static string PlaceOfTab(string tab)
        {
            foreach (string p in All)
                if (Array.IndexOf(TabsOf(p), tab) >= 0) return p;
            return Home;
        }

        // True when the page has a strip of sub-tabs.
        public static bool HasSubTabs(string place)
        {
            return TabsOf(place).Length > 1;
        }

        // The page that Ctrl+1 to Ctrl+7 or Alt+Home goes to, by number (0 based), or null.
        public static string ByIndex(int i)
        {
            return i >= 0 && i < All.Length ? All[i] : null;
        }

        // Whether the time range of the top bar changes what the page shows.
        public static bool UsesRange(string place, string tab)
        {
            if (place == Home || place == Events) return true;
            return false;
        }

        public static string RangeTip(string place)
        {
            if (place == Home) return "The days of the changes chart";
            if (place == Events) return "The time range of the events and the watch log";
            if (place == Devices) return "Devices lists every device, so it has no time range";
            return "This page has no time range";
        }

        // The name of the usage counter of a page.
        public static string Counter(string place)
        {
            return place == ThisPc ? "page_pc" : "page_" + place;
        }

        // The sentence under the title of a page, when no item is selected.
        public static string Sub(string place, string computer)
        {
            string pc = string.IsNullOrEmpty(computer) ? "this PC" : computer;
            switch (place)
            {
                case Home: return "What needs a look on " + pc;
                case Policies: return "Settings, policy registry, ADMX and the keys that could not be read on " + pc;
                case Intune: return "Intune profiles, apps and scripts, and enrollments on " + pc;
                case Events: return "MDM events and the changes PolicyVice recorded";
                case ThisPc: return "The device, its join state and its MDM enrollment";
                case Devices: return "Every Intune device of the tenant, read-only";
                case Reports: return "Reports and files of " + pc;
                default: return "";
            }
        }
    }

    // The rows of the sidebar that are not pages.
    public static class ShellTools
    {
        public const string Vice = "vice", Settings = "appsettings", Help = "help", Fold = "fold";
    }

    // When the sidebar folds to icons by itself.
    public static class ShellFold
    {
        public const int AutoBelow = 1000;

        public static bool ShouldFold(int clientWidth, bool saved, double scale)
        {
            return ShouldFold(clientWidth, saved, scale, false);
        }

        // openedNarrow: Ctrl+B opened the sidebar in a narrow window, for this session.
        public static bool ShouldFold(int clientWidth, bool saved, double scale, bool openedNarrow)
        {
            if (IsNarrow(clientWidth, scale)) return !openedNarrow;
            return saved;
        }

        public static bool IsNarrow(int clientWidth, double scale)
        {
            if (scale <= 0) scale = 1;
            return clientWidth < AutoBelow * scale;
        }
    }

    // How the sidebar rows fit the height of the window.
    public static class SidebarFit
    {
        public const int Rows = 11;

        // The height of one row: 44 when there is room, down to 30 in a low window.
        public static int RowHeight(int height, float scale)
        {
            if (scale <= 0) scale = 1;
            int top = (int)Math.Round((14 + 28 + 18) * scale), bottom = (int)Math.Round(10 * scale);
            int each = (height - top - bottom) / Rows;
            int max = (int)Math.Round(44 * scale), min = (int)Math.Round(30 * scale);
            return Math.Max(min, Math.Min(max, each));
        }
    }

    // How much of the top bar shows at a width.
    public static class TopBarFit
    {
        public const int Full = 0, Compact = 1, Tight = 2;

        public static int Mode(int width, float scale)
        {
            if (scale <= 0) scale = 1;
            if (width >= 900 * scale) return Full;
            if (width >= 640 * scale) return Compact;
            return Tight;
        }
    }

    // The keys of the new layout. System.Windows.Forms.Keys values, so this file needs no reference to Windows Forms.
    public static class ShellKeys
    {
        const int Control = 0x20000, Shift = 0x10000, Alt = 0x40000;
        const int Tab = 0x09, PageUp = 0x21, PageDown = 0x22, Home = 0x24, D1 = 0x31, B = 0x42, K = 0x4B, P = 0x50;

        // The page of Ctrl+1 to Ctrl+7, or null.
        public static string PlaceOf(int keyData)
        {
            if ((keyData & ~0xFFFF) != Control) return null;
            int code = keyData & 0xFFFF;
            return code >= D1 && code < D1 + ShellPlaces.All.Length ? ShellPlaces.All[code - D1] : null;
        }

        public static bool IsHome(int keyData)
        {
            return keyData == (Alt | Home);
        }

        public static bool IsFold(int keyData)
        {
            return keyData == (Control | B);
        }

        // Ctrl+K and Ctrl+P, in both layouts.
        public static bool IsPalette(int keyData)
        {
            return keyData == (Control | K) || keyData == (Control | P);
        }

        // 1 next sub-tab, -1 the one before, 0 not a sub-tab key. Alt keys (Back and Forward) never count.
        public static int TabStep(int keyData)
        {
            if ((keyData & Alt) != 0 || (keyData & Control) == 0) return 0;
            int code = keyData & 0xFFFF;
            bool shift = (keyData & Shift) != 0;
            if (code == Tab) return shift ? -1 : 1;
            if (shift) return 0;
            if (code == PageDown) return 1;
            if (code == PageUp) return -1;
            return 0;
        }
    }

    // Where a link of the Home page leads in the new layout: a tab (and so a page), or a window of its own.
    public sealed class LinkTarget
    {
        public string Tab, Dialog;
    }

    public static class ShellLinks
    {
        // Every kind an OverviewLink has. A kind that is not known gives null.
        public static LinkTarget Target(string kind, string arg)
        {
            LinkTarget t = new LinkTarget();
            switch (kind)
            {
                case "tab":
                    if (!ShellTabs.Is(arg)) return null;
                    t.Tab = arg;
                    return t;
                case "setting":
                case "filter":
                case "layer":
                case "source":
                    t.Tab = ShellTabs.Settings;
                    return t;
                case "ime": t.Tab = ShellTabs.Intune; return t;
                case "event": t.Tab = ShellTabs.Events; return t;
                case "profile": t.Tab = ShellTabs.Profiles; return t;
                case "history":
                case "signin":
                case "settings":
                case "help":
                case "about":
                    t.Dialog = kind;
                    return t;
                default: return null;
            }
        }

        public static readonly string[] Kinds = { "tab", "setting", "ime", "event", "filter", "layer", "source", "history", "profile", "signin", "settings", "help", "about" };
    }

    // The cards of the Reports page. They call code that exists: the page has no data of its own.
    public sealed class ReportCardDef
    {
        public readonly string Id, Title, Text, Button;

        public ReportCardDef(string id, string title, string text, string button)
        {
            Id = id;
            Title = title;
            Text = text;
            Button = button;
        }
    }

    public static class ReportCards
    {
        public const string Device = "device", Html = "html", Csv = "csv", Snapshot = "snapshot", Ticket = "ticket", Collect = "collect";

        public static readonly ReportCardDef[] All =
        {
            new ReportCardDef(Device, "Device report", "One page about the device, as HTML and PDF. Good to hand to a customer.", "Save report…"),
            new ReportCardDef(Html, "HTML report", "Every setting with its source, value and findings, in one file.", "Save HTML…"),
            new ReportCardDef(Csv, "Settings as CSV", "All settings in a table for Excel or a script.", "Save CSV…"),
            new ReportCardDef(Snapshot, "Snapshot", "The whole read as a file. Open it later, or compare it with another read.", "Save snapshot…"),
            new ReportCardDef(Ticket, "Copy for ticket", "A short text about this device for a mail or a ticket.", "Copy"),
            new ReportCardDef(Collect, "Collect diagnostics", "One zip with what a helpdesk needs for a policy problem. It is not masked: check it before you share it.", "Collect…")
        };

        // Why a card is off, or null when it works. thisPc: the PC open is this PC (not a snapshot file, a PC over the network or the demo).
        public static string Reason(string id, bool hasData, bool thisPc, bool collectReady)
        {
            if (id == Collect)
            {
                if (!collectReady) return "Not available in this build.";
                if (!thisPc) return "Collect diagnostics reads this PC. Go back to this PC first.";
                return null;
            }
            return hasData ? null : "Read the device first.";
        }
    }

    // What the source chip of the top bar says, and the menu behind it.
    public static class SourceChip
    {
        public static string Text(bool demo, string snapshotFile, string remoteName, string computer)
        {
            if (!string.IsNullOrEmpty(remoteName)) return remoteName + " over the network";
            if (!string.IsNullOrEmpty(snapshotFile)) return "Snapshot: " + FileName(snapshotFile);
            if (demo) return "Demo data";
            return string.IsNullOrEmpty(computer) ? "This PC" : "This PC · " + computer;
        }

        static string FileName(string path)
        {
            int i = path.LastIndexOfAny(new char[] { '\\', '/' });
            return i >= 0 ? path.Substring(i + 1) : path;
        }
    }

    // The pure part of the Home page: which days of the chart show.
    public static class HomeChart
    {
        // The last n values of days (oldest first), or all of them when there are fewer.
        public static int[] Last(int[] days, int n)
        {
            if (days == null) return null;
            if (n >= days.Length) return days;
            int[] r = new int[n];
            Array.Copy(days, days.Length - n, r, 0, n);
            return r;
        }
    }
}
