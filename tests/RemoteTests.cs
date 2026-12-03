namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;

    // Reading another PC. The Windows calls cannot run here, so these tests cover everything around them:
    // names, network checks, error sentences, the registry adapter, users, progress, the service restore, and a whole read with fakes.

    sealed class FakeNet : INetProbe
    {
        public Dictionary<string, string> Dns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool P135 = true, P445 = true, Pings = true;
        public List<string> Resolved = new List<string>();

        public string[] Resolve(string host)
        {
            Resolved.Add(host);
            string a;
            return Dns.TryGetValue(host, out a) ? new string[] { a } : new string[0];
        }

        public bool TcpOpen(string address, int port, int timeoutMs)
        {
            return port == 135 ? P135 : port == 445 ? P445 : false;
        }

        public bool Ping(string address, int timeoutMs)
        {
            return Pings;
        }
    }

    // A registry of keys and typed values, answering like StdRegProv: 0 found, 2 not found, 5 access denied.
    sealed class FakeStd : IStdRegProv
    {
        public sealed class Val
        {
            public int Type;
            public object Data;
        }

        readonly Dictionary<string, Dictionary<string, Val>> keys = new Dictionary<string, Dictionary<string, Val>>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int EnumKeyCalls, EnumValuesCalls, GetCalls, BatchCalls, BatchItems;
        public Exception Throw;
        public uint OddCode;
        public bool Disposed;

        static string K(uint hive, string sub)
        {
            return (hive == StdRegSource.HKLM ? "HKLM" : hive == StdRegSource.HKU ? "HKU" : "H" + hive) + (sub.Length > 0 ? "\\" + sub : "");
        }

        public void Set(string path, string name, int type, object data)
        {
            Ensure(path)[name] = new Val { Type = type, Data = data };
        }

        Dictionary<string, Val> Ensure(string path)
        {
            Dictionary<string, Val> v;
            if (!keys.TryGetValue(path, out v))
            {
                v = new Dictionary<string, Val>(StringComparer.OrdinalIgnoreCase);
                keys[path] = v;
                int i = path.LastIndexOf('\\');
                if (i > 0) Ensure(path.Substring(0, i));
                else if (!keys.ContainsKey(path)) keys[path] = v;
            }
            return v;
        }

        public void Block(string path)
        {
            Ensure(path);
            blocked.Add(path);
        }

        public uint EnumKey(uint hive, string sub, out string[] names)
        {
            EnumKeyCalls++;
            if (Throw != null) throw Throw;
            names = null;
            string p = K(hive, sub);
            if (blocked.Contains(p)) return 5;
            if (OddCode != 0) return OddCode;
            if (sub.Length > 0 && !keys.ContainsKey(p)) return 2;
            List<string> l = new List<string>();
            string prefix = p + "\\";
            foreach (string k in keys.Keys)
            {
                if (!k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string rest = k.Substring(prefix.Length);
                if (rest.IndexOf('\\') < 0) l.Add(rest);
            }
            // The provider returns null when there is nothing.
            names = l.Count == 0 ? null : l.ToArray();
            return 0;
        }

        public uint EnumValues(uint hive, string sub, out string[] names, out int[] types)
        {
            EnumValuesCalls++;
            if (Throw != null) throw Throw;
            names = null;
            types = null;
            string p = K(hive, sub);
            if (blocked.Contains(p)) return 5;
            if (OddCode != 0) return OddCode;
            Dictionary<string, Val> v;
            if (!keys.TryGetValue(p, out v)) return 2;
            if (v.Count == 0) return 0;
            names = new string[v.Count];
            types = new int[v.Count];
            int i = 0;
            foreach (KeyValuePair<string, Val> kv in v)
            {
                names[i] = kv.Key;
                types[i] = kv.Value.Type;
                i++;
            }
            return 0;
        }

        public uint GetValue(uint hive, string sub, string name, int type, out object value)
        {
            GetCalls++;
            if (Throw != null) throw Throw;
            value = null;
            string p = K(hive, sub);
            if (blocked.Contains(p)) return 5;
            Dictionary<string, Val> v;
            Val x;
            if (!keys.TryGetValue(p, out v) || !v.TryGetValue(name, out x)) return 2;
            value = x.Data;
            return 0;
        }

        public void GetValues(uint hive, string sub, string[] names, int[] types, uint[] codes, object[] values)
        {
            BatchCalls++;
            BatchItems += names.Length;
            int keep = GetCalls;
            for (int i = 0; i < names.Length; i++) codes[i] = GetValue(hive, sub, names[i], types[i], out values[i]);
            GetCalls = keep;
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    sealed class FakeService : IServiceControl
    {
        public RemoteServiceState State = new RemoteServiceState { Exists = true, State = "Stopped", StartMode = "Disabled" };
        public List<string> Log = new List<string>();
        public uint StartResult;
        public uint ModeResult;

        public RemoteServiceState Get(string name)
        {
            RemoteServiceState s = new RemoteServiceState();
            s.Exists = State.Exists;
            s.State = State.State;
            s.StartMode = State.StartMode;
            return s;
        }

        public uint ChangeStartMode(string name, string mode)
        {
            Log.Add("mode " + mode);
            if (ModeResult != 0) return ModeResult;
            State.StartMode = mode == "Automatic" ? "Auto" : mode;
            return 0;
        }

        public uint Start(string name)
        {
            Log.Add("start");
            if (StartResult != 0) return StartResult;
            if (State.Running) return 10;
            State.State = "Running";
            return 0;
        }

        public uint Stop(string name)
        {
            Log.Add("stop");
            State.State = "Stopped";
            return 0;
        }

        public void Dispose() { }
    }

    // A registry that reads HKCU as HKU of the signed-in user, the way the real remote sources do.
    sealed class HkcuMapped : IRegSource, IHasJoinSource
    {
        readonly IRegSource inner;
        public string Sid;

        public HkcuMapped(IRegSource inner)
        {
            this.inner = inner;
        }

        public List<string> Denied { get { return inner.Denied; } }
        public IJoinSource JoinSource { get { return null; } }

        string Map(string path)
        {
            if (path == "HKCU" || path.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase))
                return Sid == null ? "HKU\\none" : "HKU\\" + Sid + path.Substring(4);
            return path;
        }

        public string[] SubKeys(string path) { return inner.SubKeys(Map(path)); }
        public string[] ValueNames(string path) { return inner.ValueNames(Map(path)); }
        public RegValue Get(string path, string name) { return inner.Get(Map(path), name); }
    }

    sealed class FakeHost : IRemoteHost
    {
        public HkcuMapped Reg;
        public IRsopSource RsopSource;
        public IEventSource EventSource;
        public RemoteHostFacts Facts = new RemoteHostFacts();
        public string SetSid;
        public RemoteIssue Issue;
        public bool Disposed;
        public List<string> HostNotes = new List<string>();
        public RemoteServiceState RrState;

        public string Name { get { return "contoso-pc042.contoso.com"; } }
        public string RegistryVia { get { return "WMI"; } }
        public IRegSource Registry { get { return Reg; } }
        public IRsopSource Rsop { get { return RsopSource; } }
        public IEventSource Events { get { return EventSource; } }
        public RemoteHostFacts ReadFacts() { return Facts; }
        public void SetUserSid(string sid) { SetSid = sid; Reg.Sid = sid; }
        public RemoteIssue RegistryIssue { get { return Issue; } }
        public RemoteServiceState RemoteRegistryState { get { return RrState; } }
        public List<string> Notes { get { return HostNotes; } }
        public void Dispose() { Disposed = true; }
    }

    sealed class FakeConnector : IRemoteConnector
    {
        public FakeHost Host;
        public RemoteException Fail;
        public int Calls;
        public PreflightResult SeenPre;

        public IRemoteHost Connect(RemoteTarget target, PreflightResult pre, RemoteOptions options, ProgressReporter progress, CancellationToken cancel)
        {
            Calls++;
            SeenPre = pre;
            if (Fail != null) throw Fail;
            return Host;
        }
    }

    public static class RemoteTests
    {
        const string Sid1 = "S-1-5-21-111-222-333-1104";
        const string Sid2 = "S-1-12-1-1111-2222-3333-4444";

        static void Check(bool ok, string what)
        {
            T.Check(ok, "remote: " + what);
        }

        public static void Run()
        {
            Names();
            Preflight();
            Errors();
            Adapter();
            Users();
            Progress();
            Paths();
            Starter();
            Credentials();
            JoinFromSource();
            WholeRead();
        }

        // ---- names ----

        static void Names()
        {
            RemoteTarget t;
            RemoteIssue e;
            Check(RemoteTarget.TryParse("CONTOSO-PC042", "ADMIN-PC", out t, out e) && t.Host == "CONTOSO-PC042" && t.ShortName == "CONTOSO-PC042" && !t.IsAddress, "plain name");
            Check(RemoteTarget.TryParse("  \\\\contoso-pc042.contoso.com.  ", "ADMIN-PC", out t, out e) && t.Host == "contoso-pc042.contoso.com" && t.ShortName == "CONTOSO-PC042", "UNC form, spaces and trailing dot go; short name in capitals");
            Check(RemoteTarget.TryParse("\"CONTOSO-PC042\"", "ADMIN-PC", out t, out e) && t.Host == "CONTOSO-PC042", "quotes go");
            Check(RemoteTarget.TryParse("CONTOSO-PC042$", "ADMIN-PC", out t, out e) && t.Host == "CONTOSO-PC042", "account name with $");
            Check(RemoteTarget.TryParse("10.20.30.40", "ADMIN-PC", out t, out e) && t.IsAddress && t.Candidates("contoso.com").Count == 1, "IPv4 address, no suffix added");

            Check(!RemoteTarget.TryParse("", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName, "empty");
            Check(!RemoteTarget.TryParse(null, "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName, "null");
            Check(!RemoteTarget.TryParse("PC 042", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName && e.Sentence.Contains("space"), "space in the name");
            Check(!RemoteTarget.TryParse("pc/042", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName, "slash");
            Check(!RemoteTarget.TryParse("pc..042", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName, "double dot");
            Check(!RemoteTarget.TryParse("-pc", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName, "leading hyphen");
            Check(!RemoteTarget.TryParse(new string('a', 64), "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.BadName, "label over 63");
            Check(!RemoteTarget.TryParse("localhost", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.IsThisPc, "localhost is this PC");
            Check(!RemoteTarget.TryParse("127.0.0.1", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.IsThisPc, "loopback is this PC");
            Check(!RemoteTarget.TryParse("admin-pc", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.IsThisPc, "own name, any case");
            Check(!RemoteTarget.TryParse("Admin-PC.contoso.com", "ADMIN-PC", out t, out e) && e.Problem == RemoteProblem.IsThisPc, "own FQDN");
            Check(RemoteTarget.TryParse("æøå-pc", "ADMIN-PC", out t, out e), "letters outside ASCII are allowed");

            RemoteTarget c;
            RemoteTarget.TryParse("CONTOSO-PC042", "ADMIN-PC", out c, out e);
            List<string> l = c.Candidates("contoso.com");
            Check(l.Count == 2 && l[0] == "CONTOSO-PC042" && l[1] == "CONTOSO-PC042.contoso.com", "tried as given, then with the suffix");
            Check(c.Candidates("").Count == 1 && c.Candidates(null).Count == 1, "no suffix, one name");
            Check(c.Candidates(".contoso.com.")[1] == "CONTOSO-PC042.contoso.com", "suffix with dots is cleaned");
            RemoteTarget.TryParse("pc.contoso.com", "ADMIN-PC", out c, out e);
            Check(c.Candidates("other.com").Count == 1, "a name with a dot is not extended");
        }

        // ---- network checks ----

        static void Preflight()
        {
            RemoteTarget t;
            RemoteIssue e;
            RemoteTarget.TryParse("CONTOSO-PC042", "ADMIN-PC", out t, out e);
            FakeNet net = new FakeNet();
            PreflightResult r = RemotePreflight.Run(t, "contoso.com", net, CancellationToken.None);
            Check(!r.Ok && !r.Resolved && r.Issue.Problem == RemoteProblem.NameNotFound && r.Issue.Sentence.Contains("CONTOSO-PC042.contoso.com") && r.Tried.Count == 2, "name not found names both tries");
            Check(r.Issue.Todo.Contains("full name"), "name not found says what to do");

            net.Dns["CONTOSO-PC042.contoso.com"] = "10.0.0.7";
            r = RemotePreflight.Run(t, "contoso.com", net, CancellationToken.None);
            Check(r.Ok && r.Host == "CONTOSO-PC042.contoso.com" && r.Address == "10.0.0.7" && r.Rpc && r.Smb, "the suffix name that DNS knows is used to connect");
            net.Dns["CONTOSO-PC042"] = "10.0.0.8";
            r = RemotePreflight.Run(t, "contoso.com", net, CancellationToken.None);
            Check(r.Host == "CONTOSO-PC042" && r.Address == "10.0.0.8", "as given comes first");

            net.P135 = false;
            r = RemotePreflight.Run(t, "contoso.com", net, CancellationToken.None);
            Check(!r.Ok && r.Issue.Problem == RemoteProblem.RpcBlocked && r.CanTryRemoteRegistry && r.Issue.Sentence.Contains("445") && r.Issue.Todo.Contains("WMI-In") && r.Issue.Todo.Contains("Remote Event Log Management"), "file sharing answers, RPC does not");
            net.P445 = false;
            r = RemotePreflight.Run(t, "contoso.com", net, CancellationToken.None);
            Check(!r.Ok && r.Issue.Problem == RemoteProblem.RpcBlocked && !r.CanTryRemoteRegistry && r.Issue.Sentence.Contains("ping"), "ping answers, ports do not: firewall");
            net.Pings = false;
            r = RemotePreflight.Run(t, "contoso.com", net, CancellationToken.None);
            Check(!r.Ok && r.Issue.Problem == RemoteProblem.NoAnswer && r.Issue.Todo.Contains("VPN"), "nothing answers: off or off the VPN");

            CancellationTokenSource cts = new CancellationTokenSource();
            cts.Cancel();
            bool cancelled = false;
            try { RemotePreflight.Run(t, "contoso.com", net, cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancel stops the network checks");

            RemoteTarget ip;
            RemoteTarget.TryParse("10.1.2.3", "ADMIN-PC", out ip, out e);
            FakeNet n2 = new FakeNet();
            r = RemotePreflight.Run(ip, "contoso.com", n2, CancellationToken.None);
            Check(r.Ok && r.Address == "10.1.2.3" && n2.Resolved.Count == 0, "an address is not looked up");
        }

        // ---- error sentences ----

        static void Errors()
        {
            RemoteIssue i = RemoteErrors.Explain(new COMException("The RPC server is unavailable.", unchecked((int)0x800706BA)), "Registry", "CONTOSO-PC042");
            Check(i.Problem == RemoteProblem.RpcBlocked && i.Fatal && i.Sentence.Contains("CONTOSO-PC042") && i.Sentence.Contains("0x800706BA") && i.Todo.Contains("Windows Management Instrumentation (WMI-In)"), "RPC unavailable for WMI names the WMI rule");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x800706BA)), "Events", "CONTOSO-PC042");
            Check(i.Todo.Contains("Remote Event Log Management"), "RPC unavailable for events names the event log rule");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x800706BA)), "Registry (Remote Registry)", "CONTOSO-PC042");
            Check(i.Todo.Contains("File and Printer Sharing"), "Remote Registry names file sharing");
            i = RemoteErrors.Explain(new UnauthorizedAccessException("Access is denied."), "Registry", "CONTOSO-PC042");
            Check(i.Problem == RemoteProblem.AccessDenied && i.Fatal && i.Todo.Contains("Administrators"), "access denied says which group");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x80070005)), "Group Policy", "PC");
            Check(i.Problem == RemoteProblem.AccessDenied, "E_ACCESSDENIED from COM");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x80041003)), "Group Policy", "PC");
            Check(i.Problem == RemoteProblem.AccessDenied, "WBEM access denied");
            i = RemoteErrors.Explain(new IOException("The network path was not found.", unchecked((int)0x80070035)), "Registry (Remote Registry)", "PC");
            Check(i.Problem == RemoteProblem.SmbBlocked && i.Todo.Contains("Remote Registry"), "network path not found from Remote Registry");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x8007052E)), "Registry", "PC");
            Check(i.Problem == RemoteProblem.LogonFailed && i.Todo.Contains("net use"), "logon failure");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x80090322)), "Registry", "PC");
            Check(i.Problem == RemoteProblem.LogonFailed && i.Todo.Contains("full computer name"), "Kerberos wrong principal says use the full name");
            i = RemoteErrors.Explain(new COMException("x", unchecked((int)0x8004100E)), "Group Policy", "PC");
            Check(i.Problem == RemoteProblem.ProviderMissing && !i.Fatal, "invalid namespace is not fatal");
            i = RemoteErrors.Explain(new InvalidOperationException("outer", new COMException("x", unchecked((int)0x800706BA))), "Registry", "PC");
            Check(i.Problem == RemoteProblem.RpcBlocked, "the Windows error is found inside a wrapper");
            i = RemoteErrors.Explain(new OperationCanceledException(), "Registry", "PC");
            Check(i.Problem == RemoteProblem.Cancelled && i.Fatal, "cancel");
            i = RemoteErrors.Explain(new TimeoutException("t"), "Registry", "PC");
            Check(i.Problem == RemoteProblem.Timeout, "timeout");
            i = RemoteErrors.Explain(new InvalidDataException("Odd"), "Events", "PC");
            Check(i.Problem == RemoteProblem.Other && !i.Fatal && i.Sentence.Contains("Odd") && i.Sentence.Contains("PC"), "unknown error keeps its text");
            i = RemoteErrors.Explain(new Exception("The RPC server is unavailable."), "Registry", "PC");
            Check(i.Problem == RemoteProblem.RpcBlocked, "English text is a last resort");
            Check(RemoteErrors.Explain(new RemoteException(new RemoteIssue(RemoteProblem.NoAnswer, "A", "B", true)), "x", "PC").Sentence == "A", "a RemoteException keeps its issue");
            Check(new RemoteIssue(RemoteProblem.Other, "A.", "B.", false).ToString() == "A. B.", "sentence and advice read as one text");

            Check(RemoteErrors.IsMissing(2) && RemoteErrors.IsMissing(3) && !RemoteErrors.IsMissing(5) && RemoteErrors.IsAccessDenied(5), "StdRegProv codes");
            Check(RemoteErrors.ServiceCode(2).Contains("Access") && RemoteErrors.ServiceCode(14).Contains("disabled") && RemoteErrors.ServiceCode(99).Contains("99"), "service codes in words");
        }

        // ---- registry adapter ----

        static FakeStd SampleStd()
        {
            FakeStd f = new FakeStd();
            f.Set(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", 1, "Windows 10 Enterprise");
            f.Set(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", 1, "26200");
            f.Set(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", 4, 7171u);
            f.Set(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", 1, "25H2");
            f.Set(@"HKLM\SOFTWARE\T", "Dword", 4, 4294967295u);
            f.Set(@"HKLM\SOFTWARE\T", "Qword", 11, 18446744073709551615ul);
            f.Set(@"HKLM\SOFTWARE\T", "Multi", 7, new string[] { "a", "b" });
            f.Set(@"HKLM\SOFTWARE\T", "Bin", 3, new byte[] { 1, 0xAB, 255 });
            f.Set(@"HKLM\SOFTWARE\T", "Exp", 2, @"%SystemRoot%\x");
            f.Set(@"HKLM\SOFTWARE\T", "Text", 1, "hello");
            f.Set(@"HKLM\SOFTWARE\T\Sub1", "x", 1, "1");
            f.Set(@"HKLM\SOFTWARE\T\sub2", "x", 1, "2");
            f.Set(@"HKU\" + Sid1 + @"\SOFTWARE\Policies\Microsoft\Office", "Bar", 1, "baz");
            return f;
        }

        static void SameAs(IRegSource a, IRegSource b, string path, string what)
        {
            string[] sa = a.SubKeys(path), sb = b.SubKeys(path);
            Check(string.Join("|", sa) == string.Join("|", sb), what + ": same subkeys of " + path);
            List<string> na = new List<string>(a.ValueNames(path)), nb = new List<string>(b.ValueNames(path));
            na.Sort(); nb.Sort();
            Check(string.Join("|", na.ToArray()) == string.Join("|", nb.ToArray()), what + ": same value names of " + path);
            foreach (string n in na)
            {
                RegValue x = a.Get(path, n), y = b.Get(path, n);
                Check(x != null && y != null && x.Kind == y.Kind && x.Data == y.Data, what + ": same value " + path + "\\" + n + " (" + (x == null ? "null" : x.Kind + "=" + x.Data) + " / " + (y == null ? "null" : y.Kind + "=" + y.Data) + ")");
            }
        }

        static void Adapter()
        {
            FakeStd std = SampleStd();
            StdRegSource src = new StdRegSource(std, "CONTOSO-PC042", Sid1);

            // The same view as the local source (LiveRegistry.Format): unsigned numbers, "; " between multi strings, hex for binary.
            FakeRegistry local = new FakeRegistry();
            local.Set(@"HKLM\SOFTWARE\T", "Dword", "REG_DWORD", LiveRegistry.Format(unchecked((int)4294967295u)));
            local.Set(@"HKLM\SOFTWARE\T", "Qword", "REG_QWORD", LiveRegistry.Format(unchecked((long)18446744073709551615ul)));
            local.Set(@"HKLM\SOFTWARE\T", "Multi", "REG_MULTI_SZ", LiveRegistry.Format(new string[] { "a", "b" }));
            local.Set(@"HKLM\SOFTWARE\T", "Bin", "REG_BINARY", LiveRegistry.Format(new byte[] { 1, 0xAB, 255 }));
            local.Set(@"HKLM\SOFTWARE\T", "Exp", "REG_EXPAND_SZ", @"%SystemRoot%\x");
            local.Set(@"HKLM\SOFTWARE\T", "Text", "REG_SZ", "hello");
            local.Set(@"HKLM\SOFTWARE\T\Sub1", "x", "REG_SZ", "1");
            local.Set(@"HKLM\SOFTWARE\T\sub2", "x", "REG_SZ", "2");
            SameAs(src, local, @"HKLM\SOFTWARE\T", "values and kinds");
            Check(src.Get(@"HKLM\SOFTWARE\T", "Dword").Data == "4294967295" && src.Get(@"HKLM\SOFTWARE\T", "Qword").Data == "18446744073709551615", "numbers are unsigned");
            Check(src.Get(@"HKLM\SOFTWARE\T", "Bin").Data == "01 AB FF" && src.Get(@"HKLM\SOFTWARE\T", "Multi").Data == "a; b", "binary as hex, multi string joined");
            Check(src.Get(@"HKLM\SOFTWARE\T", "TEXT").Data == "hello", "value names ignore case");
            Check(string.Join("|", src.SubKeys(@"HKLM\SOFTWARE\T")) == "Sub1|sub2" && src.SubKeys(@"hklm\software\t").Length == 2, "sub keys, any case");

            Check(src.SubKeys(@"HKLM\SOFTWARE\Nope").Length == 0 && src.ValueNames(@"HKLM\SOFTWARE\Nope").Length == 0 && src.Get(@"HKLM\SOFTWARE\Nope", "x") == null, "a missing key is empty, not an error");
            Check(src.Get(@"HKLM\SOFTWARE\T", "Nope") == null, "a missing value is null");
            Check(src.Denied.Count == 0 && src.Unexpected == 0 && src.Fatal == null, "missing is not denied or odd");
            Check(src.SubKeys("HKCR\\x").Length == 0 && src.Get("HKCC\\x", "y") == null && src.SubKeys("").Length == 0, "other hives are empty");

            // HKCU is the signed-in user's HKU.
            Check(src.Get(@"HKCU\SOFTWARE\Policies\Microsoft\Office", "Bar").Data == "baz", "HKCU is read from HKU of the signed-in user");
            Check(string.Join("|", src.SubKeys(@"HKU\" + Sid1 + @"\SOFTWARE\Policies")) == "Microsoft", "HKU reads work");
            src.UserSid = null;
            Check(src.Get(@"HKCU\SOFTWARE\Policies\Microsoft\Office", "Bar") == null && src.SubKeys("HKCU").Length == 0, "nobody signed in: HKCU is empty");
            Check(src.Denied.Count == 0, "that is not a denied key");

            // Access denied is noted, like the local source.
            FakeStd d = SampleStd();
            d.Block(@"HKLM\SOFTWARE\Secret");
            d.Set(@"HKLM\SOFTWARE\Secret", "x", 1, "y");
            StdRegSource ds = new StdRegSource(d, "PC", null);
            Check(ds.SubKeys(@"HKLM\SOFTWARE\Secret").Length == 0 && ds.ValueNames(@"HKLM\SOFTWARE\Secret").Length == 0 && ds.Get(@"HKLM\SOFTWARE\Secret", "x") == null, "a denied key reads as empty");
            Check(ds.Denied.Count == 1 && ds.Denied[0] == @"HKLM\SOFTWARE\Secret", "and is listed once as denied");

            // Few calls: each key is listed once.
            FakeStd c = SampleStd();
            StdRegSource cs = new StdRegSource(c, "PC", null);
            cs.SubKeys(@"HKLM\SOFTWARE\T");
            cs.SubKeys(@"HKLM\SOFTWARE\T");
            cs.ValueNames(@"HKLM\SOFTWARE\T");
            cs.ValueNames(@"HKLM\SOFTWARE\T");
            Check(c.EnumKeyCalls == 1 && c.EnumValuesCalls == 1, "a key is listed once, however often it is asked");
            foreach (string n in cs.ValueNames(@"HKLM\SOFTWARE\T")) { cs.Get(@"HKLM\SOFTWARE\T", n); cs.Get(@"HKLM\SOFTWARE\T", n); }
            Check(c.BatchCalls == 1 && c.BatchItems == 6 && c.GetCalls == 0, "after ValueNames all values are read in one go (" + c.BatchCalls + " batch, " + c.GetCalls + " single)");

            FakeStd c2 = SampleStd();
            StdRegSource cs2 = new StdRegSource(c2, "PC", null);
            cs2.Get(@"HKLM\SOFTWARE\T", "Text");
            cs2.Get(@"HKLM\SOFTWARE\T", "Dword");
            Check(c2.BatchCalls == 0 && c2.GetCalls == 2 && c2.EnumValuesCalls == 1, "one or two reads of a key stay single reads");
            cs2.Get(@"HKLM\SOFTWARE\T", "Qword");
            Check(c2.BatchCalls == 1 && c2.BatchItems == 4, "the third read fetches the rest in one go");
            cs2.Get(@"HKLM\SOFTWARE\T", "Bin");
            cs2.Get(@"HKLM\SOFTWARE\T", "Multi");
            Check(c2.BatchCalls == 1 && c2.GetCalls == 2, "and nothing is read twice");

            // An error code that is neither missing nor denied is counted, not hidden.
            FakeStd o = SampleStd();
            o.OddCode = 87;
            StdRegSource os = new StdRegSource(o, "PC", null);
            Check(os.SubKeys(@"HKLM\SOFTWARE\T").Length == 0 && os.Unexpected == 1 && os.FirstUnexpected.Contains("87") && os.Fatal == null, "an odd code is counted with its number");
            for (int i = 0; i < 60; i++) os.SubKeys(@"HKLM\SOFTWARE\K" + i);
            Check(os.Fatal != null, "many odd codes and not one success stop the read");

            // A broken connection stops everything quickly.
            FakeStd b = SampleStd();
            b.Throw = new COMException("The RPC server is unavailable.", unchecked((int)0x800706BA));
            StdRegSource bs = new StdRegSource(b, "CONTOSO-PC042", null);
            Check(bs.SubKeys(@"HKLM\SOFTWARE\T").Length == 0 && bs.Fatal != null && bs.Fatal.Problem == RemoteProblem.RpcBlocked, "RPC unavailable becomes the fatal issue");
            int before = b.EnumKeyCalls + b.EnumValuesCalls + b.GetCalls;
            bs.SubKeys(@"HKLM\SOFTWARE\U");
            bs.ValueNames(@"HKLM\SOFTWARE\U");
            bs.Get(@"HKLM\SOFTWARE\U", "x");
            Check(b.EnumKeyCalls + b.EnumValuesCalls + b.GetCalls == before, "after that no more calls are made");

            // Not fatal: one strange error on one call.
            FakeStd nf = SampleStd();
            nf.Throw = new InvalidDataException("odd");
            StdRegSource ns = new StdRegSource(nf, "PC", null);
            ns.SubKeys(@"HKLM\SOFTWARE\T");
            Check(ns.Fatal == null && ns.Unexpected == 1, "an unknown exception is counted but does not stop the read");

            CancellationTokenSource cts = new CancellationTokenSource();
            FakeStd cf = SampleStd();
            StdRegSource cancelSrc = new StdRegSource(cf, "PC", null, cts.Token);
            Check(cancelSrc.SubKeys(@"HKLM\SOFTWARE\T").Length == 2, "reads before the cancel work");
            cts.Cancel();
            int calls = cf.EnumKeyCalls + cf.EnumValuesCalls;
            Check(cancelSrc.SubKeys(@"HKLM\SOFTWARE").Length == 0 && cancelSrc.Get(@"HKLM\SOFTWARE\T", "Text") == null && cancelSrc.Fatal != null && cancelSrc.Fatal.Problem == RemoteProblem.Cancelled && cf.EnumKeyCalls + cf.EnumValuesCalls == calls, "after a cancel nothing more is asked");

            src.Dispose();
            Check(std.Disposed, "disposing the adapter closes the provider");

            // The Collector reads a whole device through it (the same data as the local test), with the same result.
            FakeRegistry fakeLocal = CoreTests.SampleRegistry();
            Snapshot a = Collector.Collect(fakeLocal, CoreTests.SampleRsop(), CoreTests.SampleEvents(), CoreTests.SampleCatalog(), new CollectOptions());
            FakeStd same = ToStd(fakeLocal);
            Snapshot bsnap = Collector.Collect(new StdRegSource(same, "PC", Sid1), CoreTests.SampleRsop(), CoreTests.SampleEvents(), CoreTests.SampleCatalog(), new CollectOptions());
            Check(a.Settings.Count > 10 && a.Settings.Count == bsnap.Settings.Count && a.Enrollments.Count == bsnap.Enrollments.Count && a.PolicyRegistry.Count == bsnap.PolicyRegistry.Count, "a snapshot over the adapter has the same settings as over the local source (" + a.Settings.Count + " / " + bsnap.Settings.Count + ")");
            bool sameSrc = true;
            for (int i = 0; i < a.Settings.Count && i < bsnap.Settings.Count; i++)
                if (a.Settings[i].Key != bsnap.Settings[i].Key || a.Settings[i].Value != bsnap.Settings[i].Value || a.Settings[i].Source != bsnap.Settings[i].Source) sameSrc = false;
            Check(sameSrc, "same keys, values and owners");
            Check(same.GetCalls <= a.Settings.Count + 10, "single reads stay few: " + same.GetCalls);

            // A realistic size: many areas with many values each. Every key is listed once, every value read once.
            FakeStd big = new FakeStd();
            int values = 0;
            for (int area = 0; area < 60; area++)
                for (int v = 0; v < 40; v++)
                {
                    big.Set(@"HKLM\SOFTWARE\Microsoft\PolicyManager\current\device\Area" + area, "Setting" + v, 4, 1u);
                    big.Set(@"HKLM\SOFTWARE\Microsoft\PolicyManager\current\device\Area" + area, "Setting" + v + "_WinningProvider", 1, "{X}");
                    values += 2;
                }
            Snapshot bigSnap = Collector.Collect(new StdRegSource(big, "PC", null), null, null, new AdmxCatalog(), new CollectOptions());
            Check(bigSnap.Settings.Count == 60 * 40, "big device: all settings read (" + bigSnap.Settings.Count + ")");
            Check(big.GetCalls == 0 && big.BatchItems == values && big.EnumValuesCalls < 60 * 2 + 50, "big device: " + big.EnumKeyCalls + " key lists, " + big.EnumValuesCalls + " value lists, " + big.BatchCalls + " batches for " + big.BatchItems + " values, " + big.GetCalls + " single reads");
        }

        // Turns a FakeRegistry into a FakeStd with the same keys, by walking it.
        static FakeStd ToStd(FakeRegistry r)
        {
            FakeStd f = new FakeStd();
            foreach (string hive in new string[] { "HKLM", "HKU" }) Copy(r, f, hive);
            // HKCU of the local fake is the HKU of Sid1 on the "other PC".
            CopyTo(r, f, "HKCU", "HKU\\" + Sid1);
            return f;
        }

        static void Copy(FakeRegistry r, FakeStd f, string path)
        {
            CopyTo(r, f, path, path);
        }

        static void CopyTo(FakeRegistry r, FakeStd f, string path, string target)
        {
            foreach (string n in r.ValueNames(path))
            {
                RegValue v = r.Get(path, n);
                int type = v.Kind == "REG_DWORD" ? 4 : v.Kind == "REG_QWORD" ? 11 : v.Kind == "REG_MULTI_SZ" ? 7 : v.Kind == "REG_EXPAND_SZ" ? 2 : v.Kind == "REG_BINARY" ? 3 : 1;
                object data = v.Data;
                uint u;
                ulong ul;
                if (type == 4 && uint.TryParse(v.Data, out u)) data = u;
                else if (type == 11 && ulong.TryParse(v.Data, out ul)) data = ul;
                else if (type == 7) data = v.Data.Split(new string[] { "; " }, StringSplitOptions.None);
                else if (type == 3 || type == 4 || type == 11) type = 1;
                f.Set(target, n, type, data);
            }
            foreach (string s in r.SubKeys(path)) CopyTo(r, f, path + "\\" + s, target + "\\" + s);
        }

        // ---- users ----

        static void Users()
        {
            FakeRegistry r = new FakeRegistry();
            r.Set(@"HKU\.DEFAULT\Environment", "x", "REG_SZ", "y");
            r.Set(@"HKU\S-1-5-18\Environment", "x", "REG_SZ", "y");
            r.Set(@"HKU\" + Sid1 + @"\Volatile Environment", "USERNAME", "REG_SZ", "anna");
            r.Set(@"HKU\" + Sid1 + @"\Volatile Environment", "USERDOMAIN", "REG_SZ", "CONTOSO");
            r.Set(@"HKU\" + Sid1 + @"_Classes\x", "y", "REG_SZ", "z");
            r.Set(@"HKU\" + Sid2 + @"\Volatile Environment", "USERNAME", "REG_SZ", "BenJensen");
            r.Set(@"HKU\" + Sid2 + @"\Volatile Environment", "USERDOMAIN", "REG_SZ", "AzureAD");

            List<RemoteUser> l = RemoteUsers.Find(r, "AzureAD\\BenJensen", null);
            Check(l.Count == 2 && l[0].Sid == Sid2 && l[0].IsConsole && l[0].Account == "AzureAD\\BenJensen" && l[1].Sid == Sid1 && !l[1].IsConsole, "the console user is found by name and comes first; service and _Classes keys are not users");
            Check(RemoteUsers.CurrentSid(l) == Sid2, "its SID is the HKCU SID");
            l = RemoteUsers.Find(r, "contoso\\ANNA", null);
            Check(l[0].Sid == Sid1 && l[0].IsConsole, "name match ignores case");
            l = RemoteUsers.Find(r, "CONTOSO\\someone-else", Sid2);
            Check(l[0].Sid == Sid2 && l[0].IsConsole, "the SID of explorer.exe is the second way");
            l = RemoteUsers.Find(r, null, null);
            Check(RemoteUsers.CurrentSid(l) == null && l.Count == 2, "two users and no console user: none is chosen");
            l = RemoteUsers.Find(r, "CONTOSO\\nobody", null);
            Check(RemoteUsers.CurrentSid(l) == null, "a console user that is not loaded is not guessed");

            FakeRegistry one = new FakeRegistry();
            one.Set(@"HKU\" + Sid1 + @"\Volatile Environment", "USERNAME", "REG_SZ", "anna");
            one.Set(@"HKU\" + Sid1 + @"\Volatile Environment", "USERDOMAIN", "REG_SZ", "CONTOSO");
            Check(RemoteUsers.CurrentSid(RemoteUsers.Find(one, null, null)) == Sid1, "one interactive user and no other hint: that user");
            FakeRegistry none = new FakeRegistry();
            Check(RemoteUsers.Find(none, "CONTOSO\\anna", null).Count == 0 && RemoteUsers.CurrentSid(RemoteUsers.Find(none, "CONTOSO\\anna", null)) == null, "no loaded profile, no user");
            FakeRegistry noEnv = new FakeRegistry();
            noEnv.Set(@"HKU\" + Sid1 + @"\SOFTWARE\x", "y", "REG_SZ", "z");
            List<RemoteUser> ne = RemoteUsers.Find(noEnv, "CONTOSO\\anna", Sid1);
            Check(ne.Count == 1 && ne[0].IsConsole && ne[0].Account == "CONTOSO\\anna", "a loaded profile without Volatile Environment takes the console name");
            Check(RemoteUsers.IsUserSid(Sid1) && RemoteUsers.IsUserSid(Sid2) && !RemoteUsers.IsUserSid("S-1-5-18") && !RemoteUsers.IsUserSid(Sid1 + "_Classes") && !RemoteUsers.IsUserSid(null), "which SIDs are users");
        }

        // ---- progress ----

        static void Progress()
        {
            Check(RemoteSteps.RegistryPercent(0, 4000) == 0 && RemoteSteps.RegistryPercent(4000, 4000) == 50 && RemoteSteps.RegistryPercent(1000000, 4000) <= 99, "registry percent: 0, half at the expected size, never 100");
            int last = -1;
            bool up = true;
            for (int n = 0; n < 20000; n += 100)
            {
                int p = RemoteSteps.RegistryPercent(n, 4000);
                if (p < last) up = false;
                last = p;
            }
            Check(up, "registry percent only goes up");

            List<RemoteProgress> got = new List<RemoteProgress>();
            ProgressReporter pr = new ProgressReporter(delegate (RemoteProgress p) { got.Add(p); });
            pr.MinIntervalMs = 0;
            pr.Report(RemoteSteps.Network, 0, "pc");
            pr.Report(RemoteSteps.Network, 100, "pc");
            pr.Report(RemoteSteps.Connecting, 100, null);
            pr.Report(RemoteSteps.Registry, 50, null);
            pr.Report(RemoteSteps.GroupPolicy, 0, null);
            pr.Report(RemoteSteps.Registry, 10, null);
            pr.Report(RemoteSteps.Events, 100, null);
            pr.Report(RemoteSteps.IntuneLogs, 100, null);
            pr.Done();
            bool mono = true;
            for (int i = 1; i < got.Count; i++) if (got[i].Percent < got[i - 1].Percent) mono = false;
            Check(mono, "the overall percent never goes down, even when the step goes back");
            Check(got[got.Count - 1].Step == RemoteSteps.Done && got[got.Count - 1].Percent == 100, "the last report is Done, 100 %");
            Check(got[0].Step == RemoteSteps.Network && got[0].ToString() == "Network 0 %", "text is \"Step N %\"");
            bool hasGp = false, hasReg = false;
            foreach (RemoteProgress p in got) { if (p.Step == RemoteSteps.GroupPolicy) hasGp = true; if (p.Step == RemoteSteps.Registry) hasReg = true; }
            Check(hasGp && hasReg, "registry and group policy steps both show");
            Check(pr.Percent == 100, "percent property");

            // Throttled: a moving percent inside the interval is not reported again, a new step always is.
            List<RemoteProgress> few = new List<RemoteProgress>();
            ProgressReporter slow = new ProgressReporter(delegate (RemoteProgress p) { few.Add(p); });
            slow.MinIntervalMs = 60000;
            slow.Report(RemoteSteps.Registry, 10, null);
            for (int i = 11; i < 60; i++) slow.Report(RemoteSteps.Registry, i, null);
            slow.Report(RemoteSteps.Events, 0, null);
            Check(few.Count == 2 && few[1].Step == RemoteSteps.Events, "throttle: " + few.Count + " reports");

            // A handler that throws does not stop the read.
            ProgressReporter bad = new ProgressReporter(delegate (RemoteProgress p) { throw new InvalidOperationException("ui"); });
            bad.Report(RemoteSteps.Network, 5, null);
            Check(true, "a failing handler is ignored");

            // The wrappers count calls, forward the join source and stop on cancel.
            List<RemoteProgress> w = new List<RemoteProgress>();
            ProgressReporter wr = new ProgressReporter(delegate (RemoteProgress p) { w.Add(p); });
            wr.MinIntervalMs = 0;
            FakeRegistry fr = new FakeRegistry();
            fr.Set(@"HKLM\SOFTWARE\x", "a", "REG_SZ", "1");
            CancellationTokenSource cts = new CancellationTokenSource();
            ProgressRegSource pw = new ProgressRegSource(fr, wr, cts.Token, 100);
            pw.SubKeys(@"HKLM\SOFTWARE");
            pw.ValueNames(@"HKLM\SOFTWARE\x");
            Check(pw.Get(@"HKLM\SOFTWARE\x", "a").Data == "1" && pw.Calls == 3 && w.Count > 0 && w[w.Count - 1].Step == RemoteSteps.Registry, "registry wrapper counts and reports");
            cts.Cancel();
            Check(pw.Get(@"HKLM\SOFTWARE\x", "a") == null && pw.SubKeys(@"HKLM\SOFTWARE").Length == 0 && pw.Calls == 3, "registry wrapper stops after a cancel");

            string note;
            ProgressRsop prs = new ProgressRsop(CoreTests.SampleRsop(), wr, CancellationToken.None);
            Check(prs.ComputerValues(out note).Count == 3 && w[w.Count - 1].Step == RemoteSteps.GroupPolicy, "Group Policy step is reported");
            ProgressRsop none = new ProgressRsop(null, wr, CancellationToken.None);
            Check(none.ComputerValues(out note).Count == 0 && note != null && none.UserValues("S-1-5-21-1", out note).Count == 0, "no Group Policy source reads as empty with a note");

            FakeEvents ev = CoreTests.SampleEvents();
            ev.ReadNote = "inner note";
            GuardedEvents ge = new GuardedEvents(ev, wr, CancellationToken.None, TimeSpan.FromSeconds(5));
            Check(ge.Read("c", DateTime.UtcNow, true).Count == 2 && ge.Note == "inner note" && w[w.Count - 1].Step == RemoteSteps.Events, "events pass through with their note");
            FakeEvents boom = new FakeEvents();
            boom.Throw = true;
            GuardedEvents gb = new GuardedEvents(boom, wr, CancellationToken.None, TimeSpan.FromSeconds(5));
            Check(gb.Read("c", DateTime.UtcNow, true).Count == 0 && gb.Note != null && gb.Note.Contains("could not be read"), "an events error becomes a note");
        }

        // ---- paths ----

        static void Paths()
        {
            Check(RemotePaths.AdminShare("PC1", @"C:\ProgramData\x") == @"\\PC1\C$\ProgramData\x", "admin share path");
            Check(RemotePaths.AdminShare("PC1", @"d:\a") == @"\\PC1\D$\a", "drive letter in capitals");
            Check(RemotePaths.AdminShare("PC1", @"\\other\share") == null && RemotePaths.AdminShare("PC1", "C:") == null && RemotePaths.AdminShare(null, @"C:\a") == null, "not on a drive: no path");

            FakeRegistry r = new FakeRegistry();
            Check(RemotePaths.ImeLogFolder(r, "PC1") == @"\\PC1\C$\ProgramData\Microsoft\IntuneManagementExtension\Logs", "default log folder");
            r.Set(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "SystemRoot", "REG_SZ", @"D:\WINDOWS");
            r.Set(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList", "ProgramData", "REG_EXPAND_SZ", @"%SystemDrive%\ProgramData");
            Check(RemotePaths.ImeLogFolder(r, "PC1") == @"\\PC1\D$\ProgramData\Microsoft\IntuneManagementExtension\Logs", "ProgramData on another drive");

            FakeRegistry os = new FakeRegistry();
            string cv = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            os.Set(cv, "ProductName", "REG_SZ", "Windows 10 Enterprise");
            os.Set(cv, "DisplayVersion", "REG_SZ", "25H2");
            os.Set(cv, "CurrentBuild", "REG_SZ", "26200");
            os.Set(cv, "UBR", "REG_DWORD", "7171");
            Check(RemoteFacts.OsVersion(os) == "Windows 11 Enterprise 25H2 (26200.7171)", "OS version text is the local one: " + RemoteFacts.OsVersion(os));
            Check(RemoteFacts.OsVersion(new FakeRegistry()) == null, "no OS version in an empty registry");
        }

        // ---- start Remote Registry and put it back ----

        static void Starter()
        {
            FakeService s = new FakeService();
            RemoteRegistryStarter st = new RemoteRegistryStarter(s, "PC", null);
            Check(st.Start() == null && s.State.Running && s.State.StartMode == "Manual" && st.NeedsRestore, "disabled: set to Manual, then started");
            Check(string.Join(",", s.Log.ToArray()) == "mode Manual,start", "in that order");
            Check(st.Restore() == null && !s.State.Running && s.State.StartMode == "Disabled" && !st.NeedsRestore, "restore: stopped and Disabled again");
            Check(string.Join(",", s.Log.ToArray()) == "mode Manual,start,stop,mode Disabled", "stop first, then the start type");
            int n = s.Log.Count;
            st.Restore();
            Check(s.Log.Count == n, "restore twice does nothing the second time");

            FakeService m = new FakeService();
            m.State.StartMode = "Manual";
            RemoteRegistryStarter sm = new RemoteRegistryStarter(m, "PC", null);
            Check(sm.Start() == null && m.State.Running && string.Join(",", m.Log.ToArray()) == "start", "manual and stopped: only started");
            sm.Restore();
            Check(!m.State.Running && m.State.StartMode == "Manual" && string.Join(",", m.Log.ToArray()) == "start,stop", "and only stopped again");

            FakeService a = new FakeService();
            a.State.StartMode = "Auto";
            RemoteRegistryStarter sa = new RemoteRegistryStarter(a, "PC", null);
            sa.Start();
            sa.Restore();
            Check(a.State.StartMode == "Auto" && !a.State.Running, "automatic stays automatic");

            FakeService r = new FakeService();
            r.State.State = "Running";
            r.State.StartMode = "Auto";
            RemoteRegistryStarter sr = new RemoteRegistryStarter(r, "PC", null);
            Check(sr.Start() == null && r.Log.Count == 0 && !sr.NeedsRestore, "already running: nothing changed, nothing to restore");
            Check(sr.Restore() == null && r.Log.Count == 0 && r.State.Running, "and it stays running");

            FakeService f = new FakeService();
            f.StartResult = 2;
            RemoteRegistryStarter sf = new RemoteRegistryStarter(f, "PC", null);
            RemoteIssue fail = sf.Start();
            Check(fail != null && fail.Problem == RemoteProblem.AccessDenied && fail.Todo.Contains("administrator") && f.State.StartMode == "Disabled" && !sf.NeedsRestore, "start refused: the start type is put back at once");
            FakeService g = new FakeService();
            g.ModeResult = 2;
            RemoteRegistryStarter sg = new RemoteRegistryStarter(g, "PC", null);
            Check(sg.Start() != null && string.Join(",", g.Log.ToArray()) == "mode Manual" && !sg.NeedsRestore, "start type refused: nothing started");
            FakeService x = new FakeService();
            x.State.Exists = false;
            Check(new RemoteRegistryStarter(x, "PC", null).Start() != null, "service missing");

            Check(RemoteRegistryStarter.ModeFor("Auto") == "Automatic" && RemoteRegistryStarter.ModeFor("Disabled") == "Disabled" && RemoteRegistryStarter.ModeFor("Manual") == "Manual", "start type names");

            // Dispose puts it back.
            FakeService dsp = new FakeService();
            using (RemoteRegistryStarter sd = new RemoteRegistryStarter(dsp, "PC", null)) { sd.Start(); }
            Check(!dsp.State.Running && dsp.State.StartMode == "Disabled", "dispose restores");

            // After a crash, the next start of PolicyVice restores from the saved line.
            string file = Path.Combine(Path.GetTempPath(), "policyvice-rr-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                FakeService pf = new FakeService();
                RemoteRegistryStarter sp = new RemoteRegistryStarter(pf, "CONTOSO-PC042", file);
                sp.Start();
                string[] pending = RemoteRegistryStarter.ReadPending(file);
                Check(pending != null && pending[0] == "CONTOSO-PC042" && pending[1] == "Disabled" && pending[2] == "1" && pending[3] == "1", "the state is saved while it is changed");
                FakeService again = new FakeService();
                again.State.State = "Running";
                again.State.StartMode = "Manual";
                Check(RemoteRegistryStarter.RestorePending(file, again) == null && !again.State.Running && again.State.StartMode == "Disabled" && !File.Exists(file), "a later run restores it and deletes the file");
                Check(RemoteRegistryStarter.RestorePending(file, again) == null && RemoteRegistryStarter.ReadPending(file) == null, "nothing pending, nothing done");
                sp.Restore();
                Check(!File.Exists(file), "restore removes the file");
            }
            finally
            {
                try { if (File.Exists(file)) File.Delete(file); }
                catch (Exception) { }
            }
        }

        // ---- other account ----

        static void Credentials()
        {
            RemoteCredentials c = new RemoteCredentials("CONTOSO\\anna", RemoteCredentials.Secure("x"));
            Check(c.Domain == "CONTOSO" && c.UserName == "anna" && c.IsSet, "DOMAIN\\name");
            c = new RemoteCredentials("anna@contoso.com", null);
            Check(c.Domain == null && c.UserName == "anna@contoso.com", "a UPN has no domain part");
            c = new RemoteCredentials("  ", null);
            Check(!c.IsSet, "blank is not set");
            c = new RemoteCredentials("a", RemoteCredentials.Secure("pw"));
            Check(c.Password.Length == 2 && c.Password.IsReadOnly(), "the password is a read-only SecureString");
            c.Dispose();
            bool gone = false;
            try { Check(c.Password.Length == 0, "x"); }
            catch (ObjectDisposedException) { gone = true; }
            Check(gone, "dispose clears the password");
        }

        // ---- device join from the source ----

        sealed class JoinReg : IRegSource, IHasJoinSource
        {
            public FakeRegistry Inner = new FakeRegistry();
            public FakeJoin J = new FakeJoin();
            public List<string> Denied { get { return Inner.Denied; } }
            public IJoinSource JoinSource { get { return J; } }
            public string[] SubKeys(string p) { return Inner.SubKeys(p); }
            public string[] ValueNames(string p) { return Inner.ValueNames(p); }
            public RegValue Get(string p, string n) { return Inner.Get(p, n); }
        }

        static void JoinFromSource()
        {
            JoinReg r = new JoinReg();
            r.J.State.NetJoinStatus = 3;
            r.J.State.NetJoinName = "contoso.com";
            r.Inner.Set(@"HKLM\SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo\ABC", "TenantId", "REG_SZ", "8a1b3c2d-0000-4000-8000-00000000c0de");
            DeviceInfo d = DeviceCollector.Collect(r);
            Check(d.Get("Join type") == "Microsoft Entra hybrid joined" && d.Get("Domain") == "contoso.com", "a source can bring its own join state: " + d.Get("Join type"));
            JoinReg w = new JoinReg();
            w.J.State.NetJoinStatus = 2;
            w.J.State.NetJoinName = "WORKGROUP";
            Check(DeviceCollector.Collect(w).Get("Join type") == "Workgroup", "workgroup from the source");
            // Without a join source (a registry that has none), only the registry is used.
            FakeRegistry plain = new FakeRegistry();
            plain.Set(@"HKLM\SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo\ABC", "TenantId", "REG_SZ", "8a1b3c2d-0000-4000-8000-00000000c0de");
            Check(DeviceCollector.Collect(plain).Get("Join type") == "Microsoft Entra joined (domain join not read)", "no join source: registry only");

            // The local source is unchanged: it uses the Windows APIs, a source for another PC never does.
            LiveRegistry local = new LiveRegistry();
            Check(!local.IsRemote && local.JoinSource is LiveJoin, "local registry still uses the Windows join APIs");
            LiveRegistry remote = new LiveRegistry("CONTOSO-PC042", Sid1);
            Check(remote.IsRemote && remote.JoinSource == null && remote.UserSid == Sid1 && remote.Denied.Count == 0, "a remote registry has no local join state");
            local.Dispose();
            remote.Dispose();
        }

        // ---- a whole read with fakes ----

        static FakeNet GoodNet()
        {
            FakeNet n = new FakeNet();
            n.Dns["CONTOSO-PC042"] = "10.0.0.7";
            return n;
        }

        static FakeHost HostWithPolicy()
        {
            FakeRegistry r = CoreTests.SampleRegistry();
            // The signed-in user's HKCU lives in HKU\<SID> on the other PC.
            r.Set(@"HKU\" + Sid1 + @"\Volatile Environment", "USERNAME", "REG_SZ", "anna");
            r.Set(@"HKU\" + Sid1 + @"\Volatile Environment", "USERDOMAIN", "REG_SZ", "CONTOSO");
            r.Set(@"HKU\" + Sid1 + @"\SOFTWARE\Policies\Microsoft\Office\16.0\Common", "QMEnable", "REG_DWORD", "0");
            string cv = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            r.Set(cv, "ProductName", "REG_SZ", "Windows 10 Enterprise");
            r.Set(cv, "DisplayVersion", "REG_SZ", "25H2");
            r.Set(cv, "CurrentBuild", "REG_SZ", "26200");
            r.Set(cv, "UBR", "REG_DWORD", "7171");
            FakeHost h = new FakeHost();
            h.Reg = new HkcuMapped(r);
            h.RsopSource = CoreTests.SampleRsop();
            ((FakeRsop)h.RsopSource).AddUser(Sid1, @"Software\Policies\Microsoft\Office\16.0\Common", "QMEnable", "0", "User GPO", 1);
            h.EventSource = CoreTests.SampleEvents();
            h.Facts.Name = "CONTOSO-PC042";
            h.Facts.ConsoleUser = "CONTOSO\\anna";
            h.Facts.OsCaption = "Microsoft Windows 11 Enterprise 10.0.26200";
            h.Facts.Items.Add(new InfoItem("Device", "Manufacturer", "Contoso Devices"));
            return h;
        }

        static RemoteOptions Options(FakeConnector c, FakeNet net)
        {
            RemoteOptions o = new RemoteOptions();
            o.Computer = "CONTOSO-PC042";
            o.DnsSuffix = "contoso.com";
            o.Net = net;
            o.Connector = c;
            o.Catalog = CoreTests.SampleCatalog();
            o.ImeLogFolder = Path.Combine(Path.GetTempPath(), "policyvice-no-such-folder-" + Guid.NewGuid().ToString("N"));
            o.Version = "9.9.9";
            o.ReadBy = "CONTOSO\\admin";
            return o;
        }

        static void WholeRead()
        {
            FakeConnector c = new FakeConnector();
            c.Host = HostWithPolicy();
            RemoteOptions o = Options(c, GoodNet());
            List<RemoteProgress> steps = new List<RemoteProgress>();
            o.Progress = delegate (RemoteProgress p) { lock (steps) { steps.Add(p); } };
            Snapshot s = RemoteCollector.Collect(o, CancellationToken.None);

            Check(s.Computer == "CONTOSO-PC042" && s.UserName == "CONTOSO\\anna" && s.Elevated && s.ToolVersion == "9.9.9", "snapshot names the PC and its user");
            Check(s.OsVersion == "Windows 11 Enterprise 25H2 (26200.7171)", "OS version from its registry: " + s.OsVersion);
            Check(RemoteFacts.IsRemote(s) && RemoteFacts.HowRead(s).StartsWith("CONTOSO-PC042: registry through WMI"), "the snapshot says it was read over the network: " + RemoteFacts.HowRead(s));
            Check(s.Device.Get(RemoteCollector.LabelBy) == "CONTOSO\\admin" && s.Device.Get("Manufacturer") == "Contoso Devices", "who read, and the facts from WMI");
            Check(c.Host.SetSid == Sid1, "the signed-in user's SID is used for HKCU");
            Check(s.Enrollments.Count == 1 && s.Enrollments[0].IsIntune && s.CountLayer(Layers.Mdm) > 3, "MDM settings and enrollment are read");
            PolicySetting office = null;
            foreach (PolicySetting p in s.Settings) if (p.Layer == Layers.Registry && p.Name == "QMEnable") office = p;
            Check(office != null && office.Scope == "User" && office.UserSid == Sid1 && office.Source == Sources.GroupPolicy && office.SourceDetail == "User GPO", "user policy is read for the signed-in user, with user Group Policy");
            Check(s.RsopAvailable && s.CountSource(Sources.GroupPolicy) >= 3, "computer Group Policy is read");
            Check(s.Errors.Count == 2, "MDM events are read");
            Check(c.Host.Disposed, "the connection is closed");
            Check(steps.Count > 3 && steps[0].Step == RemoteSteps.Network && steps[steps.Count - 1].Step == RemoteSteps.Done && steps[steps.Count - 1].Percent == 100, "progress runs from Network to Done 100 %");
            bool mono = true;
            string order = "";
            for (int i = 1; i < steps.Count; i++)
            {
                if (steps[i].Percent < steps[i - 1].Percent) mono = false;
            }
            foreach (RemoteProgress p in steps) if (!order.Contains("|" + p.Step + "|")) order += "|" + p.Step + "|";
            Check(mono, "progress never goes down");
            Check(order.IndexOf("|Network|", StringComparison.Ordinal) < order.IndexOf("|Connecting|", StringComparison.Ordinal) && order.IndexOf("|Connecting|", StringComparison.Ordinal) < order.IndexOf("|Registry|", StringComparison.Ordinal) && order.Contains("|Group Policy|") && order.Contains("|Events|") && order.Contains("|Intune logs|") && order.Contains("|Device facts|"), "the steps: " + order);
            Check(s.Notes.Count == 0 || !s.Notes.Contains("Group Policy was not read, as chosen. Group Policy values show as Unknown."), "no 'not read' note when Group Policy was read");

            // The snapshot is a normal one: it saves and loads.
            using (MemoryStream ms = new MemoryStream())
            {
                s.Save(ms);
                ms.Position = 0;
                Snapshot back = Snapshot.Load(ms);
                Check(back.Computer == "CONTOSO-PC042" && RemoteFacts.IsRemote(back), "saved and loaded, it still says it came over the network");
            }

            // Group Policy and events off.
            FakeConnector c2 = new FakeConnector();
            c2.Host = HostWithPolicy();
            RemoteOptions o2 = Options(c2, GoodNet());
            o2.ReadGroupPolicy = false;
            o2.ReadEvents = false;
            Snapshot s2 = RemoteCollector.Collect(o2, CancellationToken.None);
            Check(!s2.RsopAvailable && s2.Errors.Count == 0 && s2.Notes.Contains("Group Policy was not read, as chosen. Group Policy values show as Unknown."), "Group Policy and events can be left out, with a note");

            // WMI down but registry readable: no Group Policy source.
            FakeConnector c3 = new FakeConnector();
            c3.Host = HostWithPolicy();
            c3.Host.RsopSource = null;
            c3.Host.HostNotes.Add("Group Policy was not read, because WMI did not answer on CONTOSO-PC042.");
            Snapshot s3 = RemoteCollector.Collect(Options(c3, GoodNet()), CancellationToken.None);
            Check(!s3.RsopAvailable && s3.Notes.Contains("Group Policy was not read, because WMI did not answer on CONTOSO-PC042.") && s3.Device.Get("Windows") != null && s3.Device.Get(RemoteCollector.LabelRead).Contains("Group Policy not read"), "no Group Policy source: noted, the rest is read");

            // Remote Registry service state is shown for the screen to offer a start.
            FakeConnector c4 = new FakeConnector();
            c4.Host = HostWithPolicy();
            c4.Host.RrState = new RemoteServiceState { Exists = true, State = "Stopped", StartMode = "Disabled" };
            Snapshot s4 = RemoteCollector.Collect(Options(c4, GoodNet()), CancellationToken.None);
            Check(s4.Device.Get(RemoteCollector.LabelRemoteRegistry) == "Stopped (Disabled)", "Remote Registry state is in the snapshot");

            // The advice about administrator rights is about the account, not about PolicyVice.
            FakeConnector c5 = new FakeConnector();
            c5.Host = HostWithPolicy();
            c5.Host.Reg.Denied.Add(@"HKLM\SOFTWARE\Microsoft\IntuneManagementExtension\Win32Apps");
            Snapshot s5 = RemoteCollector.Collect(Options(c5, GoodNet()), CancellationToken.None);
            bool advice = false, old = false;
            foreach (ImeItem i in s5.Intune)
            {
                if (i.Detail != null && i.Detail.Contains("Use an account that is an administrator on CONTOSO-PC042.")) advice = true;
                if (i.Detail != null && i.Detail.Contains("Run PolicyVice as administrator")) old = true;
            }
            Check(advice && !old, "'Run PolicyVice as administrator' becomes advice about the account");

            // Failures.
            FakeConnector f1 = new FakeConnector();
            f1.Host = HostWithPolicy();
            RemoteOptions bad = Options(f1, GoodNet());
            bad.Computer = "pc 1";
            Check(Throws(bad, RemoteProblem.BadName) && f1.Calls == 0, "a bad name stops before any connection");
            bad = Options(f1, new FakeNet());
            Check(Throws(bad, RemoteProblem.NameNotFound) && f1.Calls == 0, "a name DNS does not know stops before any connection");
            FakeNet noRpc = GoodNet();
            noRpc.P135 = false;
            noRpc.P445 = false;
            noRpc.Pings = false;
            Check(Throws(Options(f1, noRpc), RemoteProblem.NoAnswer) && f1.Calls == 0, "no answer stops before any connection");
            noRpc.P445 = true;
            Snapshot viaSmb = RemoteCollector.Collect(Options(f1, noRpc), CancellationToken.None);
            Check(f1.Calls == 1 && !f1.SeenPre.Rpc && f1.SeenPre.Smb && viaSmb.Computer == "CONTOSO-PC042", "port 445 only: the connector is still asked, for Remote Registry");
            f1.Calls = 0;
            RemoteOptions wmiOnly = Options(f1, noRpc);
            wmiOnly.Registry = RemoteRegistryMode.Wmi;
            Check(Throws(wmiOnly, RemoteProblem.RpcBlocked) && f1.Calls == 0, "WMI only and no RPC: stops with the firewall advice");
            FakeConnector denied = new FakeConnector();
            denied.Fail = new RemoteException(new RemoteIssue(RemoteProblem.AccessDenied, "Access was denied on CONTOSO-PC042.", "Use an admin account.", true));
            Check(Throws(Options(denied, GoodNet()), RemoteProblem.AccessDenied), "a refused connection reaches the caller with its sentence");
            FakeConnector broke = new FakeConnector();
            broke.Host = HostWithPolicy();
            broke.Host.Issue = new RemoteIssue(RemoteProblem.RpcBlocked, "CONTOSO-PC042 stopped answering.", "Try again.", true);
            Check(Throws(Options(broke, GoodNet()), RemoteProblem.RpcBlocked) && broke.Host.Disposed, "a PC that stops answering gives an error, not a half snapshot, and the connection is closed");
            FakeConnector empty = new FakeConnector();
            empty.Host = new FakeHost();
            empty.Host.Reg = new HkcuMapped(new FakeRegistry());
            Check(Throws(Options(empty, GoodNet()), RemoteProblem.AccessDenied), "an empty registry means no rights: access denied sentence");

            // Cancel.
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.Cancel();
            bool cancelled = false;
            try { RemoteCollector.Collect(Options(new FakeConnector { Host = HostWithPolicy() }, GoodNet()), cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancel before the start");

            CancellationTokenSource mid = new CancellationTokenSource();
            FakeConnector cm = new FakeConnector();
            cm.Host = HostWithPolicy();
            RemoteOptions om = Options(cm, GoodNet());
            om.Progress = delegate (RemoteProgress p) { if (p.Step == RemoteSteps.Registry) mid.Cancel(); };
            cancelled = false;
            try { RemoteCollector.Collect(om, mid.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancel in the middle of the registry");

            // Time limit.
            FakeConnector slow = new FakeConnector();
            slow.Host = HostWithPolicy();
            RemoteOptions os = Options(slow, GoodNet());
            os.TotalTimeout = TimeSpan.FromMilliseconds(1);
            os.Connector = new SleepConnector();
            Check(Throws(os, RemoteProblem.Timeout), "a read that takes too long is stopped with a sentence");
        }

        sealed class SleepConnector : IRemoteConnector
        {
            public IRemoteHost Connect(RemoteTarget target, PreflightResult pre, RemoteOptions options, ProgressReporter progress, CancellationToken cancel)
            {
                cancel.WaitHandle.WaitOne(2000);
                throw new OperationCanceledException();
            }
        }

        static bool Throws(RemoteOptions o, RemoteProblem expected)
        {
            try
            {
                RemoteCollector.Collect(o, CancellationToken.None);
                return false;
            }
            catch (RemoteException ex)
            {
                if (ex.Issue.Problem != expected)
                {
                    Console.WriteLine("  got " + ex.Issue.Problem + ": " + ex.Message);
                    return false;
                }
                return !string.IsNullOrEmpty(ex.Message);
            }
        }
    }
}
