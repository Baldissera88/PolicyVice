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

    // The subjects of the Settings window and every setting on them, in the order they are shown.
    public static class SettingsCatalog
    {
        public const string General = "general", Reading = "reading", Names = "names", Updates = "updates", LogVice = "logvice",
            Data = "data", Needs = "needs";

        // The subject Settings opened on last.
        public const string LastPagePref = "SettingsPage";

        public static readonly SettingPage[] Pages =
        {
            P(General, "General", "The theme and where PolicyVice opens."),
            P(Reading, "Reading", "How much of the MDM event log PolicyVice reads, and what Watch does after a sync."),
            P(Names, "Names and sign-in", "The sign-in to Intune: names of apps and scripts, the profiles that set each setting and the device in Intune."),
            P(Updates, "Updates", "The version you have and the newest on GitHub."),
            P(LogVice, "LogVice", "Where LogVice is, for the Open in LogVice buttons."),
            P(Data, "Data and privacy", "What PolicyVice keeps on this PC and what it sends."),
            P(Needs, "What you need", "The rights PolicyVice uses, and what each is used for."),
        };

        public static readonly SettingDef[] All =
        {
            D("theme", General, "Theme", "The colours of PolicyVice.",
                "Vice is the default. System follows the Windows app mode. Terminal and Amber have square corners and show numbers in a monospace font. The same themes as LogVice, PxeVice and TrackVice.",
                "appearance colour color dark light vice terminal amber synthwave", "Theme", Palettes.Default),
            D("openoverview", General, "Open on the Overview", "PolicyVice opens on the Overview. Turn it off to open on the Settings tab.", null, "start open first tab home", "OpenOnOverview", "1"),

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

            D("updatecheck", Updates, "Check for updates", "A few seconds after PolicyVice opens, and every 6 hours while it is open, it asks GitHub for the latest release.", "Nothing about you or this device is sent. Administrators can turn it off for everyone with the DWORD DisableUpdateCheck = 1 under HKLM\\SOFTWARE\\Policies\\PolicyVice.", "github version release", "UpdateCheck", "1"),
            D("updateinstall", Updates, "Install updates from PolicyVice", "Shows an Install button for a new version.", "PolicyVice downloads the MSI (or the exe when it is not installed), checks it against SHA256SUMS.txt, closes, installs and opens again. The MSI asks for administrator rights. The DWORD DisableUpdateInstall = 1 under the same key turns it off for everyone.", "github download msi", "UpdateInstall", "0"),
            D("version", Updates, "Version", "The version you have and when PolicyVice last asked GitHub.", null, "check now about"),

            D("logvice", LogVice, "LogVice", "Where LogVice is.", null, "log viewer browse locate", "LogVicePath", null),

            D("settingsfile", Data, "Where settings are stored", "In the registry, for your Windows user only.", null, "registry hkcu"),
            D("namecachefile", Data, "Saved names and profiles", "Names of Intune apps and scripts, and the profiles read for this device, one file of each for each tenant.", "IntuneNames-<tenant>.tsv and IntuneProfiles-<tenant>.json", "cache folder localappdata profiles"),
            D("devicelistfile", Data, "Saved list of Intune devices", "The list of devices on the Devices tab, kept so it shows next time without signing in. One file for each tenant.", "IntuneDevices-<tenant>.json in %LOCALAPPDATA%\\PolicyVice. It has the device names, users, serial numbers and compliance states that Intune gave, and when they were read. Forget under Names and sign-in removes it.", "cache folder localappdata devices list intune forget"),
            D("history", Data, "History of reads", "Saves each read that changed something, for 30 days and at most 200 reads, so the Overview can say what changed since last time.", "Reads from the command line, demo data and snapshot files are not saved. An administrator can turn it off for everyone with the DWORD DisableHistory = 1.", "changes since last time keep gz", "KeepHistory", "1"),
            D("historyfiles", Data, "Saved history", "The saved reads, as compressed files in %LOCALAPPDATA%\\PolicyVice\\History. Open the folder or remove them all.", null, "folder clear delete gz"),
            D("accountfile", Data, "Saved sign-in", "Only with Stay signed in: the encrypted refresh token, one file for each tenant.", null, "dpapi token account bin"),
            D("snapshots", Data, "Snapshots and reports", "Only where you save them. PolicyVice remembers the last folder.", null, "folder export json html csv", "SnapshotFolder", null),
            D("nothingsent", Data, "What PolicyVice sends", "Nothing by itself. Only the update check (a request to GitHub) and the Intune sign-in (Microsoft Graph, read-only) leave this PC.", "Report a problem and Suggest a feature open your browser or mail program with text you can read first. Nothing is sent until you send it.", "privacy telemetry network github graph"),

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
