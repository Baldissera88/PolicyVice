namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Runtime.InteropServices;
    using System.Threading;

    // Whether a failed read failed because there is no connection (and not because of a sign-in, a permission, a missing
    // container or a storage account that is gone).
    public static class ConnectionLoss
    {
        const int MaxDepth = 8;
        static readonly string[] NotNetwork = { "trust relationship", "certificate", "ssl", "secure channel" };

        // True when the read failed because there is no connection to the internet or to the service (and not because of
        // a sign-in, a permission or an answer that was an error).
        public static bool Is(Exception ex)
        {
            for (int depth = 0; ex != null && depth < MaxDepth; depth++, ex = ex.InnerException)
            {
                if (ex is System.Security.Authentication.AuthenticationException || ex is UnauthorizedAccessException) return false;
                if (ex is SocketException || ex is TimeoutException) return true;
                WebException w = ex as WebException;
                if (w != null)
                {
                    if (w.Status == WebExceptionStatus.ProtocolError) return false;
                    if (LostStatus(w.Status)) return true;
                    continue;
                }
                GraphException g = ex as GraphException;
                if (g != null && g.Status != 0) return false;
                COMException c = ex as COMException;
                if (c != null && (c.ErrorCode == unchecked((int)0x800706BA) || c.ErrorCode == unchecked((int)0x800706BF))) return true;
                if (ex is System.Management.ManagementException && Has(ex.Message, "RPC server is unavailable")) return true;
                // Graph keeps only the text of a failed request: "Could not reach host: ...", made when no answer came.
                if (ex.Message != null && ex.Message.StartsWith("Could not reach ", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string n in NotNetwork) if (Has(ex.Message, n)) return false;
                    return true;
                }
            }
            return false;
        }

        // True when another PC did not answer: it is off, or not on the network, or the name is not found, or its RPC
        // service does not answer. Not a lost connection of this PC, so the bar says "not reachable", not "No connection".
        public static bool IsRemote(Exception ex)
        {
            for (int depth = 0; ex != null && depth < MaxDepth; depth++, ex = ex.InnerException)
            {
                RemoteException r = ex as RemoteException;
                if (r != null && r.Issue != null)
                {
                    switch (r.Issue.Problem)
                    {
                        case RemoteProblem.NameNotFound:
                        case RemoteProblem.NoAnswer:
                        case RemoteProblem.RpcBlocked:
                        case RemoteProblem.Timeout:
                            return true;
                    }
                    return false;
                }
            }
            return Is(ex);
        }

        static bool LostStatus(WebExceptionStatus s)
        {
            switch (s)
            {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.Timeout:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.KeepAliveFailure:
                case WebExceptionStatus.Pending:
                    return true;
            }
            return false;
        }

        static bool Has(string text, string part)
        {
            return text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    // The state of reading one place (or several, combined): when it last worked, whether the last try lost the connection.
    public sealed class ReadStatus
    {
        public string Name;
        // True for another PC that PolicyVice reads over the network: the bar then says it is not reachable.
        public readonly bool Remote;
        public DateTime LastGoodUtc = DateTime.MinValue, LastFailUtc = DateTime.MinValue;
        public bool Reading;
        bool offline;
        readonly List<ReadStatus> parts;
        public event EventHandler Changed;

        public ReadStatus(string name) { Name = name ?? ""; }

        public ReadStatus(string name, bool remote) { Name = name ?? ""; Remote = remote; }

        ReadStatus(string name, List<ReadStatus> parts) { Name = name ?? ""; this.parts = parts; }

        public bool Offline
        {
            get
            {
                if (parts != null) { foreach (ReadStatus p in parts) if (p.Offline) return true; return false; }
                return offline;
            }
        }

        void Raise()
        {
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void Begin()
        {
            if (Reading) return;
            Reading = true;
            Raise();
        }

        public void Good(DateTime nowUtc)
        {
            bool change = offline || Reading;
            LastGoodUtc = nowUtc;
            offline = false;
            Reading = false;
            if (change) Raise();
        }

        public void Failed(Exception ex, DateTime nowUtc)
        {
            bool now = Remote ? ConnectionLoss.IsRemote(ex) : ConnectionLoss.Is(ex);
            bool change = now != offline || Reading;
            LastFailUtc = nowUtc;
            offline = now;
            Reading = false;
            if (change) Raise();
        }

        // Forgets what was read, such as when another PC is shown.
        public void Reset(string name)
        {
            bool change = offline || Reading;
            Name = name ?? "";
            LastGoodUtc = DateTime.MinValue;
            LastFailUtc = DateTime.MinValue;
            offline = false;
            Reading = false;
            if (change) Raise();
        }

        // A live view over several sources. Offline when any part is.
        public static ReadStatus Combine(string name, IEnumerable<ReadStatus> parts)
        {
            List<ReadStatus> l = new List<ReadStatus>();
            if (parts != null) foreach (ReadStatus p in parts) if (p != null) l.Add(p);
            ReadStatus c = new ReadStatus(name, l);
            foreach (ReadStatus p in l) p.Changed += delegate { c.Raise(); };
            return c;
        }

        // The oldest last good read among the parts that are offline (or this one), MinValue when none.
        public DateTime OldestGoodUtc
        {
            get
            {
                if (parts == null) return LastGoodUtc;
                DateTime oldest = DateTime.MaxValue;
                foreach (ReadStatus p in parts) if (p.Offline && p.LastGoodUtc < oldest) oldest = p.LastGoodUtc;
                return oldest == DateTime.MaxValue ? DateTime.MinValue : oldest;
            }
        }

        // The names of the offline sources, each once.
        public List<string> OfflineNames()
        {
            List<string> l = new List<string>();
            if (parts == null) { if (offline) l.Add(Name); return l; }
            foreach (ReadStatus p in parts) if (p.Offline && !l.Contains(p.Name)) l.Add(p.Name);
            return l;
        }

        // True when every source that is offline is another PC (so the line says not reachable).
        public bool AllOfflineRemote()
        {
            if (parts == null) return Remote;
            bool any = false;
            foreach (ReadStatus p in parts)
            {
                if (!p.Offline) continue;
                if (!p.Remote) return false;
                any = true;
            }
            return any;
        }

        // How many sources this stands for (1 for a single one).
        public int PartCount
        {
            get { return parts == null ? 1 : parts.Count; }
        }
    }

    public static class OfflineText
    {
        public const string Retry = "Retry", Trying = "Trying again\u2026";

        // "No connection \u2013 showing what was read at 10:42", "CONTOSO-PC042 is not reachable \u2013 showing what was read at
        // 10:42", or null when online.
        public static string Line(ReadStatus s, DateTime nowUtc, TimeZoneInfo tz)
        {
            if (s == null || !s.Offline) return null;
            if (tz == null) tz = TimeZoneInfo.Local;
            List<string> names = s.OfflineNames();
            string who;
            if (s.AllOfflineRemote())
            {
                who = (names.Count == 1 && names[0].Length > 0 ? names[0] : "The PC") + " is not reachable";
            }
            else
            {
                who = "No connection";
                // Named only when some sources are still reachable: with everything down, the line says it for all.
                if (s.PartCount > 1 && names.Count < s.PartCount)
                {
                    if (names.Count == 1 && names[0].Length > 0) who += " to " + names[0];
                    else if (names.Count > 1) who += " to " + names.Count + " places";
                }
            }
            DateTime good = s.OldestGoodUtc;
            if (good <= DateTime.MinValue) return who + " \u2013 nothing has been read yet.";
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(good, DateTimeKind.Utc), tz);
            DateTime today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), tz);
            string hm = local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Date == today.Date) return who + " \u2013 showing what was read at " + hm;
            return who + " \u2013 showing what was read on " + local.ToString("d MMM", CultureInfo.InvariantCulture) + " at " + hm;
        }
    }

    // At most one automatic retry per key in a time (the network watch asks before it reads again).
    public sealed class RetryGate
    {
        readonly TimeSpan every;
        readonly Dictionary<string, DateTime> last = new Dictionary<string, DateTime>();

        public RetryGate(TimeSpan every) { this.every = every; }

        public bool Allow(string key, DateTime nowUtc)
        {
            lock (last)
            {
                DateTime t;
                if (last.TryGetValue(key ?? "", out t) && nowUtc >= t && nowUtc - t < every) return false;
                last[key ?? ""] = nowUtc;
                return true;
            }
        }
    }

    public interface INetworkEvents { event EventHandler Up; }

    // Raises Back once, a little after the network comes back.
    public sealed class NetworkWatch : IDisposable
    {
        public static NetworkWatch Shared;
        public event EventHandler Back;
        readonly INetworkEvents events;
        readonly TimeSpan debounce;
        Timer timer;
        readonly object gate = new object();
        bool disposed;

        public NetworkWatch(INetworkEvents events, TimeSpan debounce)
        {
            this.events = events;
            this.debounce = debounce;
            if (events != null) events.Up += OnUp;
        }

        void OnUp(object sender, EventArgs e)
        {
            lock (gate)
            {
                if (disposed) return;
                if (timer != null) timer.Dispose();
                timer = new Timer(Fire, null, debounce, TimeSpan.FromMilliseconds(-1));
            }
        }

        void Fire(object state)
        {
            EventHandler h;
            lock (gate) { if (disposed) return; h = Back; }
            if (h != null) { try { h(this, EventArgs.Empty); } catch (Exception) { } }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                if (timer != null) timer.Dispose();
                timer = null;
            }
            if (events != null) events.Up -= OnUp;
        }

        sealed class Never : INetworkEvents { public event EventHandler Up { add { } remove { } } }

        // The system's own events: the network became available, or an address changed while a network is there.
        sealed class Real : INetworkEvents
        {
            public event EventHandler Up;
            readonly global::System.Net.NetworkInformation.NetworkAvailabilityChangedEventHandler avail;
            readonly global::System.Net.NetworkInformation.NetworkAddressChangedEventHandler addr;

            public Real()
            {
                avail = delegate (object s, global::System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) { if (e.IsAvailable) Raise(); };
                addr = delegate (object s, EventArgs e)
                {
                    bool on = false;
                    try { on = global::System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); } catch (Exception) { }
                    if (on) Raise();
                };
                global::System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += avail;
                global::System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += addr;
            }

            void Raise()
            {
                EventHandler h = Up;
                if (h != null) { try { h(this, EventArgs.Empty); } catch (Exception) { } }
            }
        }

        public static INetworkEvents System()
        {
            try { return new Real(); }
            catch (Exception) { return new Never(); }
        }
    }

    // The places PolicyVice reads over a connection, kept for the whole run: whoever reads calls Begin, Good or Failed on
    // the status of its place. The bar of the window follows them.
    public static class Connections
    {
        // Microsoft Graph (Intune names, profiles, apps and the list of devices).
        public static readonly ReadStatus Graph = new ReadStatus("Intune");
        // The other PC that is shown, when there is one. Reset with its name when another PC is picked.
        public static readonly ReadStatus Pc = new ReadStatus("", true);
        // Both together: what the bar of the window follows by default.
        public static readonly ReadStatus Window = ReadStatus.Combine("window", new ReadStatus[] { Graph, Pc });
        // Set for a screenshot (--offline): the window is shown after a read at 10:42 that lost its connection.
        public static bool Simulate;

        // The end of a read: good when err is null, else failed with err.
        public static void Note(ReadStatus s, Exception err)
        {
            if (s == null) return;
            DateTime now = DateTime.UtcNow;
            if (err == null) s.Good(now); else s.Failed(err, now);
        }

        // A made-up status for a screenshot: read at 10:42 today, lost the connection a minute later.
        public static ReadStatus Shot()
        {
            ReadStatus s = new ReadStatus("");
            DateTime t = DateTime.Today.AddHours(10).AddMinutes(42).ToUniversalTime();
            s.Good(t);
            s.Failed(new SocketException(), t.AddMinutes(1));
            return s;
        }
    }
}
