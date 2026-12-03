namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Net;
    using System.Net.NetworkInformation;
    using System.Net.Sockets;
    using System.Security;
    using System.Text;
    using System.Threading;

    // Reading another PC over the network. Read-only. Notes behind this file: docs/research/remote.md.

    public enum RemoteProblem
    {
        None,
        BadName,
        IsThisPc,
        NameNotFound,
        NoAnswer,
        RpcBlocked,
        SmbBlocked,
        AccessDenied,
        LogonFailed,
        ServiceStopped,
        Timeout,
        Cancelled,
        ProviderMissing,
        Other
    }

    // One failure in plain words: what happened, and what to do about it.
    public sealed class RemoteIssue
    {
        public RemoteProblem Problem;
        public string Sentence;
        public string Todo;
        // True when nothing more can be read over this path, so later calls should not try again.
        public bool Fatal;
        public int HResult;

        public RemoteIssue(RemoteProblem problem, string sentence, string todo, bool fatal)
        {
            Problem = problem;
            Sentence = sentence;
            Todo = todo ?? "";
            Fatal = fatal;
        }

        public override string ToString()
        {
            return string.IsNullOrEmpty(Todo) ? Sentence : Sentence + " " + Todo;
        }
    }

    public sealed class RemoteException : Exception
    {
        public readonly RemoteIssue Issue;

        public RemoteException(RemoteIssue issue)
            : base(issue == null ? "The remote read failed." : issue.ToString())
        {
            Issue = issue;
        }
    }

    // The account to connect with when it is not the current Windows user. Kept in memory only, never saved.
    public sealed class RemoteCredentials : IDisposable
    {
        public readonly string User;
        public readonly SecureString Password;

        public RemoteCredentials(string user, SecureString password)
        {
            User = user == null ? "" : user.Trim();
            Password = password;
        }

        public static SecureString Secure(string text)
        {
            SecureString s = new SecureString();
            if (text != null) foreach (char c in text) s.AppendChar(c);
            s.MakeReadOnly();
            return s;
        }

        // CONTOSO\anna gives domain CONTOSO. anna@contoso.com and plain names have no domain part.
        public string Domain
        {
            get
            {
                int i = User.IndexOf('\\');
                return i > 0 ? User.Substring(0, i) : null;
            }
        }

        public string UserName
        {
            get
            {
                int i = User.IndexOf('\\');
                return i >= 0 ? User.Substring(i + 1) : User;
            }
        }

        public bool IsSet
        {
            get { return User.Length > 0; }
        }

        public void Dispose()
        {
            if (Password != null) Password.Dispose();
        }
    }

    // A computer name or FQDN, cleaned up. Tried as given and with the DNS suffix.
    public sealed class RemoteTarget
    {
        public string Input;
        public string Host;
        public bool IsAddress;

        // The name without the domain, in capitals: CONTOSO-PC042.contoso.com gives CONTOSO-PC042.
        public string ShortName
        {
            get
            {
                if (IsAddress) return Host;
                int i = Host.IndexOf('.');
                return (i < 0 ? Host : Host.Substring(0, i)).ToUpperInvariant();
            }
        }

        public static bool TryParse(string input, out RemoteTarget target, out RemoteIssue issue)
        {
            return TryParse(input, SafeMachineName(), out target, out issue);
        }

        static string SafeMachineName()
        {
            try { return Environment.MachineName; }
            catch (Exception) { return ""; }
        }

        public static bool TryParse(string input, string thisPc, out RemoteTarget target, out RemoteIssue issue)
        {
            target = null;
            issue = null;
            string s = input == null ? "" : input.Trim().Trim('"', '\'').Trim();
            while (s.StartsWith("\\", StringComparison.Ordinal)) s = s.Substring(1);
            s = s.TrimEnd('.');
            if (s.Length > 1 && s.EndsWith("$", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
            if (s.Length == 0)
            {
                issue = new RemoteIssue(RemoteProblem.BadName, "Type the name of the PC.", "Use the computer name, such as CONTOSO-PC042, or its full name, such as CONTOSO-PC042.contoso.com.", false);
                return false;
            }
            if (s.Length > 253)
            {
                issue = new RemoteIssue(RemoteProblem.BadName, "That name is too long.", "A computer name has at most 253 characters.", false);
                return false;
            }
            foreach (char c in s)
            {
                bool ok = char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.';
                if (!ok)
                {
                    string shown = char.IsWhiteSpace(c) ? "a space" : "\"" + c + "\"";
                    issue = new RemoteIssue(RemoteProblem.BadName, "The name has " + shown + ", which a computer name cannot have.", "Use letters, digits and hyphens only, such as CONTOSO-PC042.", false);
                    return false;
                }
            }
            if (s.IndexOf("..", StringComparison.Ordinal) >= 0 || s.StartsWith(".", StringComparison.Ordinal))
            {
                issue = new RemoteIssue(RemoteProblem.BadName, "The name is not a valid computer name.", "Use the computer name, such as CONTOSO-PC042, or its full name, such as CONTOSO-PC042.contoso.com.", false);
                return false;
            }
            foreach (string label in s.Split('.'))
            {
                if (label.Length > 63 || label.StartsWith("-", StringComparison.Ordinal) || label.EndsWith("-", StringComparison.Ordinal))
                {
                    issue = new RemoteIssue(RemoteProblem.BadName, "The name is not a valid computer name.", "A name part has at most 63 characters and does not start or end with a hyphen.", false);
                    return false;
                }
            }
            IPAddress ip;
            bool isIp = IPAddress.TryParse(s, out ip) && s.Split('.').Length == 4;
            if (s.Equals("localhost", StringComparison.OrdinalIgnoreCase) || s.StartsWith("127.", StringComparison.Ordinal)
                || (!string.IsNullOrEmpty(thisPc) && IsSameName(s, thisPc)))
            {
                issue = new RemoteIssue(RemoteProblem.IsThisPc, "That is this PC.", "Close this dialog and use the normal view of this PC, which reads more than the network read.", false);
                return false;
            }
            RemoteTarget t = new RemoteTarget();
            t.Input = input;
            t.Host = s;
            t.IsAddress = isIp;
            target = t;
            return true;
        }

        static bool IsSameName(string host, string thisPc)
        {
            if (string.Equals(host, thisPc, StringComparison.OrdinalIgnoreCase)) return true;
            int i = host.IndexOf('.');
            return i > 0 && string.Equals(host.Substring(0, i), thisPc, StringComparison.OrdinalIgnoreCase);
        }

        // The names to look up: as given, then with the DNS suffix when the name has no dot.
        public List<string> Candidates(string dnsSuffix)
        {
            List<string> l = new List<string>();
            l.Add(Host);
            string suffix = dnsSuffix == null ? "" : dnsSuffix.Trim().Trim('.');
            if (!IsAddress && Host.IndexOf('.') < 0 && suffix.Length > 0) l.Add(Host + "." + suffix);
            return l;
        }

        // The DNS suffix of this PC, such as contoso.com. Empty when it has none.
        public static string DefaultSuffix()
        {
            try { return IPGlobalProperties.GetIPGlobalProperties().DomainName ?? ""; }
            catch (Exception) { return ""; }
        }
    }

    // ---- Network checks, before any Windows call ----

    public interface INetProbe
    {
        // The addresses of the name, or an empty array when DNS does not know it.
        string[] Resolve(string host);
        bool TcpOpen(string address, int port, int timeoutMs);
        bool Ping(string address, int timeoutMs);
    }

    public sealed class LiveNetProbe : INetProbe
    {
        public string[] Resolve(string host)
        {
            string[] result = new string[0];
            Exception err;
            Guard.Run(delegate
            {
                try
                {
                    IPAddress[] all = Dns.GetHostAddresses(host);
                    List<string> l = new List<string>();
                    foreach (IPAddress a in all)
                        if (a.AddressFamily == AddressFamily.InterNetwork) l.Add(a.ToString());
                    foreach (IPAddress a in all)
                        if (a.AddressFamily == AddressFamily.InterNetworkV6) l.Add(a.ToString());
                    result = l.ToArray();
                }
                catch (SocketException) { result = new string[0]; }
            }, TimeSpan.FromSeconds(10), out err);
            return result;
        }

        public bool TcpOpen(string address, int port, int timeoutMs)
        {
            try
            {
                using (TcpClient c = new TcpClient(address.IndexOf(':') >= 0 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork))
                {
                    IAsyncResult r = c.BeginConnect(address, port, null, null);
                    if (!r.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    c.EndConnect(r);
                    return c.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        public bool Ping(string address, int timeoutMs)
        {
            try
            {
                using (Ping p = new Ping())
                {
                    PingReply r = p.Send(address, timeoutMs);
                    return r != null && r.Status == IPStatus.Success;
                }
            }
            catch (Exception) { return false; }
        }
    }

    public sealed class PreflightResult
    {
        // The name that DNS knew. This is the name to connect with, so Kerberos can use it.
        public string Host;
        public string Address;
        public bool Resolved;
        // TCP 135, the RPC endpoint mapper: WMI, Group Policy results and the event log need it.
        public bool Rpc;
        // TCP 445, file sharing: the Remote Registry service, and the C$ share for Intune logs.
        public bool Smb;
        public bool Ping;
        public List<string> Tried = new List<string>();
        // Null when the PC answers on RPC.
        public RemoteIssue Issue;

        public bool Ok
        {
            get { return Issue == null; }
        }

        // True when the registry could still be read through the Remote Registry service.
        public bool CanTryRemoteRegistry
        {
            get { return Smb; }
        }
    }

    public static class RemotePreflight
    {
        public const int PortRpc = 135;
        public const int PortSmb = 445;

        public static PreflightResult Run(RemoteTarget t, string dnsSuffix, INetProbe net, CancellationToken ct)
        {
            PreflightResult r = new PreflightResult();
            string pc = t.ShortName;
            foreach (string name in t.Candidates(dnsSuffix))
            {
                ct.ThrowIfCancellationRequested();
                r.Tried.Add(name);
                string[] addr = t.IsAddress ? new string[] { name } : net.Resolve(name);
                if (addr != null && addr.Length > 0)
                {
                    r.Resolved = true;
                    r.Host = name;
                    r.Address = addr[0];
                    break;
                }
            }
            if (!r.Resolved)
            {
                r.Issue = new RemoteIssue(RemoteProblem.NameNotFound,
                    "The name " + t.Host + " was not found" + (r.Tried.Count > 1 ? " (tried " + string.Join(" and ", r.Tried.ToArray()) + ")" : "") + ".",
                    "Check the spelling, and that this PC is on the company network or VPN. A device name in Intune can differ from its DNS name, so try the full name with the domain.", true);
                r.Issue.HResult = unchecked((int)0x80070035);
                return r;
            }
            ct.ThrowIfCancellationRequested();
            r.Rpc = net.TcpOpen(r.Address, PortRpc, 3000);
            ct.ThrowIfCancellationRequested();
            r.Smb = net.TcpOpen(r.Address, PortSmb, 3000);
            if (r.Rpc) return r;
            ct.ThrowIfCancellationRequested();
            r.Ping = net.Ping(r.Address, 1500);
            if (r.Smb)
            {
                r.Issue = new RemoteIssue(RemoteProblem.RpcBlocked,
                    pc + " answers on file sharing (port 445) but not on RPC (port 135).",
                    "Windows Management Instrumentation, Group Policy results and the event log need port 135 and the dynamic RPC ports. Ask for the firewall rules \"Windows Management Instrumentation (WMI-In)\" and \"Remote Event Log Management\" to be allowed from your network. The Remote Registry service can still be tried.", true);
            }
            else if (r.Ping)
            {
                r.Issue = new RemoteIssue(RemoteProblem.RpcBlocked,
                    pc + " answers ping, but ports 135 and 445 do not answer.",
                    "Its Windows Firewall or a network firewall blocks remote administration. Allow \"Windows Management Instrumentation (WMI-In)\" and \"Remote Event Log Management\" from your network, or connect from a PC that is allowed.", true);
            }
            else
            {
                r.Issue = new RemoteIssue(RemoteProblem.NoAnswer,
                    pc + " does not answer (" + r.Address + ").",
                    "The PC may be off, asleep or away from the network, you may be off the VPN, or the name may point to an old address. Check that the PC is on and try again.", true);
            }
            return r;
        }
    }

    // ---- Error text ----

    public static class RemoteErrors
    {
        // What to do for each part. Names of the firewall rules are the ones on Windows 10 and 11.
        public static string FirewallHint(string what)
        {
            if (what == "Events") return "Check that its firewall allows \"Remote Event Log Management\" from your network.";
            if (what == "Registry (Remote Registry)") return "Check that its firewall allows \"File and Printer Sharing (SMB-In)\" and that the Remote Registry service is running.";
            return "Check that the PC is on and reachable, and that its firewall allows \"Windows Management Instrumentation (WMI-In)\" from your network.";
        }

        public static RemoteIssue Explain(Exception ex, string what, string pc)
        {
            if (ex == null) return new RemoteIssue(RemoteProblem.Other, what + " could not be read from " + pc + ".", "", false);
            if (ex is OperationCanceledException) return new RemoteIssue(RemoteProblem.Cancelled, "The read was cancelled.", "", true);
            if (ex is TimeoutException) return Make(RemoteProblem.Timeout, what, pc, 0, ex.Message);
            RemoteException re = ex as RemoteException;
            if (re != null && re.Issue != null) return re.Issue;
            int depth = 0;
            for (Exception e = ex; e != null && depth < 6; e = e.InnerException, depth++)
            {
                int hr = HResultOf(e);
                RemoteIssue i = FromHResult(hr, what, pc);
                if (i != null) return i;
                if (e is UnauthorizedAccessException || e is SecurityException) return Make(RemoteProblem.AccessDenied, what, pc, unchecked((int)0x80070005), e.Message);
                SocketException se = e as SocketException;
                if (se != null) return se.SocketErrorCode == SocketError.HostNotFound || se.SocketErrorCode == SocketError.NoData
                    ? Make(RemoteProblem.NameNotFound, what, pc, 0, e.Message)
                    : Make(RemoteProblem.NoAnswer, what, pc, 0, e.Message);
            }
            string m = ex.Message == null ? "" : ex.Message.Trim();
            // Text is in the language of Windows, so this is only a last resort for the codes above.
            if (m.IndexOf("RPC server is unavailable", StringComparison.OrdinalIgnoreCase) >= 0) return Make(RemoteProblem.RpcBlocked, what, pc, unchecked((int)0x800706BA), m);
            if (m.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0) return Make(RemoteProblem.AccessDenied, what, pc, unchecked((int)0x80070005), m);
            if (m.IndexOf("network path was not found", StringComparison.OrdinalIgnoreCase) >= 0) return Make(RemoteProblem.SmbBlocked, what, pc, unchecked((int)0x80070035), m);
            return new RemoteIssue(RemoteProblem.Other, what + " could not be read from " + pc + ": " + (m.Length == 0 ? ex.GetType().Name : m), "", false);
        }

        static int HResultOf(Exception e)
        {
            System.Management.ManagementException me = e as System.Management.ManagementException;
            if (me != null && (int)me.ErrorCode != 0) return (int)me.ErrorCode;
            System.ComponentModel.Win32Exception w = e as System.ComponentModel.Win32Exception;
            if (w != null && w.NativeErrorCode != 0) return unchecked((int)(0x80070000u | (uint)(w.NativeErrorCode & 0xFFFF)));
            return e.HResult;
        }

        // Windows error numbers (0x80070000 plus the Win32 code) and WMI codes (0x8004xxxx). Null when the code is not known.
        public static RemoteIssue FromHResult(int hr, string what, string pc)
        {
            uint u = unchecked((uint)hr);
            switch (u)
            {
                case 0x800706BA: // RPC_S_SERVER_UNAVAILABLE
                case 0x800706BE: // RPC_S_CALL_FAILED
                case 0x800706BF: // RPC_S_CALL_FAILED_DNE
                case 0x80010108: // RPC_E_DISCONNECTED
                case 0x800706BB: // RPC_S_SERVER_TOO_BUSY
                case 0x80041015: // WBEM_E_TRANSPORT_FAILURE
                    return Make(RemoteProblem.RpcBlocked, what, pc, hr, null);
                case 0x80070005: // E_ACCESSDENIED
                case 0x80041003: // WBEM_E_ACCESS_DENIED
                case 0x80070522: // ERROR_PRIVILEGE_NOT_HELD
                    return Make(RemoteProblem.AccessDenied, what, pc, hr, null);
                case 0x8007052E: // ERROR_LOGON_FAILURE
                case 0x80070569: // ERROR_LOGON_TYPE_NOT_GRANTED
                case 0x8007052F: // ERROR_ACCOUNT_RESTRICTION
                case 0x80070775: // ERROR_ACCOUNT_LOCKED_OUT
                case 0x80070533: // ERROR_ACCOUNT_DISABLED
                case 0x80090322: // SEC_E_WRONG_PRINCIPAL
                case 0x80070721: // RPC_NT_... security package specific error
                case 0x800704C3: // ERROR_SESSION_CREDENTIAL_CONFLICT
                    return Make(RemoteProblem.LogonFailed, what, pc, hr, null);
                case 0x80070035: // ERROR_BAD_NETPATH
                case 0x80070033: // ERROR_REM_NOT_LIST
                case 0x80070040: // ERROR_NETNAME_DELETED
                case 0x80070034: // ERROR_DUP_NAME
                    return Make(RemoteProblem.SmbBlocked, what, pc, hr, null);
                case 0x80070422: // ERROR_SERVICE_DISABLED
                case 0x8007041B: // ERROR_DEPENDENT_SERVICES_RUNNING
                case 0x80070426: // ERROR_SERVICE_NOT_ACTIVE
                case 0x80070424: // ERROR_SERVICE_DOES_NOT_EXIST
                    return Make(RemoteProblem.ServiceStopped, what, pc, hr, null);
                case 0x80041013: // WBEM_E_PROVIDER_LOAD_FAILURE
                case 0x8004100E: // WBEM_E_INVALID_NAMESPACE
                case 0x80041010: // WBEM_E_INVALID_CLASS
                case 0x80041011: // WBEM_E_PROVIDER_NOT_FOUND
                    return Make(RemoteProblem.ProviderMissing, what, pc, hr, null);
                case 0x80043001: // WBEM_E_TIMED_OUT style (ManagementStatus.Timedout)
                case 0x80041032: // WBEM_E_CALL_CANCELLED
                case 0x800705B4: // ERROR_TIMEOUT
                    return Make(RemoteProblem.Timeout, what, pc, hr, null);
            }
            return null;
        }

        static RemoteIssue Make(RemoteProblem p, string what, string pc, int hr, string raw)
        {
            string code = hr == 0 ? "" : " (error 0x" + unchecked((uint)hr).ToString("X8", CultureInfo.InvariantCulture) + ")";
            RemoteIssue i;
            switch (p)
            {
                case RemoteProblem.RpcBlocked:
                    i = new RemoteIssue(p, what + " on " + pc + " did not answer: the RPC server is unavailable" + code + ".", "The PC may be off or away from the network, its Windows Management Instrumentation service may be stopped, or a firewall blocks RPC. " + FirewallHint(what), true);
                    break;
                case RemoteProblem.AccessDenied:
                    i = new RemoteIssue(p, "Access was denied on " + pc + " while reading " + what.ToLowerInvariant() + code + ".",
                        "Use an account that is in the local Administrators group of that PC (for example a domain admin or a helpdesk group). A local account on that PC does not work over the network unless remote UAC filtering is relaxed. Choose \"Use another account\" if your own account is not an administrator there.", true);
                    break;
                case RemoteProblem.LogonFailed:
                    i = new RemoteIssue(p, "Windows could not sign in to " + pc + code + ".",
                        "Check the user name and password. If you typed an IP address or an alias, use the full computer name instead, so Kerberos can check the PC's identity. If Windows already has a connection to this PC with other credentials, close it with: net use \\\\" + pc + "\\IPC$ /delete", true);
                    break;
                case RemoteProblem.SmbBlocked:
                    i = new RemoteIssue(p, "The network path to " + pc + " was not found" + code + ".",
                        "File sharing (port 445) may be blocked, or the Remote Registry service on that PC is stopped or disabled. " + FirewallHint("Registry (Remote Registry)"), true);
                    break;
                case RemoteProblem.ServiceStopped:
                    i = new RemoteIssue(p, "A Windows service that " + what.ToLowerInvariant() + " needs is stopped or disabled on " + pc + code + ".",
                        "The Remote Registry service is off by default on Windows 10 and 11. PolicyVice reads the registry through WMI without it, so this only affects the faster path.", true);
                    break;
                case RemoteProblem.ProviderMissing:
                    i = new RemoteIssue(p, what + " is not available on " + pc + code + ".", "The WMI part that PolicyVice needs is missing or damaged on that PC (for example Group Policy has not created its results yet).", false);
                    break;
                case RemoteProblem.Timeout:
                    i = new RemoteIssue(p, pc + " did not answer in time while reading " + what.ToLowerInvariant() + code + ".", "The network may be slow, for example over VPN. Try again, or read from a PC closer to it.", true);
                    break;
                case RemoteProblem.NameNotFound:
                    i = new RemoteIssue(p, "The name " + pc + " was not found.", "Check the spelling and try the full name with the domain.", true);
                    break;
                case RemoteProblem.NoAnswer:
                    i = new RemoteIssue(p, pc + " does not answer.", "The PC may be off, asleep or away from the network, or you may be off the VPN.", true);
                    break;
                default:
                    i = new RemoteIssue(RemoteProblem.Other, what + " could not be read from " + pc + (string.IsNullOrEmpty(raw) ? "" : ": " + raw.Trim()), "", false);
                    break;
            }
            i.HResult = hr;
            return i;
        }

        // StdRegProv and Win32_Service return codes. Not an error: 2 and 3 mean the key or value is not there.
        public static bool IsMissing(uint code)
        {
            return code == 2 || code == 3;
        }

        public static bool IsAccessDenied(uint code)
        {
            return code == 5;
        }

        // The return values of Win32_Service.StartService, StopService and ChangeStartMode (documented).
        public static string ServiceCode(uint code)
        {
            switch (code)
            {
                case 0: return "The request was accepted.";
                case 1: return "The request is not supported.";
                case 2: return "Access was denied: the account is not an administrator on that PC.";
                case 3: return "The service cannot be stopped because other running services depend on it.";
                case 4: return "The service did not accept the request.";
                case 5: return "The service cannot accept the request in its current state.";
                case 6: return "The service has not been started.";
                case 7: return "The service did not respond in time.";
                case 8: return "The service failed to start for an unknown reason.";
                case 10: return "The service is already running.";
                case 14: return "The service is disabled.";
                case 15: return "The service could not log on.";
                case 16: return "The service is being removed.";
                case 22: return "The account the service runs under is not valid.";
                default: return "The service returned error " + code.ToString(CultureInfo.InvariantCulture) + ".";
            }
        }
    }

    // ---- Progress ----

    public sealed class RemoteProgress
    {
        public string Step;
        public int Percent;
        public string Detail;

        public override string ToString()
        {
            return Step + " " + Percent.ToString(CultureInfo.InvariantCulture) + " %";
        }
    }

    public delegate void RemoteProgressHandler(RemoteProgress p);

    public static class RemoteSteps
    {
        public const string Network = "Network";
        public const string Connecting = "Connecting";
        public const string Registry = "Registry";
        public const string GroupPolicy = "Group Policy";
        public const string Events = "Events";
        public const string IntuneLogs = "Intune logs";
        public const string Facts = "Device facts";
        public const string Done = "Done";

        // The steps in the order they are reported, with the least percent each one starts at.
        public static readonly string[] Order = { Network, Connecting, Registry, GroupPolicy, Events, IntuneLogs, Facts, Done };

        // The registry has no known size. This curve passes 50 % at "expected" calls and stays under 100 %.
        public static int RegistryPercent(int calls, int expected)
        {
            if (calls <= 0) return 0;
            if (expected < 1) expected = 1;
            double f = (double)calls / (calls + expected);
            return (int)Math.Min(99, Math.Round(f * 100));
        }
    }

    // Reports a step and a percent that never goes down, and not more often than needed. Safe to call from any thread.
    public sealed class ProgressReporter
    {
        readonly RemoteProgressHandler handler;
        readonly object gate = new object();
        int percent;
        int lastSent = -1;
        string lastStep;
        long lastTick;

        // The least time between two reports of a moving percent. A change of step is always reported.
        public int MinIntervalMs = 200;

        public ProgressReporter(RemoteProgressHandler handler)
        {
            this.handler = handler;
        }

        public int Percent
        {
            get { lock (gate) { return percent; } }
        }

        // The overall percent range of each step: where it starts and where it ends.
        public static void Range(string step, out int from, out int to)
        {
            switch (step)
            {
                case RemoteSteps.Network: from = 0; to = 5; break;
                case RemoteSteps.Connecting: from = 5; to = 12; break;
                case RemoteSteps.Registry: from = 12; to = 80; break;
                case RemoteSteps.GroupPolicy: from = 12; to = 80; break;
                case RemoteSteps.Events: from = 82; to = 90; break;
                case RemoteSteps.IntuneLogs: from = 90; to = 96; break;
                case RemoteSteps.Facts: from = 96; to = 99; break;
                default: from = 100; to = 100; break;
            }
        }

        // inner is 0 to 100 within the step.
        public void Report(string stepName, int inner, string detail)
        {
            int from, to;
            Range(stepName, out from, out to);
            int p = from + (to - from) * Math.Max(0, Math.Min(100, inner)) / 100;
            Send(stepName, p, detail, false);
        }

        public void Done()
        {
            Send(RemoteSteps.Done, 100, null, true);
        }

        void Send(string stepName, int p, string detail, bool force)
        {
            RemoteProgress msg;
            lock (gate)
            {
                if (p > percent) percent = p;
                long now = Environment.TickCount;
                bool stepChanged = stepName != lastStep;
                bool moved = percent != lastSent;
                bool due = MinIntervalMs <= 0 || now - lastTick >= MinIntervalMs || now < lastTick;
                if (!force && !stepChanged && !(moved && due)) return;
                lastSent = percent;
                lastStep = stepName;
                lastTick = now;
                msg = new RemoteProgress();
                msg.Step = stepName;
                msg.Percent = percent;
                msg.Detail = detail;
            }
            if (handler != null)
            {
                try { handler(msg); }
                catch (Exception) { }
            }
        }
    }

    // ---- Paths on the other PC ----

    public static class RemotePaths
    {
        // C:\ProgramData\x on CONTOSO-PC042 is \\CONTOSO-PC042\C$\ProgramData\x. Null for a path that is not on a drive letter.
        public static string AdminShare(string host, string localPath)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(localPath) || localPath.Length < 3) return null;
            char d = localPath[0];
            if (!((d >= 'A' && d <= 'Z') || (d >= 'a' && d <= 'z')) || localPath[1] != ':' || localPath[2] != '\\') return null;
            return @"\\" + host + @"\" + char.ToUpperInvariant(d) + "$" + localPath.Substring(2);
        }

        // The Intune Management Extension log folder on the other PC, from its registry (ProgramData can be moved).
        public static string ImeLogFolder(IRegSource reg, string host)
        {
            string root = null;
            try
            {
                RegValue sysRoot = reg.Get(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "SystemRoot");
                RegValue pd = reg.Get(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList", "ProgramData");
                string drive = sysRoot != null && sysRoot.Data != null && sysRoot.Data.Length >= 2 && sysRoot.Data[1] == ':' ? sysRoot.Data.Substring(0, 2) : "C:";
                root = pd != null && !string.IsNullOrEmpty(pd.Data)
                    ? pd.Data.Replace("%SystemDrive%", drive).Replace("%systemdrive%", drive)
                    : drive + @"\ProgramData";
            }
            catch (Exception) { root = @"C:\ProgramData"; }
            return AdminShare(host, root.TrimEnd('\\') + @"\Microsoft\IntuneManagementExtension\Logs");
        }
    }

    // ---- What PolicyVice reads from the other PC, in words (shown in the snapshot) ----

    public static class RemoteFacts
    {
        // Same text as the local one: "Windows 11 Enterprise 25H2 (26200.7171)".
        public static string OsVersion(IRegSource reg)
        {
            const string cv = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            RegValue p = reg.Get(cv, "ProductName");
            RegValue d = reg.Get(cv, "DisplayVersion");
            RegValue b = reg.Get(cv, "CurrentBuild");
            RegValue u = reg.Get(cv, "UBR");
            string name = p == null ? "" : p.Data ?? "";
            string build = b == null ? "" : b.Data ?? "";
            int n;
            if (int.TryParse(build, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 22000) name = name.Replace("Windows 10", "Windows 11");
            string text = (name + " " + (d == null ? "" : d.Data)).Trim();
            if (text.Length == 0) return null;
            return text + " (" + build + (u != null && !string.IsNullOrEmpty(u.Data) ? "." + u.Data : "") + ")";
        }

        public static bool IsRemote(Snapshot s)
        {
            return s != null && s.Device != null && s.Device.Get(RemoteCollector.LabelRead) != null;
        }

        // "Registry through WMI, Group Policy through WMI, events through Remote Event Log Management", or null for a local snapshot.
        public static string HowRead(Snapshot s)
        {
            return IsRemote(s) ? s.Device.Get(RemoteCollector.LabelRead) : null;
        }
    }
}
