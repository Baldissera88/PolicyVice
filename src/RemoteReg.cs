namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;
    using System.Threading;

    // The registry of another PC through WMI: the StdRegProv class in \\<pc>\root\default (DCOM, no Remote Registry service needed).
    // Return codes are Windows error numbers: 0 is success, 2 and 3 mean not found, 5 means access denied. See docs/research/remote.md.
    public interface IStdRegProv : IDisposable
    {
        uint EnumKey(uint hive, string sub, out string[] names);
        // names is null when the key has no values. types has the REG_ number of each name (1 SZ, 2 EXPAND_SZ, 3 BINARY, 4 DWORD, 7 MULTI_SZ, 11 QWORD).
        uint EnumValues(uint hive, string sub, out string[] names, out int[] types);
        // value is a string (1, 2), byte[] (3), uint (4), string[] (7) or ulong (11).
        uint GetValue(uint hive, string sub, string name, int type, out object value);
        // Several values of one key in one go. Fills codes[i] and values[i]. A live source may read them in parallel.
        void GetValues(uint hive, string sub, string[] names, int[] types, uint[] codes, object[] values);
    }

    // IRegSource over a StdRegProv. Same view as LiveRegistry: HKLM, HKU, and HKCU (read as HKU of the signed-in user, because the
    // registry provider cannot read the HKCU of another PC), values as unsigned numbers, hex for binary, "; " between multi strings.
    public sealed class StdRegSource : IRegSource, IHasJoinSource, IDisposable
    {
        public const uint HKLM = 0x80000002;
        public const uint HKU = 0x80000003;
        // After this many reads of one key, the other values of that key are read in one go.
        public const int PrefetchAfter = 3;

        sealed class KeyData
        {
            public bool Exists;
            public string[] Names = new string[0];
            public Dictionary<string, int> Types = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, RegValue> Values = new Dictionary<string, RegValue>(StringComparer.OrdinalIgnoreCase);
            public bool Requested;
            public bool All;
            public int Gets;
        }

        readonly IStdRegProv prov;
        readonly string pc;
        readonly CancellationToken cancel;
        readonly object gate = new object();
        readonly List<string> denied = new List<string>();
        readonly Dictionary<string, string[]> subCache = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, KeyData> keyCache = new Dictionary<string, KeyData>(StringComparer.OrdinalIgnoreCase);
        string userSid;
        RemoteIssue fatal;
        int unexpected;
        string firstUnexpected;
        int successes;

        public StdRegSource(IStdRegProv prov, string computer, string userSid)
            : this(prov, computer, userSid, CancellationToken.None)
        {
        }

        public StdRegSource(IStdRegProv prov, string computer, string userSid, CancellationToken cancel)
        {
            if (prov == null) throw new ArgumentNullException("prov");
            this.prov = prov;
            pc = computer ?? "the PC";
            this.userSid = userSid;
            this.cancel = cancel;
        }

        public List<string> Denied
        {
            get { return denied; }
        }

        // HKCU paths are read from HKU\<this SID>. Empty means nobody is signed in, so HKCU is empty.
        public string UserSid
        {
            get { return userSid; }
            set { userSid = value; }
        }

        // Set when the connection itself failed (RPC unavailable, access denied, timeout): the rest of the reads were skipped.
        public RemoteIssue Fatal
        {
            get { lock (gate) { return fatal; } }
        }

        // Calls that returned an error other than "not found" and "access denied". Shown as one note, not one per key.
        public int Unexpected
        {
            get { lock (gate) { return unexpected; } }
        }

        public string FirstUnexpected
        {
            get { lock (gate) { return firstUnexpected; } }
        }

        public IJoinSource Join;

        public IJoinSource JoinSource
        {
            get { return Join; }
        }

        public void Dispose()
        {
            prov.Dispose();
        }

        // "HKLM\SOFTWARE\x" gives hive and "SOFTWARE\x". False for a hive that cannot be read.
        public bool Map(string path, out uint hive, out string sub)
        {
            hive = 0;
            sub = "";
            if (string.IsNullOrEmpty(path)) return false;
            int i = path.IndexOf('\\');
            string h = i < 0 ? path : path.Substring(0, i);
            sub = i < 0 ? "" : path.Substring(i + 1).Trim('\\');
            switch (h.ToUpperInvariant())
            {
                case "HKLM": hive = HKLM; return true;
                case "HKU": hive = HKU; return true;
                case "HKCU":
                    if (string.IsNullOrEmpty(userSid)) return false;
                    hive = HKU;
                    sub = sub.Length == 0 ? userSid : userSid + "\\" + sub;
                    return true;
                default: return false;
            }
        }

        static string CacheKey(uint hive, string sub)
        {
            return hive.ToString("X8", CultureInfo.InvariantCulture) + "|" + sub;
        }

        bool Stopped()
        {
            if (fatal != null) return true;
            if (cancel.IsCancellationRequested)
            {
                fatal = new RemoteIssue(RemoteProblem.Cancelled, "The read was cancelled.", "", true);
                return true;
            }
            return false;
        }

        void Fail(Exception ex)
        {
            RemoteIssue i = RemoteErrors.Explain(ex, "Registry", pc);
            if (i.Fatal)
            {
                if (fatal == null) fatal = i;
                return;
            }
            unexpected++;
            if (firstUnexpected == null) firstUnexpected = i.Sentence;
            GiveUp(i);
        }

        // Many different failures and not one success: something is wrong with the whole path, so stop.
        void GiveUp(RemoteIssue i)
        {
            if (unexpected >= 50 && successes == 0 && fatal == null)
                fatal = i ?? new RemoteIssue(RemoteProblem.Other, "The registry of " + pc + " could not be read: " + firstUnexpected, "Check that the account is an administrator on that PC.", true);
        }

        void Deny(string path)
        {
            if (!denied.Contains(path)) denied.Add(path);
        }

        public string[] SubKeys(string path)
        {
            lock (gate)
            {
                uint hive;
                string sub;
                if (!Map(path, out hive, out sub) || Stopped()) return new string[0];
                string ck = CacheKey(hive, sub);
                string[] cached;
                if (subCache.TryGetValue(ck, out cached)) return (string[])cached.Clone();
                string[] names = null;
                uint code;
                try { code = prov.EnumKey(hive, sub, out names); }
                catch (Exception ex)
                {
                    Fail(ex);
                    return new string[0];
                }
                string[] result = new string[0];
                if (code == 0)
                {
                    successes++;
                    result = names ?? new string[0];
                    Array.Sort(result, StringComparer.OrdinalIgnoreCase);
                }
                else if (RemoteErrors.IsAccessDenied(code)) Deny(path);
                else if (!RemoteErrors.IsMissing(code)) Odd(code, "list the keys under " + path);
                subCache[ck] = result;
                return (string[])result.Clone();
            }
        }

        void Odd(uint code, string what)
        {
            unexpected++;
            if (firstUnexpected == null) firstUnexpected = "Windows returned error " + code.ToString(CultureInfo.InvariantCulture) + " when PolicyVice tried to " + what + ".";
            GiveUp(null);
        }

        KeyData Load(string path, uint hive, string sub)
        {
            string ck = CacheKey(hive, sub);
            KeyData k;
            if (keyCache.TryGetValue(ck, out k)) return k;
            k = new KeyData();
            string[] names = null;
            int[] types = null;
            uint code;
            try { code = prov.EnumValues(hive, sub, out names, out types); }
            catch (Exception ex)
            {
                Fail(ex);
                return null;
            }
            if (code == 0)
            {
                successes++;
                k.Exists = true;
                if (names != null)
                {
                    k.Names = names;
                    for (int i = 0; i < names.Length; i++)
                        k.Types[names[i] ?? ""] = types != null && i < types.Length ? types[i] : 0;
                }
            }
            else if (RemoteErrors.IsAccessDenied(code)) Deny(path);
            else if (!RemoteErrors.IsMissing(code)) Odd(code, "list the values of " + path);
            keyCache[ck] = k;
            return k;
        }

        public string[] ValueNames(string path)
        {
            lock (gate)
            {
                uint hive;
                string sub;
                if (!Map(path, out hive, out sub) || Stopped()) return new string[0];
                KeyData k = Load(path, hive, sub);
                if (k == null || !k.Exists) return new string[0];
                // The caller is going to read the values of this key, so read them together.
                k.Requested = true;
                return (string[])k.Names.Clone();
            }
        }

        public RegValue Get(string path, string name)
        {
            lock (gate)
            {
                uint hive;
                string sub;
                if (!Map(path, out hive, out sub) || Stopped()) return null;
                KeyData k = Load(path, hive, sub);
                if (k == null || !k.Exists) return null;
                name = name ?? "";
                int type;
                if (!k.Types.TryGetValue(name, out type)) return null;
                RegValue v;
                if (k.Values.TryGetValue(name, out v)) return v;
                k.Gets++;
                if (!k.All && k.Names.Length > 1 && (k.Requested || k.Gets >= PrefetchAfter))
                {
                    Prefetch(path, hive, sub, k);
                    if (k.Values.TryGetValue(name, out v)) return v;
                    return null;
                }
                object value;
                uint code;
                try { code = prov.GetValue(hive, sub, name, type, out value); }
                catch (Exception ex)
                {
                    Fail(ex);
                    return null;
                }
                return Store(path, k, name, type, code, value);
            }
        }

        void Prefetch(string path, uint hive, string sub, KeyData k)
        {
            List<string> names = new List<string>();
            List<int> types = new List<int>();
            foreach (string n in k.Names)
            {
                string nn = n ?? "";
                if (k.Values.ContainsKey(nn)) continue;
                names.Add(nn);
                types.Add(k.Types[nn]);
            }
            k.All = true;
            if (names.Count == 0) return;
            uint[] codes = new uint[names.Count];
            object[] values = new object[names.Count];
            try { prov.GetValues(hive, sub, names.ToArray(), types.ToArray(), codes, values); }
            catch (Exception ex)
            {
                Fail(ex);
                return;
            }
            for (int i = 0; i < names.Count; i++) Store(path, k, names[i], types[i], codes[i], values[i]);
        }

        RegValue Store(string path, KeyData k, string name, int type, uint code, object value)
        {
            if (code == 0)
            {
                successes++;
                RegValue v = ToValue(type, value);
                k.Values[name] = v;
                return v;
            }
            if (RemoteErrors.IsAccessDenied(code)) Deny(path);
            else if (!RemoteErrors.IsMissing(code)) Odd(code, "read " + path + "\\" + name);
            return null;
        }

        public static string KindName(int type)
        {
            switch (type)
            {
                case 1: return "REG_SZ";
                case 2: return "REG_EXPAND_SZ";
                case 3: return "REG_BINARY";
                case 4: return "REG_DWORD";
                case 7: return "REG_MULTI_SZ";
                case 11: return "REG_QWORD";
                default: return "REG_NONE";
            }
        }

        public static RegValue ToValue(int type, object value)
        {
            if (value == null) return new RegValue(KindName(type), "");
            return new RegValue(KindName(type), LiveRegistry.Format(value));
        }
    }

    // ---- Signed-in users of the other PC ----

    public sealed class RemoteUser
    {
        public string Sid;
        public string Domain;
        public string Name;
        public bool IsConsole;

        public string Account
        {
            get { return string.IsNullOrEmpty(Domain) ? Name : Domain + "\\" + Name; }
        }
    }

    public static class RemoteUsers
    {
        // Domain users (S-1-5-21-...) and Entra ID users (S-1-12-1-...). The _Classes hives and the service accounts do not match.
        static readonly Regex RxUserSid = new Regex(@"^S-1-(5-21|12-1)(-\d+)+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsUserSid(string sid)
        {
            return sid != null && RxUserSid.IsMatch(sid);
        }

        // The users with a loaded profile (HKU), the signed-in one first. Each user's name comes from HKU\<SID>\Volatile Environment.
        // consoleUser is DOMAIN\name from Win32_ComputerSystem.UserName, consoleSid from the owner of explorer.exe. Both may be null.
        public static List<RemoteUser> Find(IRegSource reg, string consoleUser, string consoleSid)
        {
            List<RemoteUser> list = new List<RemoteUser>();
            foreach (string sid in reg.SubKeys("HKU"))
            {
                if (!IsUserSid(sid)) continue;
                RemoteUser u = new RemoteUser();
                u.Sid = sid;
                string env = @"HKU\" + sid + @"\Volatile Environment";
                RegValue n = reg.Get(env, "USERNAME");
                RegValue d = reg.Get(env, "USERDOMAIN");
                u.Name = n == null ? null : n.Data;
                u.Domain = d == null ? null : d.Data;
                list.Add(u);
            }
            RemoteUser console = null;
            if (!string.IsNullOrEmpty(consoleSid))
                foreach (RemoteUser u in list)
                    if (string.Equals(u.Sid, consoleSid, StringComparison.OrdinalIgnoreCase)) { console = u; break; }
            if (console == null && !string.IsNullOrEmpty(consoleUser))
                foreach (RemoteUser u in list)
                    if (!string.IsNullOrEmpty(u.Name) && string.Equals(u.Account, consoleUser, StringComparison.OrdinalIgnoreCase)) { console = u; break; }
            // One interactive user and nothing else to go by: that is the one.
            if (console == null && string.IsNullOrEmpty(consoleUser) && string.IsNullOrEmpty(consoleSid))
            {
                RemoteUser only = null;
                int n = 0;
                foreach (RemoteUser u in list) if (!string.IsNullOrEmpty(u.Name)) { only = u; n++; }
                if (n == 1) console = only;
            }
            if (console != null)
            {
                console.IsConsole = true;
                list.Remove(console);
                list.Insert(0, console);
            }
            // A signed-in user without a Volatile Environment still has a SID, so a name from the console user fills it in.
            if (console != null && string.IsNullOrEmpty(console.Name) && !string.IsNullOrEmpty(consoleUser))
            {
                int i = consoleUser.IndexOf('\\');
                console.Domain = i > 0 ? consoleUser.Substring(0, i) : null;
                console.Name = i >= 0 ? consoleUser.Substring(i + 1) : consoleUser;
            }
            return list;
        }

        // The SID to read as "current user" (HKCU), or null.
        public static string CurrentSid(List<RemoteUser> users)
        {
            foreach (RemoteUser u in users) if (u.IsConsole) return u.Sid;
            return null;
        }
    }

    // ---- Wrappers that report progress, stop on cancel and keep a slow PC from hanging the app ----

    public sealed class ProgressRegSource : IRegSource, IHasJoinSource
    {
        readonly IRegSource inner;
        readonly ProgressReporter progress;
        readonly CancellationToken cancel;
        readonly int expected;
        int calls;

        public ProgressRegSource(IRegSource inner, ProgressReporter progress, CancellationToken cancel, int expectedCalls)
        {
            this.inner = inner;
            this.progress = progress;
            this.cancel = cancel;
            expected = expectedCalls;
        }

        public int Calls
        {
            get { return calls; }
        }

        public List<string> Denied
        {
            get { return inner.Denied; }
        }

        public IJoinSource JoinSource
        {
            get
            {
                IHasJoinSource h = inner as IHasJoinSource;
                return h == null ? null : h.JoinSource;
            }
        }

        void Tick(string path)
        {
            int n = Interlocked.Increment(ref calls);
            if (progress != null) progress.Report(RemoteSteps.Registry, RemoteSteps.RegistryPercent(n, expected), path);
        }

        public string[] SubKeys(string path)
        {
            if (cancel.IsCancellationRequested) return new string[0];
            Tick(path);
            return inner.SubKeys(path);
        }

        public string[] ValueNames(string path)
        {
            if (cancel.IsCancellationRequested) return new string[0];
            Tick(path);
            return inner.ValueNames(path);
        }

        public RegValue Get(string path, string name)
        {
            if (cancel.IsCancellationRequested) return null;
            Tick(path);
            return inner.Get(path, name);
        }
    }

    public sealed class ProgressRsop : IRsopSource, IUserRsopSource
    {
        readonly IRsopSource inner;
        readonly ProgressReporter progress;
        readonly CancellationToken cancel;

        public ProgressRsop(IRsopSource inner, ProgressReporter progress, CancellationToken cancel)
        {
            this.inner = inner;
            this.progress = progress;
            this.cancel = cancel;
        }

        public List<RsopValue> ComputerValues(out string note)
        {
            if (cancel.IsCancellationRequested || inner == null)
            {
                note = "Resultant Set of Policy was not read.";
                return new List<RsopValue>();
            }
            if (progress != null) progress.Report(RemoteSteps.GroupPolicy, 0, "Computer Group Policy");
            return inner.ComputerValues(out note);
        }

        public List<RsopValue> UserValues(string sid, out string note)
        {
            IUserRsopSource users = inner as IUserRsopSource;
            if (cancel.IsCancellationRequested || users == null)
            {
                note = "User Group Policy was not read.";
                return new List<RsopValue>();
            }
            if (progress != null) progress.Report(RemoteSteps.GroupPolicy, 0, "User Group Policy");
            return users.UserValues(sid, out note);
        }
    }

    // Reads events with a time limit, because an event log call over RPC has none.
    public sealed class GuardedEvents : IEventSource, ISourceNote
    {
        readonly IEventSource inner;
        readonly ProgressReporter progress;
        readonly CancellationToken cancel;
        readonly TimeSpan timeout;
        string note;

        public GuardedEvents(IEventSource inner, ProgressReporter progress, CancellationToken cancel, TimeSpan timeout)
        {
            this.inner = inner;
            this.progress = progress;
            this.cancel = cancel;
            this.timeout = timeout;
        }

        public string Note
        {
            get { return note; }
        }

        public List<EventItem> Read(string channel, DateTime since, bool errorsOnly)
        {
            note = null;
            List<EventItem> list = new List<EventItem>();
            if (cancel.IsCancellationRequested) return list;
            if (progress != null) progress.Report(RemoteSteps.Events, 0, channel);
            List<EventItem> got = null;
            string innerNote = null;
            Exception error;
            bool done = Guard.Run(delegate
            {
                got = inner.Read(channel, since, errorsOnly);
                ISourceNote n = inner as ISourceNote;
                if (n != null) innerNote = n.Note;
            }, timeout, out error);
            if (!done)
            {
                note = "The event log did not answer within " + (int)timeout.TotalSeconds + " seconds.";
                return list;
            }
            if (error != null)
            {
                note = "The event log could not be read: " + error.Message.Trim();
                return list;
            }
            note = innerNote;
            if (progress != null) progress.Report(RemoteSteps.Events, 100, channel);
            return got ?? list;
        }
    }
}
