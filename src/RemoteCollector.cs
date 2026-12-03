namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Threading;

    public enum RemoteRegistryMode
    {
        // WMI first. The Remote Registry service when it is already running, because it is faster. Also when WMI is blocked.
        Auto,
        // Only WMI (StdRegProv). Works without the Remote Registry service.
        Wmi,
        // Only the Remote Registry service.
        RemoteRegistry
    }

    public sealed class RemoteOptions
    {
        public string Computer;
        // The DNS suffix to add to a short name. Null uses the one of this PC.
        public string DnsSuffix;
        // Null reads as the current Windows user (Kerberos).
        public RemoteCredentials Credentials;
        public RemoteRegistryMode Registry = RemoteRegistryMode.Auto;
        public int EventDays = 7;
        public bool ReadGroupPolicy = true;
        public bool ReadEvents = true;
        // Names of apps and scripts from the Intune Management Extension logs on the other PC (\\pc\C$\...). Read only.
        public bool ReadIntuneLogs = true;
        public TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);
        public TimeSpan QueryTimeout = TimeSpan.FromSeconds(30);
        public TimeSpan EventsTimeout = TimeSpan.FromSeconds(90);
        public TimeSpan LogsTimeout = TimeSpan.FromSeconds(60);
        public TimeSpan TotalTimeout = TimeSpan.FromMinutes(6);
        // How many registry reads a normal PC needs; only used to show a believable percent.
        public int ExpectedRegistryCalls = 4000;
        // Parallel WMI connections for reading many values of one key.
        public int Workers = 6;
        public string Version;
        // Who reads, for the snapshot. Null uses the current Windows user.
        public string ReadBy;
        // The local ADMX files. Null loads the PolicyDefinitions folder of this PC.
        public AdmxCatalog Catalog;
        // Replace the network and the Windows calls (tests).
        public INetProbe Net;
        public IRemoteConnector Connector;
        // Replace the folder with the Intune logs (tests). Null uses \\<pc>\C$\ProgramData\Microsoft\IntuneManagementExtension\Logs.
        public string ImeLogFolder;
        public RemoteProgressHandler Progress;
    }

    // What WMI says about the PC, besides the registry.
    public sealed class RemoteHostFacts
    {
        public string Name;
        // DOMAIN\name of the user at the console, from Win32_ComputerSystem.UserName.
        public string ConsoleUser;
        // The SID of the owner of explorer.exe, as a second way to find that user. Null when not read.
        public string ConsoleSid;
        public string OsCaption;
        public List<InfoItem> Items = new List<InfoItem>();
        public List<string> Notes = new List<string>();
    }

    // The state of a Windows service on the other PC (Win32_Service).
    public sealed class RemoteServiceState
    {
        public bool Exists;
        // Running, Stopped, Start Pending, Stop Pending, Paused, ...
        public string State;
        // Auto, Manual, Disabled, Boot, System.
        public string StartMode;

        public bool Running
        {
            get { return string.Equals(State, "Running", StringComparison.OrdinalIgnoreCase); }
        }

        public bool Disabled
        {
            get { return string.Equals(StartMode, "Disabled", StringComparison.OrdinalIgnoreCase); }
        }

        public override string ToString()
        {
            return !Exists ? "not installed" : State + " (" + StartMode + ")";
        }
    }

    // One connected PC: the sources that the Collector reads. Disposing it closes every connection.
    public interface IRemoteHost : IDisposable
    {
        string Name { get; }
        // "WMI" or "Remote Registry".
        string RegistryVia { get; }
        IRegSource Registry { get; }
        // Null when WMI cannot be used. Then Group Policy is reported as not read.
        IRsopSource Rsop { get; }
        IEventSource Events { get; }
        RemoteHostFacts ReadFacts();
        // The user whose HKCU is read: the signed-in user of that PC. Null when nobody is signed in.
        void SetUserSid(string sid);
        // Set when reading stopped because the PC stopped answering. Null when all went well.
        RemoteIssue RegistryIssue { get; }
        // Null when not read.
        RemoteServiceState RemoteRegistryState { get; }
        List<string> Notes { get; }
    }

    public interface IRemoteConnector
    {
        // Throws RemoteException with a plain sentence when the PC cannot be read at all.
        IRemoteHost Connect(RemoteTarget target, PreflightResult pre, RemoteOptions options, ProgressReporter progress, CancellationToken cancel);
    }

    // The network twin of Program.CollectLive: the same Collector over the registry, Group Policy and events of another PC.
    // Result: a normal Snapshot. Computer is the PC, and Device has the group "Collection" with "Read over the network".
    public static class RemoteCollector
    {
        public const string LabelRead = "Read over the network";
        public const string LabelBy = "Read by";
        public const string LabelRemoteRegistry = "Remote Registry service";

        // Reads the PC. Throws RemoteException (a plain sentence in Message), OperationCanceledException when cancelled.
        // Call it on a background thread: it blocks until done, and returns or throws within options.TotalTimeout.
        public static Snapshot Collect(RemoteOptions options, CancellationToken cancel)
        {
            if (options == null) throw new ArgumentNullException("options");
            ProgressReporter progress = new ProgressReporter(options.Progress);
            Snapshot result = null;
            Exception error = null;
            ManualResetEvent done = new ManualResetEvent(false);
            Thread t = new Thread(delegate ()
            {
                try { result = Run(options, progress, cancel); }
                catch (Exception ex) { error = ex; }
                finally { done.Set(); }
            });
            t.IsBackground = true;
            t.Name = "PolicyVice remote reader";
            t.Start();
            int which = WaitHandle.WaitAny(new WaitHandle[] { done, cancel.WaitHandle }, options.TotalTimeout);
            if (which == 1 && !done.WaitOne(0)) throw new OperationCanceledException(cancel);
            if (which == WaitHandle.WaitTimeout)
                throw new RemoteException(new RemoteIssue(RemoteProblem.Timeout, "Reading " + options.Computer + " took longer than " + (int)options.TotalTimeout.TotalMinutes + " minutes, so it was stopped.", "The PC may be slow or far away on the network. Try again, or turn off Group Policy or events in the connect dialog to read less.", true));
            if (error != null)
            {
                if (error is RemoteException || error is OperationCanceledException) throw error;
                RemoteTarget tg;
                RemoteIssue bad;
                string pc = RemoteTarget.TryParse(options.Computer, out tg, out bad) ? tg.ShortName : options.Computer;
                throw new RemoteException(RemoteErrors.Explain(error, "The PC", pc));
            }
            return result;
        }

        static Snapshot Run(RemoteOptions o, ProgressReporter progress, CancellationToken cancel)
        {
            Stopwatch watch = Stopwatch.StartNew();
            progress.Report(RemoteSteps.Network, 0, o.Computer);
            RemoteTarget target;
            RemoteIssue bad;
            if (!RemoteTarget.TryParse(o.Computer, out target, out bad)) throw new RemoteException(bad);
            INetProbe net = o.Net ?? new LiveNetProbe();
            PreflightResult pre = RemotePreflight.Run(target, o.DnsSuffix ?? RemoteTarget.DefaultSuffix(), net, cancel);
            // Without RPC only the Remote Registry service is left, and only when it was not ruled out.
            if (!pre.Ok && !(pre.CanTryRemoteRegistry && o.Registry != RemoteRegistryMode.Wmi)) throw new RemoteException(pre.Issue);
            if (!pre.Ok && !pre.Resolved) throw new RemoteException(pre.Issue);
            progress.Report(RemoteSteps.Network, 100, pre.Host);
            cancel.ThrowIfCancellationRequested();

            progress.Report(RemoteSteps.Connecting, 0, pre.Host);
            IRemoteConnector connector = o.Connector ?? new LiveRemoteConnector();
            using (IRemoteHost host = connector.Connect(target, pre, o, progress, cancel))
            {
                progress.Report(RemoteSteps.Connecting, 100, host.Name);
                Snapshot s = ReadHost(host, target, pre, o, progress, cancel);
                s.Device.Add("Collection", LabelBy, string.IsNullOrEmpty(o.ReadBy) ? SafeUser() : o.ReadBy);
                s.Device.Add("Collection", "Time to read", ((int)Math.Round(watch.Elapsed.TotalSeconds)).ToString(CultureInfo.InvariantCulture) + " seconds");
                progress.Done();
                return s;
            }
        }

        static string SafeUser()
        {
            try { return Environment.UserDomainName + "\\" + Environment.UserName; }
            catch (Exception) { return null; }
        }

        static Snapshot ReadHost(IRemoteHost host, RemoteTarget target, PreflightResult pre, RemoteOptions o, ProgressReporter progress, CancellationToken cancel)
        {
            IRegSource reg = host.Registry;
            RemoteHostFacts facts = new RemoteHostFacts();
            try { facts = host.ReadFacts() ?? facts; }
            catch (Exception ex) { facts.Notes.Add(RemoteErrors.Explain(ex, "Device facts", target.ShortName).ToString()); }
            cancel.ThrowIfCancellationRequested();

            // HKCU of the PC is the signed-in user's: find that user, so user settings and user policy are read for them.
            List<RemoteUser> users = new List<RemoteUser>();
            try { users = RemoteUsers.Find(reg, facts.ConsoleUser, facts.ConsoleUser == null ? facts.ConsoleSid : null); }
            catch (Exception) { }
            string sid = RemoteUsers.CurrentSid(users);
            host.SetUserSid(sid);
            RemoteUser console = null;
            foreach (RemoteUser u in users) if (u.IsConsole) { console = u; break; }

            string name = !string.IsNullOrEmpty(facts.Name) ? facts.Name : target.ShortName;
            CollectOptions opt = new CollectOptions();
            opt.EventDays = o.ReadEvents ? o.EventDays : 0;
            opt.CurrentUserSid = sid;
            opt.Computer = name;
            opt.UserName = console != null ? console.Account : facts.ConsoleUser;
            opt.OsVersion = RemoteFacts.OsVersion(reg) ?? facts.OsCaption ?? "";
            // The read needs administrator rights on that PC, so a read that worked had them.
            opt.Elevated = true;
            opt.Version = o.Version;

            ProgressRegSource preg = new ProgressRegSource(reg, progress, cancel, o.ExpectedRegistryCalls);
            IRsopSource rsop = o.ReadGroupPolicy ? new ProgressRsop(host.Rsop, progress, cancel) : null;
            IEventSource events = o.ReadEvents && host.Events != null ? new GuardedEvents(host.Events, progress, cancel, o.EventsTimeout) : null;
            AdmxCatalog catalog = o.Catalog ?? DefaultCatalog();

            Snapshot s = Collector.Collect(preg, rsop, events, catalog, opt);
            cancel.ThrowIfCancellationRequested();

            RemoteIssue stopped = host.RegistryIssue;
            if (stopped != null)
            {
                if (stopped.Problem == RemoteProblem.Cancelled) throw new OperationCanceledException(cancel);
                throw new RemoteException(stopped);
            }
            if (s.Settings.Count == 0 && s.Enrollments.Count == 0 && s.Device.Get("Windows") == null)
                throw new RemoteException(new RemoteIssue(RemoteProblem.AccessDenied, "Nothing could be read from the registry of " + name + ".", "The account is probably not an administrator on that PC. Use an account that is in its local Administrators group.", true));

            // Names of apps and scripts. The registry only has IDs.
            if (o.ReadIntuneLogs)
            {
                progress.Report(RemoteSteps.IntuneLogs, 0, null);
                string folder = o.ImeLogFolder ?? (pre.Smb ? RemotePaths.ImeLogFolder(reg, pre.Host) : null);
                if (folder == null) AddNote(s, "The names of Intune apps and scripts were not read from the PC, because file sharing (port 445) did not answer.");
                else
                {
                    Exception err;
                    bool finished = Guard.Run(delegate
                    {
                        try { ImeLog.FillNamesFromFolder(s.Intune, folder); }
                        catch (Exception) { }
                    }, o.LogsTimeout, out err);
                    if (!finished) AddNote(s, "The Intune logs on the PC did not answer within " + (int)o.LogsTimeout.TotalSeconds + " seconds, so some app and script names may be missing.");
                }
                progress.Report(RemoteSteps.IntuneLogs, 100, null);
            }
            try { NameCache.Apply(s.Intune, NameCache.Load(s.Device.Get("Tenant ID"))); }
            catch (Exception) { }

            progress.Report(RemoteSteps.Facts, 0, null);
            Describe(s, host, facts, o, pre);
            foreach (string n in host.Notes) AddNote(s, n);
            foreach (string n in facts.Notes) AddNote(s, n);
            if (!o.ReadGroupPolicy) AddNote(s, "Group Policy was not read, as chosen. Group Policy values show as Unknown.");
            RemoteAdvice(s, name);
            progress.Report(RemoteSteps.Facts, 100, null);
            return s;
        }

        static AdmxCatalog DefaultCatalog()
        {
            AdmxCatalog c = new AdmxCatalog();
            try { c.LoadFolder(AdmxCatalog.DefaultFolder); }
            catch (Exception) { }
            return c;
        }

        static void AddNote(Snapshot s, string text)
        {
            if (string.IsNullOrEmpty(text) || s.Notes.Contains(text)) return;
            s.Notes.Add(text);
            s.Device.Add("Collection", "Note", text);
        }

        static void Describe(Snapshot s, IRemoteHost host, RemoteHostFacts facts, RemoteOptions o, PreflightResult pre)
        {
            List<string> how = new List<string>();
            how.Add("registry through " + (host.RegistryVia == "Remote Registry" ? "the Remote Registry service" : "WMI"));
            if (o.ReadGroupPolicy) how.Add(host.Rsop == null ? "Group Policy not read" : "Group Policy through WMI");
            if (o.ReadEvents) how.Add("events through Remote Event Log Management");
            s.Device.Add("Collection", LabelRead, pre.Host + ": " + string.Join(", ", how.ToArray()));
            RemoteServiceState rr = host.RemoteRegistryState;
            if (rr != null) s.Device.Add("Collection", LabelRemoteRegistry, rr.ToString());
            foreach (InfoItem i in facts.Items) s.Device.Items.Add(i);
        }

        // Advice in the notes says "Run PolicyVice as administrator", which is about this PC. For another PC it is about the account.
        static void RemoteAdvice(Snapshot s, string pc)
        {
            const string local = "Run PolicyVice as administrator.";
            string remote = "Use an account that is an administrator on " + pc + ".";
            for (int i = 0; i < s.Notes.Count; i++)
                if (s.Notes[i].IndexOf(local, StringComparison.Ordinal) >= 0) s.Notes[i] = s.Notes[i].Replace(local, remote);
            foreach (InfoItem it in s.Device.Items)
                if (it.Value != null && it.Value.IndexOf(local, StringComparison.Ordinal) >= 0) it.Value = it.Value.Replace(local, remote);
            foreach (ImeItem m in s.Intune)
                if (m.Detail != null && m.Detail.IndexOf(local, StringComparison.Ordinal) >= 0) m.Detail = m.Detail.Replace(local, remote);
        }
    }
}
