namespace PolicyVice
{
    using System;
    using System.Collections.Generic;

    // Where settings are kept, so tests can use memory instead of HKCU\Software\PolicyVice.
    public interface ISettingStore
    {
        string Get(string name);
        // A null value removes the setting, so its default applies again.
        void Set(string name, string value);
    }

    public sealed class MemorySettingStore : ISettingStore
    {
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Get(string name)
        {
            string v;
            return Values.TryGetValue(name, out v) ? v : null;
        }

        public void Set(string name, string value)
        {
            if (value == null) Values.Remove(name);
            else Values[name] = value;
        }
    }

    // One subject of the Settings window.
    public sealed class SettingPage
    {
        public string Id, Title, Summary;
    }

    // One setting as Settings shows and finds it.
    public sealed class SettingDef
    {
        public string Id, Page, Title, Summary, More, Keywords;
        // The title of the row when another part of PolicyVice makes the row, such as Your storage or Updates.
        public string Row;
        // The values under HKCU\Software\PolicyVice and what each is when nothing is saved. Only settings with
        // defaults get the changed mark and are reset. Customers, sign-ins and Your storage have none.
        public string[] Keys = new string[0];
        public string[] Defaults = new string[0];

        public bool Resettable
        {
            get { return Keys.Length > 0 && Defaults.Length == Keys.Length; }
        }

        public bool Changed(ISettingStore s)
        {
            if (!Resettable || s == null) return false;
            for (int i = 0; i < Keys.Length; i++)
            {
                if (!Same(s.Get(Keys[i]), Defaults[i])) return true;
            }
            return false;
        }

        // Removes the saved values, so the defaults apply again.
        public int Reset(ISettingStore s)
        {
            if (!Resettable || s == null) return 0;
            int n = 0;
            foreach (string k in Keys)
            {
                if (s.Get(k) == null) continue;
                s.Set(k, null);
                n++;
            }
            return n;
        }

        // Nothing saved is the default. Yes and no are kept as 1 and 0, and some older values as true and false.
        static bool Same(string value, string fallback)
        {
            if (value == null) return true;
            string v = value.Trim();
            if (fallback == "1" || fallback == "0")
            {
                bool on = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                bool off = v == "0" || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase);
                if (on || off) return on == (fallback == "1");
            }
            return string.Equals(v, fallback, StringComparison.OrdinalIgnoreCase);
        }
    }

    // The value of a setting in words, as the changed list and the import show it.
    public static class SettingValues
    {
        // A saved value, or the default when nothing is saved.
        public static string Text(string key, string value, string fallback)
        {
            string v = value ?? fallback;
            if (v == null) return "";
            string t = v.Trim();
            int n;
            bool num = int.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            switch (key)
            {
                case "EventDays":
                    return num ? n + (n == 1 ? " day" : " days") : t;
                case LayoutChoice.PrefKey:
                    return string.Equals(t, LayoutChoice.New, StringComparison.OrdinalIgnoreCase) ? "New" : "Classic";
                case "TimeRange":
                    int at = Array.IndexOf(SettingsCatalog.RangeIds, t.ToLowerInvariant());
                    return at >= 0 ? SettingsCatalog.RangeLabels[at] : t;
                case "SignInMethod":
                    return string.Equals(t, "DeviceCode", StringComparison.OrdinalIgnoreCase) ? "A code" : "Browser";
                case "LogVicePath":
                    return t.Length == 0 ? "Found by PolicyVice" : t;
            }
            if (fallback == "1" || fallback == "0")
            {
                bool on = t == "1" || string.Equals(t, "true", StringComparison.OrdinalIgnoreCase);
                return on ? "On" : "Off";
            }
            return t;
        }

        // What a setting is now: each of its values that is saved, in words.
        public static string Now(SettingDef d, ISettingStore s)
        {
            return Join(d, s, false);
        }

        public static string Default(SettingDef d)
        {
            return Join(d, null, true);
        }

        static string Join(SettingDef d, ISettingStore s, bool defaults)
        {
            if (d == null || !d.Resettable) return "";
            List<string> parts = new List<string>();
            for (int i = 0; i < d.Keys.Length; i++)
            {
                string saved = defaults || s == null ? null : s.Get(d.Keys[i]);
                if (d.Keys.Length > 1 && !defaults && saved == null) continue;
                string t = Text(d.Keys[i], saved, d.Defaults[i]);
                parts.Add(d.Keys.Length > 1 ? d.Keys[i] + ": " + t : t);
            }
            if (parts.Count == 0) return Join(d, null, true);
            return string.Join("; ", parts.ToArray());
        }
    }

    // The subjects of the Settings window and every setting on them, in the order they are shown.
    public static class SettingsCatalog
    {
        public const string General = "general", Appearance = "appearance", Reading = "reading", Names = "names", Updates = "updates", LogVice = "logvice",
            Data = "data", Needs = "needs";

        // The time ranges of the new layout, with the words Settings shows. DefaultRange is 7d.
        public const string DefaultRange = "7d";
        public static readonly string[] RangeIds = { "24h", "3d", "7d", "30d", "90d" };
        public static readonly string[] RangeLabels = { "Last 24 hours", "Last 3 days", "Last 7 days", "Last 30 days", "Last 90 days" };
        public static readonly string[] RangeShort = { "24 h", "3 d", "7 d", "30 d", "90 d" };

        // The subject Settings opened on last.
        public const string LastPagePref = "SettingsPage";

        public static readonly SettingPage[] Pages =
        {
            P(General, "General", "The theme and where PolicyVice opens."),
            P(Appearance, "Appearance", "The layout of the window, the time range pages start with, and the sidebar."),
            P(Reading, "Reading", "How much of the MDM event log PolicyVice reads, and what Watch does after a sync."),
            P(Names, "Names and sign-in", "The sign-in to Intune: names of apps and scripts, the profiles that set each setting and the device in Intune."),
            P(Updates, "Updates", "The version you have and the newest on GitHub."),
            P(LogVice, "Vice tools", "LogVice and TrackVice: where they are, and the Open in buttons."),
            P(Data, "Data and privacy", "What PolicyVice keeps on this PC and what it sends."),
            P(Needs, "What you need", "The rights PolicyVice uses, and what each is used for."),
        };

        public static readonly SettingDef[] All =
        {
            D("theme", General, "Theme", "The colours of PolicyVice.",
                "Vice is the default. System follows the Windows app mode. Terminal and Amber have square corners and show numbers in a monospace font. The same themes as LogVice, PxeVice and TrackVice.",
                "appearance colour color dark light vice terminal amber synthwave", "Theme", Palettes.Default),
            D("openoverview", General, "Open on the Overview", "PolicyVice opens on the Overview. Turn it off to open on the Settings tab.", null, "start open first tab home", "OpenOnOverview", "1"),

            D("layout", Appearance, "Use the new layout", "The new layout has a sidebar and one time range for every page. The classic layout is the one PolicyVice has always had.",
                "You can switch back at any time. Nothing is lost or read again. Administrators can fix the choice for everyone with the value Layout (Classic or New) under HKLM\\SOFTWARE\\Policies\\PolicyVice.",
                "new layout classic sidebar redesign try new ui back to classic policy layout", LayoutChoice.PrefKey, LayoutChoice.Classic),
            D("timerange", Appearance, "Start with time range", "The range the pages of the new layout start with. You can change it at the top of a page.",
                "A change at the top of a page is for this run only. This is the range PolicyVice starts with. Events and changes are read for the days set under Reading.",
                "time range period days 24 hours 3 days 7 days 30 days 90 days", "TimeRange", "7d"),
            D("sidebar", Appearance, "Fold the sidebar", "Show only the icons of the sidebar. It also folds by itself when the window is narrow.",
                "Ctrl+B folds or unfolds it in the new layout.", "sidebar fold icons narrow collapse", "SidebarFolded", "0"),

            D("eventdays", Reading, "Days of MDM events", "How many days of errors and warnings to read from the DeviceManagement Admin event log, from 1 to 90.", "Applies the next time the device is read.", "event log days errors history admin", "EventDays", "7"),
            D("watchaftersync", Reading, "Start Watch after Sync", "Turn on Watch when a sync starts, so every policy change it brings is recorded on the Changes tab with the MDM events around it.", null, "watch changes mdm sync", "WatchAfterSync", "1"),
            D("adminrights", Reading, "Administrator rights", "Some keys, Resultant Set of Policy and Sync need administrator rights. Without them more owners show as Unknown.", null, "elevated admin uac restart rsop"),

            D("account", Names, "Account", "Who is signed in to Intune. Sign in with the account button at the top of the window.", "The sign-in is read-only and for this run of PolicyVice. Sign out forgets it.", "entra sign in sign out intune user account upn"),
            D("signinmethod", Names, "Sign in with", "How the sign-in works: through your browser, which can sign in by itself on a PC joined to Entra ID, or with a code you type on a web page.",
                "The browser opens the Microsoft sign-in page and comes back to this PC on http://localhost. Your own app registration needs the redirect address http://localhost under Mobile and desktop applications. A code needs no redirect address, but some tenants block it with Conditional Access. The sign-in window always has a link to switch. An administrator can set it for everyone with the policy value SignInMethod (Browser or DeviceCode).",
                "browser code device code sso single sign-on edge redirect localhost", "SignInMethod", "Browser"),
            D("stayin", Names, "Stay signed in", "Keep the sign-in on this PC, so PolicyVice signs in by itself next time.",
                "Only the refresh token is kept, encrypted with Windows DPAPI for your Windows user, in %LOCALAPPDATA%\\PolicyVice\\account-<tenant>.bin. Sign out removes it. An administrator can forbid it with the DWORD StaySignedIn = 0.", "remember refresh token dpapi keep silent"),
            D("clientid", Names, "Client ID", "The app registration that the sign-in uses. Empty uses Microsoft Graph Command Line Tools.",
                "Your own app needs the delegated permissions DeviceManagementManagedDevices.Read.All, DeviceManagementConfiguration.Read.All, DeviceManagementApps.Read.All and DeviceManagementScripts.Read.All, the redirect address http://localhost under Mobile and desktop applications (for the browser sign-in), and public client flows turned on. An administrator can set the client ID for everyone with the policy value ClientId, which takes the place of this one.",
                "entra app registration application graph tenant sign in", "GraphClientId", null),
            D("devicegroups", Names, "Groups of a device", "Also read the Entra groups of a device on the Devices tab. Optional, off by default.",
                "Needs two more read-only permissions, Device.Read.All and GroupMember.Read.All, and an administrator who allows them. The next sign-in asks for them. Without them the groups show as not read, and everything else works.", "devices groups membership entra permission consent device.read.all groupmember.read.all"),
            D("savednames", Names, "Saved names and profiles", "What was read from Intune for this tenant, kept so it shows next time without signing in.", "Forget removes the names, the profiles, the list of Intune devices and the saved sign-in of this tenant.", "cache forget delete names profiles devices intune"),
            D("signinpolicy", Names, "Set by your organization", "Rules your administrator set for sign-in.", null, "policy gpo disablesignin staysignedin clientid signinmethod"),

            D("updatecheck", Updates, "Check for updates", "Every time PolicyVice opens, and every 6 hours while it is open, it asks GitHub for the latest release. The Start page shows the answer.", "Nothing about you or this device is sent. Administrators can turn it off for everyone with the DWORD DisableUpdateCheck = 1 under HKLM\\SOFTWARE\\Policies\\PolicyVice.", "github version release", "UpdateCheck", "1"),
            D("updateinstall", Updates, "Install updates from PolicyVice", "Shows an Install button for a new version.", "PolicyVice downloads the MSI (or the exe when it is not installed), checks it against SHA256SUMS.txt, closes, installs and opens again. The MSI asks for administrator rights. The DWORD DisableUpdateInstall = 1 under the same key turns it off for everyone.", "github download msi", "UpdateInstall", "0"),
            D("version", Updates, "Version", "The version you have and when PolicyVice last asked GitHub.", null, "check now about"),

            D("logvice", LogVice, "LogVice", "Where LogVice is.", null, "log viewer browse locate", "LogVicePath", null),

            D("settingsfile", Data, "Where settings are stored", "In the registry, for your Windows user only.", null, "registry hkcu"),
            D("settingsexport", Data, "Settings file", "Save the settings that have a default to a file, or read them back from one, such as on another PC.",
                "The file holds only the settings Reset can put back: the theme, the layout, the days of events and the like. It never holds your sign-in, saved names, a client ID, usage data choices or anything an administrator sets with a policy. An import shows what it changes and asks first.",
                "export import backup json transfer copy another pc"),
            D("namecachefile", Data, "Saved names and profiles", "Names of Intune apps and scripts, and the profiles read for this device, one file of each for each tenant.", "IntuneNames-<tenant>.tsv and IntuneProfiles-<tenant>.json", "cache folder localappdata profiles"),
            D("devicelistfile", Data, "Saved list of Intune devices", "The list of devices on the Devices tab, kept so it shows next time without signing in. One file for each tenant.", "IntuneDevices-<tenant>.json in %LOCALAPPDATA%\\PolicyVice. It has the device names, users, serial numbers and compliance states that Intune gave, and when they were read. Forget under Names and sign-in removes it.", "cache folder localappdata devices list intune forget"),
            D("history", Data, "History of reads", "Saves each read that changed something, for 30 days and at most 200 reads, so the Overview can say what changed since last time.", "Reads from the command line, demo data and snapshot files are not saved. An administrator can turn it off for everyone with the DWORD DisableHistory = 1.", "changes since last time keep gz", "KeepHistory", "1"),
            D("historyfiles", Data, "Saved history", "The saved reads, as compressed files in %LOCALAPPDATA%\\PolicyVice\\History. Open the folder or remove them all.", null, "folder clear delete gz"),
            D("accountfile", Data, "Saved sign-in", "Only with Stay signed in: the encrypted refresh token, one file for each tenant.", null, "dpapi token account bin"),
            D("snapshots", Data, "Snapshots and reports", "Only where you save them. PolicyVice remembers the last folder.", null, "folder export json html csv", "SnapshotFolder", null),
            D("usagedata", Data, "Share usage data", "Off until you turn it on. Counts of what is used, never device names, tenants, users or policy values.",
                "When it is on, PolicyVice sends one small message a day about how it is used: the version, the Windows build, the theme and how often each page is opened. Turning it off deletes the install ID and the counts. An administrator can turn it off for everyone with the DWORD DisableUsageData = 1 under HKLM\\SOFTWARE\\Policies\\PolicyVice.",
                "telemetry usage statistics analytics application insights privacy anonymous", "UsageData", null),
            D("usageinfo", Data, "What is sent", "The next message, as it would be sent, and the install ID.", null, "telemetry usage json payload install id"),
            D("nothingsent", Data, "What PolicyVice sends", "Only the update check (a request to GitHub) and the Intune sign-in (Microsoft Graph, read-only) leave this PC by themselves. Usage data is sent only if you turn it on.",
                "Report a problem and Suggest a feature open your browser or mail program with text you can read first. Nothing is sent until you send it. Reading another PC or a snapshot file sends nothing to anyone.", "privacy telemetry network github graph usage"),

            D("needspolicy", Needs, "Reading policy", "Any user can read the MDM policy, Group Policy values and the policy registry that the account may open.", "Administrator rights add the keys that only administrators can open, Resultant Set of Policy and the ingested ADMX folder.", "rights permissions registry rsop"),
            D("needssync", Needs, "Sync", "Administrator rights, because Windows runs the MDM sync tasks as SYSTEM.", "The same as Sync under Settings > Accounts > Access work or school, but it also works when that page is not reachable.", "rights administrator mdm scheduled task"),
            D("needsnames", Needs, "Intune sign-in", "An Entra ID account that may read devices, apps, scripts and configuration in Intune, such as Intune read-only operator or Global Reader.", "PolicyVice asks for four read-only delegated permissions: DeviceManagementManagedDevices.Read.All, DeviceManagementConfiguration.Read.All, DeviceManagementApps.Read.All and DeviceManagementScripts.Read.All. Your administrator may have to approve the app once for the tenant.", "graph permissions role consent sign in profiles"),
            D("needsinstall", Needs, "Installing updates", "The MSI asks for administrator rights. The exe replaces itself, so it needs write access to its folder.", null, "rights msi update"),
        };

        static SettingPage P(string id, string title, string summary)
        {
            SettingPage p = new SettingPage();
            p.Id = id;
            p.Title = title;
            p.Summary = summary;
            return p;
        }

        // keyDefault holds pairs of a key and its default. A null default means the value has none, so it is not reset.
        static SettingDef D(string id, string page, string title, string summary, string more, string keywords, params string[] keyDefault)
        {
            SettingDef d = new SettingDef();
            d.Id = id;
            d.Page = page;
            d.Title = title;
            d.Summary = summary;
            d.More = more;
            d.Keywords = keywords;
            List<string> keys = new List<string>(), defaults = new List<string>();
            for (int i = 0; i + 1 < keyDefault.Length; i += 2)
            {
                keys.Add(keyDefault[i]);
                if (keyDefault[i + 1] != null) defaults.Add(keyDefault[i + 1]);
            }
            d.Keys = keys.ToArray();
            d.Defaults = defaults.ToArray();
            return d;
        }

        static SettingDef Row(SettingDef d, string row)
        {
            d.Row = row;
            return d;
        }

        public static SettingPage Page(string id)
        {
            foreach (SettingPage p in Pages) if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public static SettingDef Find(string id)
        {
            foreach (SettingDef d in All) if (d.Id == id) return d;
            return null;
        }

        public static List<SettingDef> On(string page)
        {
            List<SettingDef> l = new List<SettingDef>();
            foreach (SettingDef d in All) if (d.Page == page) l.Add(d);
            return l;
        }

        // The saved subject, or General when none is saved or it is not known any more.
        public static string Remembered(string stored)
        {
            SettingPage p = Page(stored);
            return p != null ? p.Id : General;
        }

        // Every setting that is not at its default, in the order of Settings.
        public static List<SettingDef> ChangedAll(ISettingStore s)
        {
            List<SettingDef> l = new List<SettingDef>();
            foreach (SettingPage p in Pages) l.AddRange(ChangedOn(p.Id, s));
            return l;
        }

        // Puts back the default of one setting. Returns how many saved values were removed.
        public static int ResetOne(string id, ISettingStore s)
        {
            SettingDef d = Find(id);
            return d == null ? 0 : d.Reset(s);
        }

        // Whether a change of this setting reads the device again when Settings closes (the days of events).
        public static bool ReadsAgain(string id)
        {
            return id == "eventdays";
        }

        public static string ApplyTextOf(string id)
        {
            return id == "layout" ? "The window changes when you close Settings, or at once on the Settings page." : null;
        }

        public static bool Resettable(string page)
        {
            foreach (SettingDef d in On(page)) if (d.Resettable) return true;
            return false;
        }

        public static List<SettingDef> ChangedOn(string page, ISettingStore s)
        {
            List<SettingDef> l = new List<SettingDef>();
            foreach (SettingDef d in On(page)) if (d.Changed(s)) l.Add(d);
            return l;
        }

        // Puts back the defaults of one subject. Returns how many saved values were removed.
        public static int Reset(string page, ISettingStore s)
        {
            int n = 0;
            foreach (SettingDef d in On(page)) n += d.Reset(s);
            return n;
        }

        // Settings whose name, description or subject has every word of the text. Names that match come first.
        public static List<SettingDef> Search(string text)
        {
            List<SettingDef> hits = new List<SettingDef>();
            string q = (text ?? "").Trim().ToLowerInvariant();
            if (q.Length == 0) return hits;
            string[] words = q.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            List<int> ranks = new List<int>();
            foreach (SettingDef d in All)
            {
                string title = d.Title.ToLowerInvariant();
                SettingPage p = Page(d.Page);
                string all = title + " " + (d.Summary ?? "") + " " + (d.More ?? "") + " " + (d.Keywords ?? "") + " " + (p != null ? p.Title : "");
                all = all.ToLowerInvariant();
                bool every = true, inTitle = true;
                foreach (string w in words)
                {
                    if (all.IndexOf(w, StringComparison.Ordinal) < 0) every = false;
                    if (title.IndexOf(w, StringComparison.Ordinal) < 0) inTitle = false;
                }
                if (!every) continue;
                int rank = title == q ? 0 : title.StartsWith(q, StringComparison.Ordinal) ? 1 : inTitle ? 2 : 3;
                int at = 0;
                while (at < hits.Count && ranks[at] <= rank) at++;
                hits.Insert(at, d);
                ranks.Insert(at, rank);
            }
            return hits;
        }
    }
}
