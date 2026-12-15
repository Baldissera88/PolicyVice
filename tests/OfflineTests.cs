namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Net;
    using System.Net.Sockets;

    // The lost connection logic: what counts as a lost connection, the line the bar shows, the gate and the network watch.
    public static class OfflineTests
    {
        public static void Run()
        {
            Loss();
            Status();
            Line();
            Gate();
            Watch();
        }

        static Exception Wrap(Exception inner)
        {
            return new InvalidOperationException("outer", inner);
        }

        static void Loss()
        {
            T.Check(ConnectionLoss.Is(new SocketException()), "offline: a socket error is a lost connection");
            T.Check(ConnectionLoss.Is(new TimeoutException()), "offline: a timeout is a lost connection");
            T.Check(ConnectionLoss.Is(Wrap(new SocketException())), "offline: a socket error inside another exception is found");
            T.Check(ConnectionLoss.Is(new GraphException("Could not reach graph.microsoft.com. Check the network and try again.")), "offline: Graph's 'Could not reach' is a lost connection");
            T.Check(!ConnectionLoss.Is(new GraphException("Could not reach graph.microsoft.com: the certificate is not trusted.")), "offline: a certificate problem is not");
            T.Check(!ConnectionLoss.Is(new GraphException("Forbidden", 403, null)), "offline: an answer with a status is not");
            T.Check(!ConnectionLoss.Is(new UnauthorizedAccessException()), "offline: access denied is not");
            T.Check(!ConnectionLoss.Is(new System.Security.Authentication.AuthenticationException("x", new SocketException())), "offline: a failed TLS sign-in is not, even with a socket error inside");
            T.Check(!ConnectionLoss.Is(new InvalidOperationException("nothing to do with the network")), "offline: any other exception is not");
            T.Check(!ConnectionLoss.Is(null), "offline: no exception is not");
            T.Check(ConnectionLoss.Is(new WebException("x", WebExceptionStatus.NameResolutionFailure)), "offline: a name that cannot be resolved is");
            T.Check(!ConnectionLoss.Is(new WebException("x", WebExceptionStatus.ProtocolError)), "offline: an HTTP error answer is not");
            T.Check(ConnectionLoss.Is(new System.Runtime.InteropServices.COMException("rpc", unchecked((int)0x800706BA))), "offline: RPC server unavailable is");
            RemoteException noAnswer = new RemoteException(new RemoteIssue(RemoteProblem.NoAnswer, "The PC did not answer.", "Is it on?", false));
            RemoteException denied = new RemoteException(new RemoteIssue(RemoteProblem.AccessDenied, "Access denied.", "Use an administrator.", true));
            T.Check(ConnectionLoss.IsRemote(noAnswer) && ConnectionLoss.IsRemote(new RemoteException(new RemoteIssue(RemoteProblem.RpcBlocked, "x", "y", true))), "offline: another PC that does not answer is not reachable");
            T.Check(!ConnectionLoss.IsRemote(denied), "offline: another PC that refuses the account is reachable");
            T.Check(!ConnectionLoss.Is(noAnswer), "offline: and a PC that does not answer is not a lost connection of this one");
        }

        static void Status()
        {
            DateTime t = new DateTime(2026, 12, 1, 10, 42, 0, DateTimeKind.Utc);
            ReadStatus s = new ReadStatus("Intune");
            int raised = 0;
            s.Changed += delegate { raised++; };
            T.Check(!s.Offline && s.OldestGoodUtc == DateTime.MinValue, "status: new, online, nothing read");
            s.Begin();
            T.Check(s.Reading && raised == 1, "status: Begin shows it reads and tells");
            s.Begin();
            T.Equal(1, raised, "status: a second Begin tells nothing");
            s.Good(t);
            T.Check(!s.Offline && !s.Reading && s.LastGoodUtc == t && raised == 2, "status: a good read");
            s.Failed(new SocketException(), t.AddMinutes(1));
            T.Check(s.Offline && s.LastGoodUtc == t && raised == 3, "status: a lost connection keeps the time of the last good read");
            s.Failed(new SocketException(), t.AddMinutes(2));
            T.Equal(3, raised, "status: the same state again tells nothing");
            s.Failed(new UnauthorizedAccessException(), t.AddMinutes(3));
            T.Check(!s.Offline && raised == 4, "status: another kind of failure is not offline");
            s.Failed(new SocketException(), t.AddMinutes(4));
            s.Good(t.AddMinutes(5));
            T.Check(!s.Offline, "status: a good read ends it");
            ReadStatus pc = new ReadStatus("CONTOSO-PC042", true);
            pc.Failed(new RemoteException(new RemoteIssue(RemoteProblem.NoAnswer, "x", "y", false)), t);
            T.Check(pc.Offline, "status: a PC that does not answer is offline");
            pc.Reset("CONTOSO-PC043");
            T.Check(!pc.Offline && pc.Name == "CONTOSO-PC043" && pc.LastGoodUtc == DateTime.MinValue, "status: another PC starts clean");
            ReadStatus a = new ReadStatus("Intune"), b = new ReadStatus("Devices");
            ReadStatus both = ReadStatus.Combine("window", new ReadStatus[] { a, b });
            int seen = 0;
            both.Changed += delegate { seen++; };
            a.Good(t);
            b.Good(t.AddMinutes(10));
            b.Failed(new SocketException(), t.AddMinutes(11));
            T.Check(both.Offline && both.PartCount == 2 && seen >= 1 && both.OldestGoodUtc == t.AddMinutes(10), "status: combined is offline when a part is, and tells for each part");
            T.Check(both.OfflineNames().Count == 1 && both.OfflineNames()[0] == "Devices", "status: and names the part that is offline");
        }

        static void Line()
        {
            DateTime t = new DateTime(2026, 12, 1, 10, 42, 0, DateTimeKind.Utc);
            DateTime now = t.AddMinutes(5);
            TimeZoneInfo utc = TimeZoneInfo.Utc;
            ReadStatus s = new ReadStatus("Intune");
            T.Check(OfflineText.Line(s, now, utc) == null && OfflineText.Line(null, now, utc) == null, "line: online shows nothing");
            s.Good(t);
            s.Failed(new SocketException(), t.AddMinutes(1));
            T.Equal("No connection – showing what was read at 10:42", OfflineText.Line(s, now, utc), "line: the time of the last good read");
            T.Equal("No connection – showing what was read on 1 Dec at 10:42", OfflineText.Line(s, t.AddDays(1), utc), "line: another day names the day");
            ReadStatus none = new ReadStatus("Intune");
            none.Failed(new SocketException(), t);
            T.Equal("No connection – nothing has been read yet.", OfflineText.Line(none, now, utc), "line: nothing was ever read");
            ReadStatus a = new ReadStatus("Intune"), b = new ReadStatus("Devices"), c = new ReadStatus("Apps");
            a.Good(t); b.Good(t); c.Good(t);
            ReadStatus all = ReadStatus.Combine("w", new ReadStatus[] { a, b, c });
            b.Failed(new SocketException(), t);
            T.Check(OfflineText.Line(all, now, utc).StartsWith("No connection to Devices –", StringComparison.Ordinal), "line: one place offline among reachable ones is named");
            c.Failed(new SocketException(), t);
            T.Check(OfflineText.Line(all, now, utc).StartsWith("No connection to 2 places –", StringComparison.Ordinal), "line: several are counted");
            a.Failed(new SocketException(), t);
            T.Check(OfflineText.Line(all, now, utc).StartsWith("No connection –", StringComparison.Ordinal), "line: everything down is said once");
            ReadStatus pc = new ReadStatus("CONTOSO-PC042", true);
            pc.Good(t);
            pc.Failed(new RemoteException(new RemoteIssue(RemoteProblem.Timeout, "x", "y", false)), t.AddMinutes(1));
            T.Equal("CONTOSO-PC042 is not reachable – showing what was read at 10:42", OfflineText.Line(pc, now, utc), "line: a PC that does not answer is not reachable, not a lost connection");
            ReadStatus graph = new ReadStatus("Intune");
            graph.Good(t);
            ReadStatus mix = ReadStatus.Combine("w", new ReadStatus[] { graph, pc });
            T.Check(OfflineText.Line(mix, now, utc).StartsWith("CONTOSO-PC042 is not reachable", StringComparison.Ordinal), "line: a window with Intune up and the PC down says the PC");
            graph.Failed(new SocketException(), t.AddMinutes(2));
            T.Check(OfflineText.Line(mix, now, utc).StartsWith("No connection", StringComparison.Ordinal), "line: a lost connection of this PC wins over the PC");
            T.Check(Connections.Window.PartCount == 2 && !Connections.Window.Offline, "line: the window follows Intune and the PC, online at start");
            T.Check(OfflineText.Retry == "Retry" && OfflineText.Trying.Length > 0, "line: the words of the Retry button");
        }

        static void Gate()
        {
            RetryGate g = new RetryGate(TimeSpan.FromSeconds(10));
            DateTime t = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
            T.Check(g.Allow("window", t), "gate: the first retry goes");
            T.Check(!g.Allow("window", t.AddSeconds(9)), "gate: a second one within 10 seconds does not");
            T.Check(g.Allow("window", t.AddSeconds(10)), "gate: after 10 seconds it does");
            T.Check(g.Allow("other", t.AddSeconds(10)), "gate: each place has its own");
            T.Check(g.Allow("window", t.AddSeconds(5)), "gate: a clock that went back does not block for ever");
        }

        sealed class Net : INetworkEvents
        {
            public event EventHandler Up;
            public void Raise() { if (Up != null) Up(this, EventArgs.Empty); }
        }

        static void Watch()
        {
            Net net = new Net();
            int back = 0;
            using (NetworkWatch w = new NetworkWatch(net, TimeSpan.FromMilliseconds(60)))
            {
                w.Back += delegate { back++; };
                net.Raise();
                net.Raise();
                net.Raise();
                System.Threading.Thread.Sleep(400);
                T.Equal(1, back, "watch: three signs that the network is back make one read, a little later");
                net.Raise();
                System.Threading.Thread.Sleep(400);
                T.Equal(2, back, "watch: and the next time again");
            }
            net.Raise();
            System.Threading.Thread.Sleep(150);
            T.Equal(2, back, "watch: a disposed watch is quiet");
        }
    }
}
