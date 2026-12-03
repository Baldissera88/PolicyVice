namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Management;
    using System.Runtime.InteropServices;
    using System.Security;
    using System.Threading;

    // The Windows calls behind "Connect over the network". Needs a real PC to run: the tests only cover the parts around it.

    // WMI connection settings for one PC: the current Windows user, or another account. Nothing is saved.
    public sealed class WmiLink
    {
        public readonly string Host;
        readonly RemoteCredentials credentials;
        readonly TimeSpan connectTimeout;
        public TimeSpan QueryTimeout = TimeSpan.FromSeconds(30);

        public WmiLink(string host, RemoteCredentials credentials, TimeSpan connectTimeout)
        {
            Host = host;
            this.credentials = credentials;
            this.connectTimeout = connectTimeout;
        }

        public ConnectionOptions Options()
        {
            ConnectionOptions co = new ConnectionOptions();
            co.Timeout = connectTimeout;
            co.Impersonation = ImpersonationLevel.Impersonate;
            co.Authentication = AuthenticationLevel.Default;
            co.EnablePrivileges = false;
            if (credentials != null && credentials.IsSet)
            {
                co.Username = credentials.User;
                co.SecurePassword = credentials.Password;
            }
            return co;
        }

        // Connects to a namespace such as root\default. Throws the Windows error (COMException, UnauthorizedAccessException, ...) or TimeoutException.
        public ManagementScope Connect(string ns)
        {
            ManagementScope scope = new ManagementScope(@"\\" + Host + @"\" + ns, Options());
            Exception err;
            bool done = Guard.Run(delegate { scope.Connect(); }, connectTimeout + TimeSpan.FromSeconds(5), out err);
            if (!done) throw new TimeoutException("The connection to " + Host + " timed out.");
            if (err != null) throw new InvalidOperationException(err.Message, err);
            return scope;
        }

        public List<Dictionary<string, object>> Query(ManagementScope scope, string wql)
        {
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
            EnumerationOptions eo = new EnumerationOptions();
            eo.Timeout = QueryTimeout;
            eo.ReturnImmediately = true;
            eo.Rewindable = false;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery(wql), eo))
            using (ManagementObjectCollection c = s.Get())
            {
                foreach (ManagementBaseObject o in c)
                {
                    Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (PropertyData p in o.Properties) d[p.Name] = p.Value;
                    rows.Add(d);
                    o.Dispose();
                }
            }
            return rows;
        }
    }

    // StdRegProv in \\<pc>\root\default over several connections, so many values of one key can be read in parallel.
    public sealed class WmiStdRegProv : IStdRegProv
    {
        sealed class Conn
        {
            public ManagementScope Scope;
            public ManagementClass Class;
        }

        readonly WmiLink link;
        readonly int max;
        readonly object gate = new object();
        readonly Stack<Conn> free = new Stack<Conn>();
        readonly List<Conn> all = new List<Conn>();
        bool disposed;

        public WmiStdRegProv(WmiLink link, int connections)
        {
            this.link = link;
            max = Math.Max(1, connections);
            // The first connection is made now, so a wrong name, a firewall or a refused login shows up here.
            Release(Open());
        }

        Conn Open()
        {
            Conn c = new Conn();
            c.Scope = link.Connect(@"root\default");
            c.Class = new ManagementClass(c.Scope, new ManagementPath("StdRegProv"), null);
            lock (gate) { all.Add(c); }
            return c;
        }

        Conn Acquire()
        {
            lock (gate)
            {
                while (true)
                {
                    if (disposed) throw new ObjectDisposedException("WmiStdRegProv");
                    if (free.Count > 0) return free.Pop();
                    if (all.Count < max) break;
                    Monitor.Wait(gate, 1000);
                }
            }
            return Open();
        }

        void Release(Conn c)
        {
            lock (gate)
            {
                free.Push(c);
                Monitor.PulseAll(gate);
            }
        }

        // Asks for the 64-bit registry, the same view as the local reads. A 32-bit Windows ignores it.
        InvokeMethodOptions Call()
        {
            ManagementNamedValueCollection ctx = new ManagementNamedValueCollection();
            ctx.Add("__ProviderArchitecture", 64);
            return new InvokeMethodOptions(ctx, link.QueryTimeout);
        }

        static uint Code(ManagementBaseObject o)
        {
            object rv = o == null ? null : o["ReturnValue"];
            return rv == null ? 0xFFFFFFFFu : Convert.ToUInt32(rv, CultureInfo.InvariantCulture);
        }

        ManagementBaseObject Invoke(Conn c, string method, uint hive, string sub, string name)
        {
            ManagementBaseObject inp = c.Class.GetMethodParameters(method);
            inp["hDefKey"] = hive;
            inp["sSubKeyName"] = sub;
            if (name != null) inp["sValueName"] = name;
            return c.Class.InvokeMethod(method, inp, Call());
        }

        public uint EnumKey(uint hive, string sub, out string[] names)
        {
            names = null;
            Conn c = Acquire();
            try
            {
                ManagementBaseObject o = Invoke(c, "EnumKey", hive, sub, null);
                uint code = Code(o);
                if (code == 0) names = o["sNames"] as string[];
                return code;
            }
            finally { Release(c); }
        }

        public uint EnumValues(uint hive, string sub, out string[] names, out int[] types)
        {
            names = null;
            types = null;
            Conn c = Acquire();
            try
            {
                ManagementBaseObject o = Invoke(c, "EnumValues", hive, sub, null);
                uint code = Code(o);
                if (code == 0)
                {
                    names = o["sNames"] as string[];
                    Array t = o["Types"] as Array;
                    if (t != null)
                    {
                        types = new int[t.Length];
                        for (int i = 0; i < t.Length; i++) types[i] = Convert.ToInt32(t.GetValue(i), CultureInfo.InvariantCulture);
                    }
                }
                return code;
            }
            finally { Release(c); }
        }

        public uint GetValue(uint hive, string sub, string name, int type, out object value)
        {
            Conn c = Acquire();
            try { return GetOn(c, hive, sub, name, type, out value); }
            finally { Release(c); }
        }

        uint GetOn(Conn c, uint hive, string sub, string name, int type, out object value)
        {
            value = null;
            string method;
            string prop;
            switch (type)
            {
                case 1:
                case 2: method = "GetStringValue"; prop = "sValue"; break;
                case 4: method = "GetDWORDValue"; prop = "uValue"; break;
                case 7: method = "GetMultiStringValue"; prop = "sValue"; break;
                case 11: method = "GetQWORDValue"; prop = "uValue"; break;
                default: method = "GetBinaryValue"; prop = "uValue"; break;
            }
            ManagementBaseObject o = Invoke(c, method, hive, sub, name);
            uint code = Code(o);
            // A REG_EXPAND_SZ that GetStringValue refuses is read expanded: the text then has the variables of that PC filled in.
            if (code != 0 && type == 2 && !RemoteErrors.IsAccessDenied(code) && !RemoteErrors.IsMissing(code))
            {
                o = Invoke(c, "GetExpandedStringValue", hive, sub, name);
                code = Code(o);
            }
            if (code != 0) return code;
            object v = o[prop];
            switch (type)
            {
                case 4: value = v == null ? 0u : Convert.ToUInt32(v, CultureInfo.InvariantCulture); break;
                // 64-bit numbers come back as text in WMI.
                case 11: value = v == null ? 0ul : Convert.ToUInt64(v, CultureInfo.InvariantCulture); break;
                case 1:
                case 2: value = v as string ?? ""; break;
                case 7: value = v as string[] ?? new string[0]; break;
                default:
                    byte[] b = v as byte[];
                    if (b == null)
                    {
                        Array a = v as Array;
                        if (a != null)
                        {
                            b = new byte[a.Length];
                            for (int i = 0; i < a.Length; i++) b[i] = Convert.ToByte(a.GetValue(i), CultureInfo.InvariantCulture);
                        }
                    }
                    value = b ?? new byte[0];
                    break;
            }
            return 0;
        }

        public void GetValues(uint hive, string sub, string[] names, int[] types, uint[] codes, object[] values)
        {
            int n = names.Length;
            int workers = Math.Min(max, n);
            if (workers <= 1)
            {
                for (int i = 0; i < n; i++) codes[i] = GetValue(hive, sub, names[i], types[i], out values[i]);
                return;
            }
            int next = -1;
            Exception first = null;
            Thread[] threads = new Thread[workers];
            for (int w = 0; w < workers; w++)
            {
                threads[w] = new Thread(delegate ()
                {
                    Conn c = null;
                    try
                    {
                        c = Acquire();
                        while (first == null)
                        {
                            int i = Interlocked.Increment(ref next);
                            if (i >= n) break;
                            object v;
                            codes[i] = GetOn(c, hive, sub, names[i], types[i], out v);
                            values[i] = v;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (first == null) first = ex;
                    }
                    finally
                    {
                        if (c != null) Release(c);
                    }
                });
                threads[w].IsBackground = true;
                threads[w].Start();
            }
            foreach (Thread t in threads) t.Join();
            if (first != null) throw new InvalidOperationException(first.Message, first);
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                foreach (Conn c in all) c.Class.Dispose();
                all.Clear();
                free.Clear();
                Monitor.PulseAll(gate);
            }
        }
    }

    // Win32_Service over WMI: the state of a service, and the three calls that Remote Registry needs.
    public interface IServiceControl : IDisposable
    {
        RemoteServiceState Get(string name);
        // mode is Automatic, Manual or Disabled. Returns the Win32_Service return value (0 is success).
        uint ChangeStartMode(string name, string mode);
        uint Start(string name);
        uint Stop(string name);
    }

    public sealed class WmiServiceControl : IServiceControl
    {
        readonly ManagementScope scope;

        public WmiServiceControl(WmiLink link)
        {
            scope = link.Connect(@"root\cimv2");
        }

        ManagementObject Service(string name)
        {
            return new ManagementObject(scope, new ManagementPath("Win32_Service.Name='" + name.Replace("'", "") + "'"), null);
        }

        public RemoteServiceState Get(string name)
        {
            RemoteServiceState s = new RemoteServiceState();
            try
            {
                using (ManagementObject o = Service(name))
                {
                    o.Get();
                    s.Exists = true;
                    s.State = Convert.ToString(o["State"], CultureInfo.InvariantCulture);
                    s.StartMode = Convert.ToString(o["StartMode"], CultureInfo.InvariantCulture);
                }
            }
            catch (ManagementException ex)
            {
                if (ex.ErrorCode != ManagementStatus.NotFound) throw;
            }
            return s;
        }

        uint Invoke(string name, string method, ManagementBaseObject args)
        {
            using (ManagementObject o = Service(name))
            {
                ManagementBaseObject r = o.InvokeMethod(method, args, null);
                object rv = r == null ? null : r["ReturnValue"];
                return rv == null ? 0xFFFFFFFFu : Convert.ToUInt32(rv, CultureInfo.InvariantCulture);
            }
        }

        public uint ChangeStartMode(string name, string mode)
        {
            using (ManagementObject o = Service(name))
            {
                ManagementBaseObject inp = o.GetMethodParameters("ChangeStartMode");
                inp["StartMode"] = mode;
                ManagementBaseObject r = o.InvokeMethod("ChangeStartMode", inp, null);
                object rv = r == null ? null : r["ReturnValue"];
                return rv == null ? 0xFFFFFFFFu : Convert.ToUInt32(rv, CultureInfo.InvariantCulture);
            }
        }

        public uint Start(string name)
        {
            return Invoke(name, "StartService", null);
        }

        public uint Stop(string name)
        {
            return Invoke(name, "StopService", null);
        }

        public void Dispose() { }
    }

    // A connection to \\<pc>\IPC$ with another account, so the Remote Registry service and the C$ share accept it. Local only; undone on Dispose.
    public sealed class SmbSession : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NetResource
        {
#pragma warning disable 0649
            public int Scope;
            public int Type;
            public int DisplayType;
            public int Usage;
            public string LocalName;
            public string RemoteName;
            public string Comment;
            public string Provider;
#pragma warning restore 0649
        }

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetAddConnection2(ref NetResource resource, IntPtr password, string user, int flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetCancelConnection2(string name, int flags, bool force);

        readonly string share;
        bool open;

        SmbSession(string share)
        {
            this.share = share;
        }

        // Throws RemoteException with the reason when Windows refuses the account.
        public static SmbSession Open(string host, RemoteCredentials c)
        {
            string share = @"\\" + host + @"\IPC$";
            NetResource r = new NetResource();
            r.RemoteName = share;
            IntPtr pw = IntPtr.Zero;
            int rc;
            try
            {
                pw = Marshal.SecureStringToGlobalAllocUnicode(c.Password ?? new SecureString());
                rc = WNetAddConnection2(ref r, pw, c.User, 0);
            }
            catch (DllNotFoundException) { return null; }
            finally
            {
                if (pw != IntPtr.Zero) Marshal.ZeroFreeGlobalAllocUnicode(pw);
            }
            if (rc != 0)
            {
                RemoteIssue i = RemoteErrors.FromHResult(unchecked((int)(0x80070000u | (uint)(rc & 0xFFFF))), "File sharing", host);
                if (i == null) i = new RemoteIssue(RemoteProblem.LogonFailed, "Windows could not sign in to " + host + " (error " + rc.ToString(CultureInfo.InvariantCulture) + ").", "Check the user name and password.", true);
                // 86 is a wrong password.
                if (rc == 86 || rc == 1326) i = new RemoteIssue(RemoteProblem.LogonFailed, "The user name or password was not accepted by " + host + ".", "Check the user name and password, and write the user as DOMAIN\\name.", true);
                throw new RemoteException(i);
            }
            SmbSession s = new SmbSession(share);
            s.open = true;
            return s;
        }

        public void Dispose()
        {
            if (!open) return;
            open = false;
            try { WNetCancelConnection2(share, 0, true); }
            catch (Exception) { }
        }
    }

    sealed class LiveRemoteHost : IRemoteHost
    {
        readonly string name;
        readonly string via;
        readonly IRegSource reg;
        readonly StdRegSource std;
        readonly LiveRegistry rr;
        readonly IRsopSource rsop;
        readonly IEventSource events;
        readonly WmiLink link;
        readonly List<IDisposable> owned = new List<IDisposable>();
        readonly List<string> notes = new List<string>();
        readonly string computer;
        RemoteServiceState rrState;

        public LiveRemoteHost(string name, string via, IRegSource reg, IRsopSource rsop, IEventSource events, WmiLink link, string computer)
        {
            this.name = name;
            this.via = via;
            this.reg = reg;
            std = reg as StdRegSource;
            rr = reg as LiveRegistry;
            this.rsop = rsop;
            this.events = events;
            this.link = link;
            this.computer = computer;
        }

        public void Own(IDisposable d)
        {
            if (d != null) owned.Add(d);
        }

        public void SetRemoteRegistryState(RemoteServiceState s)
        {
            rrState = s;
        }

        public string Name { get { return name; } }
        public string RegistryVia { get { return via; } }
        public IRegSource Registry { get { return reg; } }
        public IRsopSource Rsop { get { return rsop; } }
        public IEventSource Events { get { return events; } }
        public List<string> Notes { get { return notes; } }
        public RemoteServiceState RemoteRegistryState { get { return rrState; } }

        public void SetUserSid(string sid)
        {
            if (std != null) std.UserSid = sid;
            if (rr != null) rr.UserSid = sid;
        }

        public RemoteIssue RegistryIssue
        {
            get
            {
                if (std != null)
                {
                    if (std.Fatal != null) return std.Fatal;
                    if (std.Unexpected > 0)
                    {
                        string n = "Some registry reads on " + computer + " returned an error and were left out: " + std.FirstUnexpected + (std.Unexpected > 1 ? " (and " + (std.Unexpected - 1).ToString(CultureInfo.InvariantCulture) + " more)." : "");
                        if (!notes.Contains(n)) notes.Add(n);
                    }
                    return null;
                }
                if (rr != null && rr.ConnectError != null) return RemoteErrors.Explain(rr.ConnectError, "Registry (Remote Registry)", computer);
                return null;
            }
        }

        public RemoteHostFacts ReadFacts()
        {
            RemoteHostFacts f = new RemoteHostFacts();
            if (link == null) return f;
            ManagementScope scope;
            try { scope = link.Connect(@"root\cimv2"); }
            catch (Exception ex)
            {
                f.Notes.Add(RemoteErrors.Explain(ex, "Device facts", computer).ToString());
                return f;
            }
            const string G = DeviceCollector.GDevice;
            try
            {
                foreach (Dictionary<string, object> r in link.Query(scope, "SELECT Name, Manufacturer, Model, UserName, Domain, PartOfDomain, TotalPhysicalMemory FROM Win32_ComputerSystem"))
                {
                    f.Name = Str(r, "Name");
                    f.ConsoleUser = Str(r, "UserName");
                    Add(f, G, "Computer name", f.Name);
                    Add(f, G, "Manufacturer", Str(r, "Manufacturer"));
                    Add(f, G, "Model", Str(r, "Model"));
                    Add(f, G, "Signed-in user", f.ConsoleUser);
                    object mem;
                    if (r.TryGetValue("TotalPhysicalMemory", out mem) && mem != null)
                    {
                        double gb = Convert.ToDouble(mem, CultureInfo.InvariantCulture) / (1024.0 * 1024 * 1024);
                        Add(f, G, "Memory", Math.Round(gb, 1).ToString("0.#", CultureInfo.InvariantCulture) + " GB");
                    }
                    break;
                }
            }
            catch (Exception ex) { f.Notes.Add(RemoteErrors.Explain(ex, "Device facts", computer).ToString()); }
            try
            {
                foreach (Dictionary<string, object> r in link.Query(scope, "SELECT Caption, Version, LastBootUpTime FROM Win32_OperatingSystem"))
                {
                    f.OsCaption = (Str(r, "Caption") + " " + Str(r, "Version")).Trim();
                    string boot = Str(r, "LastBootUpTime");
                    if (!string.IsNullOrEmpty(boot))
                    {
                        try { Add(f, G, "Last start", ManagementDateTimeConverter.ToDateTime(boot).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)); }
                        catch (Exception) { }
                    }
                    break;
                }
            }
            catch (Exception) { }
            try
            {
                foreach (Dictionary<string, object> r in link.Query(scope, "SELECT SerialNumber FROM Win32_BIOS"))
                {
                    Add(f, G, "Serial number", Str(r, "SerialNumber"));
                    break;
                }
            }
            catch (Exception) { }
            // The owner of explorer.exe is a second way to find the user at the console, when the name from the registry does not match.
            if (string.IsNullOrEmpty(f.ConsoleUser))
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM Win32_Process WHERE Name='explorer.exe'")))
                    using (ManagementObjectCollection c = s.Get())
                    {
                        foreach (ManagementObject p in c)
                        {
                            using (p)
                            {
                                ManagementBaseObject o = p.InvokeMethod("GetOwnerSid", null, null);
                                if (o != null && Convert.ToUInt32(o["ReturnValue"], CultureInfo.InvariantCulture) == 0)
                                {
                                    f.ConsoleSid = Convert.ToString(o["Sid"], CultureInfo.InvariantCulture);
                                    break;
                                }
                            }
                        }
                    }
                }
                catch (Exception) { }
            }
            return f;
        }

        static string Str(Dictionary<string, object> r, string key)
        {
            object v;
            return r.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : null;
        }

        static void Add(RemoteHostFacts f, string group, string label, string value)
        {
            if (!string.IsNullOrEmpty(value)) f.Items.Add(new InfoItem(group, label, value));
        }

        public void Dispose()
        {
            IDisposable d = reg as IDisposable;
            if (d != null)
            {
                try { d.Dispose(); }
                catch (Exception) { }
            }
            foreach (IDisposable o in owned)
            {
                try { o.Dispose(); }
                catch (Exception) { }
            }
            owned.Clear();
        }
    }

    // Connects to a real PC: WMI for the registry, Group Policy and facts; the Remote Registry service when it is the faster path.
    public sealed class LiveRemoteConnector : IRemoteConnector
    {
        public IRemoteHost Connect(RemoteTarget target, PreflightResult pre, RemoteOptions o, ProgressReporter progress, CancellationToken cancel)
        {
            string host = pre.Host;
            string pc = target.ShortName;
            RemoteCredentials creds = o.Credentials != null && o.Credentials.IsSet ? o.Credentials : null;
            WmiLink link = new WmiLink(host, creds, o.ConnectTimeout);
            link.QueryTimeout = o.QueryTimeout;
            List<IDisposable> owned = new List<IDisposable>();
            List<string> notes = new List<string>();
            try
            {
                // Another account for the file share too, so the Intune logs and the Remote Registry service accept it.
                if (creds != null && pre.Smb)
                {
                    try { owned.Add(SmbSession.Open(host, creds)); }
                    catch (RemoteException ex)
                    {
                        if (ex.Issue.Problem == RemoteProblem.LogonFailed && o.Registry == RemoteRegistryMode.RemoteRegistry) throw;
                        notes.Add("The file share of " + pc + " did not accept the account: " + ex.Issue.Sentence);
                    }
                }
                cancel.ThrowIfCancellationRequested();

                IRegSource reg = null;
                string via = null;
                RemoteIssue wmiIssue = null;
                RemoteServiceState rrState = null;
                StdRegSource std = null;

                if (o.Registry != RemoteRegistryMode.RemoteRegistry && pre.Rpc)
                {
                    try
                    {
                        WmiStdRegProv prov = new WmiStdRegProv(link, o.Workers);
                        std = new StdRegSource(prov, pc, null, cancel);
                        // One read to prove that the account may read the registry of that PC.
                        std.Get(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
                        if (std.Fatal != null) wmiIssue = std.Fatal;
                        else if (std.Denied.Count > 0) wmiIssue = RemoteErrors.Explain(new UnauthorizedAccessException(), "Registry", pc);
                    }
                    catch (Exception ex)
                    {
                        wmiIssue = RemoteErrors.Explain(ex, "Registry", pc);
                    }
                    if (wmiIssue != null && std != null)
                    {
                        std.Dispose();
                        std = null;
                    }
                }
                else if (o.Registry != RemoteRegistryMode.RemoteRegistry) wmiIssue = pre.Issue;
                cancel.ThrowIfCancellationRequested();

                // Remote Registry is faster, so it is used when it is already running. It is never started here.
                LiveRegistry rr = null;
                if (std != null)
                {
                    std.Join = new RemoteJoin(link);
                    try
                    {
                        WmiServiceControl sc = new WmiServiceControl(link);
                        owned.Add(sc);
                        rrState = sc.Get("RemoteRegistry");
                    }
                    catch (Exception) { rrState = null; }
                    if (o.Registry == RemoteRegistryMode.Auto && rrState != null && rrState.Running && pre.Smb)
                    {
                        LiveRegistry fast = new LiveRegistry(host, null);
                        fast.RemoteJoin = std.Join;
                        if (fast.Probe() == null) rr = fast;
                        else fast.Dispose();
                    }
                }
                else if (o.Registry != RemoteRegistryMode.Wmi && pre.Smb)
                {
                    LiveRegistry slow = new LiveRegistry(host, null);
                    Exception err = slow.Probe();
                    if (err == null) rr = slow;
                    else
                    {
                        slow.Dispose();
                        RemoteIssue rrIssue = RemoteErrors.Explain(err, "Registry (Remote Registry)", pc);
                        throw new RemoteException(wmiIssue != null ? Combine(wmiIssue, rrIssue) : rrIssue);
                    }
                }
                if (rr != null)
                {
                    if (std != null) { std.Dispose(); std = null; }
                    reg = rr;
                    via = "Remote Registry";
                }
                else if (std != null)
                {
                    reg = std;
                    via = "WMI";
                }
                else throw new RemoteException(wmiIssue ?? pre.Issue ?? new RemoteIssue(RemoteProblem.Other, "The registry of " + pc + " could not be read.", "", true));

                IRsopSource rsop = pre.Rpc && wmiIssue == null ? new LiveRsop(host, delegate { return link.Options(); }) : null;
                IEventSource events = pre.Rpc ? new LiveEvents(host, creds) : null;
                LiveRemoteHost h = new LiveRemoteHost(host, via, reg, rsop, events, wmiIssue == null && pre.Rpc ? link : null, pc);
                foreach (IDisposable d in owned) h.Own(d);
                owned.Clear();
                foreach (string n in notes) h.Notes.Add(n);
                h.SetRemoteRegistryState(rrState);
                if (rsop == null) h.Notes.Add("Group Policy was not read, because WMI did not answer on " + pc + ".");
                return h;
            }
            catch (Exception)
            {
                foreach (IDisposable d in owned)
                {
                    try { d.Dispose(); }
                    catch (Exception) { }
                }
                throw;
            }
        }

        static RemoteIssue Combine(RemoteIssue wmi, RemoteIssue rr)
        {
            return new RemoteIssue(wmi.Problem, wmi.Sentence + " The Remote Registry service did not help either: " + rr.Sentence, rr.Todo, true);
        }
    }

    // Join state of the other PC, from WMI (domain or workgroup). The Entra part comes from its registry, like on this PC when the API is missing.
    sealed class RemoteJoin : IJoinSource
    {
        readonly WmiLink link;

        public RemoteJoin(WmiLink link)
        {
            this.link = link;
        }

        public JoinState Read()
        {
            JoinState j = new JoinState();
            try
            {
                ManagementScope scope = link.Connect(@"root\cimv2");
                foreach (Dictionary<string, object> r in link.Query(scope, "SELECT Domain, PartOfDomain FROM Win32_ComputerSystem"))
                {
                    object part, dom;
                    r.TryGetValue("PartOfDomain", out part);
                    r.TryGetValue("Domain", out dom);
                    bool inDomain = part != null && Convert.ToBoolean(part, CultureInfo.InvariantCulture);
                    j.NetJoinStatus = inDomain ? 3 : 2;
                    j.NetJoinName = dom == null ? null : Convert.ToString(dom, CultureInfo.InvariantCulture);
                    break;
                }
            }
            catch (Exception) { }
            return j;
        }
    }

    // Remembers what PolicyVice changed on a PC to start Remote Registry, and puts it back.
    // Never automatic: the screen asks first, and Restore runs when the user disconnects.
    public sealed class RemoteRegistryStarter : IDisposable
    {
        public const string ServiceName = "RemoteRegistry";

        readonly IServiceControl svc;
        readonly string pc;
        readonly string stateFile;
        RemoteServiceState before;
        bool changedMode;
        bool started;
        bool restored;

        public RemoteRegistryStarter(IServiceControl svc, string computer, string stateFile)
        {
            this.svc = svc;
            pc = computer;
            this.stateFile = stateFile;
        }

        // The state before PolicyVice changed anything.
        public RemoteServiceState Before
        {
            get { return before; }
        }

        // True when a Restore is still needed.
        public bool NeedsRestore
        {
            get { return (changedMode || started) && !restored; }
        }

        // Starts the service. If it is disabled, the start type is set to Manual first. Returns null on success, else the reason.
        public RemoteIssue Start()
        {
            restored = false;
            before = svc.Get(ServiceName);
            if (!before.Exists) return new RemoteIssue(RemoteProblem.ServiceStopped, "The Remote Registry service is not installed on " + pc + ".", "", true);
            if (before.Running) return null;
            if (before.Disabled)
            {
                uint c = svc.ChangeStartMode(ServiceName, "Manual");
                if (c != 0) return Fail("set the start type of the Remote Registry service on " + pc, c);
                changedMode = true;
                Save();
            }
            uint s = svc.Start(ServiceName);
            if (s != 0 && s != 10)
            {
                RemoteIssue issue = Fail("start the Remote Registry service on " + pc, s);
                RestoreMode();
                return issue;
            }
            started = s == 0;
            Save();
            for (int i = 0; i < 20; i++)
            {
                RemoteServiceState now = svc.Get(ServiceName);
                if (now.Running) return null;
                Thread.Sleep(500);
            }
            RemoteIssue late = new RemoteIssue(RemoteProblem.Timeout, "The Remote Registry service on " + pc + " did not start in time.", "", true);
            Restore();
            return late;
        }

        static RemoteIssue Fail(string what, uint code)
        {
            return new RemoteIssue(code == 2 ? RemoteProblem.AccessDenied : RemoteProblem.Other, "PolicyVice could not " + what + ": " + RemoteErrors.ServiceCode(code), code == 2 ? "Use an account that is an administrator on that PC." : "", true);
        }

        void RestoreMode()
        {
            if (!changedMode || before == null) return;
            if (svc.ChangeStartMode(ServiceName, ModeFor(before.StartMode)) == 0) changedMode = false;
        }

        // Win32_Service.StartMode says Auto, ChangeStartMode wants Automatic.
        public static string ModeFor(string startMode)
        {
            if (string.Equals(startMode, "Auto", StringComparison.OrdinalIgnoreCase)) return "Automatic";
            if (string.Equals(startMode, "Disabled", StringComparison.OrdinalIgnoreCase)) return "Disabled";
            return "Manual";
        }

        // Puts the service back as it was: stopped if PolicyVice started it, and the old start type. Returns null on success.
        public RemoteIssue Restore()
        {
            if (!NeedsRestore) return null;
            RemoteIssue issue = null;
            if (started)
            {
                uint c = svc.Stop(ServiceName);
                if (c == 0 || c == 5 || c == 6) started = false;
                else issue = Fail("stop the Remote Registry service on " + pc, c);
            }
            if (changedMode && before != null)
            {
                uint c = svc.ChangeStartMode(ServiceName, ModeFor(before.StartMode));
                if (c == 0) changedMode = false;
                else if (issue == null) issue = Fail("restore the start type of the Remote Registry service on " + pc, c);
            }
            if (!changedMode && !started)
            {
                restored = true;
                Clear();
            }
            return issue;
        }

        public void Dispose()
        {
            try { Restore(); }
            catch (Exception) { }
            svc.Dispose();
        }

        // The file lets the next start of PolicyVice put the service back after a crash. One line per PC.
        void Save()
        {
            if (string.IsNullOrEmpty(stateFile) || before == null) return;
            try
            {
                System.IO.File.WriteAllText(stateFile, pc + "|" + before.StartMode + "|" + (started ? "1" : "0") + "|" + (changedMode ? "1" : "0") + Environment.NewLine);
            }
            catch (Exception) { }
        }

        void Clear()
        {
            if (string.IsNullOrEmpty(stateFile)) return;
            try { if (System.IO.File.Exists(stateFile)) System.IO.File.Delete(stateFile); }
            catch (Exception) { }
        }

        // What an earlier run left behind, or null. Format: pc|StartMode|started|changedMode.
        public static string[] ReadPending(string stateFile)
        {
            try
            {
                if (string.IsNullOrEmpty(stateFile) || !System.IO.File.Exists(stateFile)) return null;
                string[] p = System.IO.File.ReadAllText(stateFile).Trim().Split('|');
                return p.Length == 4 ? p : null;
            }
            catch (Exception) { return null; }
        }

        // Puts back what an earlier run left behind (it crashed or was closed). The service must be reachable again.
        public static RemoteIssue RestorePending(string stateFile, IServiceControl svc)
        {
            string[] p = ReadPending(stateFile);
            if (p == null) return null;
            RemoteRegistryStarter s = new RemoteRegistryStarter(svc, p[0], stateFile);
            s.before = new RemoteServiceState();
            s.before.Exists = true;
            s.before.StartMode = p[1];
            s.started = p[2] == "1";
            s.changedMode = p[3] == "1";
            RemoteIssue r = s.Restore();
            return r;
        }
    }
}
