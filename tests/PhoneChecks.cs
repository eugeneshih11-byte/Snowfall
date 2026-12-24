using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using static LinkChecks;

internal static class PhoneChecks
{
    static byte[] PhonePacket(uint send, uint receipt, Flight shot)
    {
        byte[] data = new byte[64];
        using (var w = new BinaryWriter(new MemoryStream(data)))
        {
            w.Write(17);
            w.Write(51);
            w.Write(send);
            w.Write(receipt);
            shot.Write(w);
        }
        return data;
    }

    static byte[] PhoneRequest(
        Uri url,
        byte[] packet,
        string token,
        bool ok = true,
        bool offer = false,
        int errorStatus = 403
    )
    {
        using (var connection = new TcpClient())
        {
            connection.Connect(IPAddress.Loopback, url.Port);
            connection.ReceiveTimeout = 3500;
            var stream = connection.GetStream();
            var head =
                (
                    packet == null ? "GET /"
                    : offer ? "POST /motion"
                    : "POST /snow"
                )
                + " HTTP/1.1\r\nHost: "
                + url.Authority
                + "\r\nOrigin: http://"
                + url.Authority
                + "\r\nX-Snowfall: "
                + token
                + "\r\nContent-Length: "
                + (packet == null ? 0 : packet.Length)
                + "\r\n\r\n";
            var raw = Encoding.ASCII.GetBytes(head);
            stream.Write(raw, 0, raw.Length);
            if (packet != null)
                stream.Write(packet, 0, packet.Length);
            var data = new MemoryStream();
            stream.CopyTo(data);
            string output = Encoding.ASCII.GetString(data.ToArray());
            RequireLink(
                output.StartsWith(ok ? "HTTP/1.1 200" : "HTTP/1.1 " + errorStatus),
                "phone HTTP status"
            );
            int offset = output.IndexOf("\r\n\r\n") + 4;
            var body = new byte[data.Length - offset];
            Array.Copy(data.ToArray(), offset, body, 0, body.Length);
            return body;
        }
    }

    internal static void VerifyMotionFailure(string expected)
    {
        using (var phone = new PhoneLink())
        {
            phone.StartLoopback();
            phone.Tick(true, 1);
            var url = new Uri(phone.Url);
            var token = url.Fragment.Substring(1);
            var hello = PhonePacket(0, 0, new Flight());
            PhoneRequest(url, hello, token);
            var denied = PhoneRequest(url, hello, "invalid", false, true);
            RequireLink(denied.Length == 0, "unauthorized offer error detail");
            string code = Encoding.ASCII.GetString(
                PhoneRequest(url, hello, token, false, true, 503)
            );
            RequireLink(
                code == expected
                    && phone.MotionError == MotionLink.Describe(expected)
                    && !String.IsNullOrEmpty(phone.MotionError),
                "motion error " + code + " expected " + expected
            );
            RequireLink(
                PhoneRequest(url, hello, token).Length == 64
                    && phone.Connected
                    && !phone.MotionChannel,
                "fallback touch channel"
            );
            Console.WriteLine("PASS motion {0}, restricted diagnostics and touch fallback", code);
        }
    }

    static void VerifyPhoneRecovery()
    {
        using (var phone = new PhoneLink())
        {
            phone.StartLoopback();
            var url = new Uri(phone.Url);
            var shortClient = new TcpClient();
            shortClient.Connect(IPAddress.Loopback, url.Port);
            shortClient.GetStream().WriteByte(71);
            shortClient.Close();
            RequireLink(PhoneRequest(url, null, "").Length > 100 && phone.Running, "early close");
            phone.StartLoopback();
            url = new Uri(phone.Url);
            RequireLink(
                PhoneRequest(url, null, "").Length > 100 && phone.Running,
                "listener restart"
            );
        }
        Console.WriteLine(
            "PASS early phone disconnect followed by a valid page request and immediate restart"
        );

        var clients = new PhoneClients();
        var closed = new TcpClient();
        closed.Close();
        int entered = 0;
        Action<TcpClient, IPAddress> fail = (client, address) =>
        {
            Interlocked.Increment(ref entered);
            throw new InvalidOperationException("single worker failure");
        };
        clients.Queue(closed, IPAddress.IsLoopback, fail);
        RequireLink(
            SpinWait.SpinUntil(() => clients.Active == 0, 3000) && entered == 0,
            "missing endpoint"
        );

        var listener = new TcpListener(IPAddress.Loopback, 0);
        var wait = new ManualResetEventSlim();
        var sockets = new System.Collections.Generic.List<TcpClient>();
        try
        {
            listener.Start();
            Func<TcpClient> open = () =>
            {
                var peer = new TcpClient();
                sockets.Add(peer);
                peer.Connect((IPEndPoint)listener.LocalEndpoint);
                return listener.AcceptTcpClient();
            };
            clients.Queue(open(), IPAddress.IsLoopback, fail);
            RequireLink(
                SpinWait.SpinUntil(() => clients.Active == 0, 3000) && entered == 1,
                "client exception containment"
            );
            for (int i = 0; i < 6; i++)
                clients.Queue(open(), IPAddress.IsLoopback, (client, address) => wait.Wait(5000));
            RequireLink(clients.Active == 6, "phone capacity");
            clients.Queue(open(), IPAddress.IsLoopback, fail);
            RequireLink(entered == 1 && clients.Active == 6, "busy client rejected");
            wait.Set();
            RequireLink(SpinWait.SpinUntil(() => clients.Active == 0, 4000), "release phone slots");
            clients.Queue(
                open(),
                IPAddress.IsLoopback,
                (client, address) => Interlocked.Increment(ref entered)
            );
            RequireLink(
                SpinWait.SpinUntil(() => clients.Active == 0, 3000) && entered == 2,
                "next phone after failure"
            );
        }
        finally
        {
            wait.Set();
            foreach (var peer in sockets)
                peer.Close();
            listener.Stop();
            if (clients.Active == 0)
                wait.Dispose();
        }
        Console.WriteLine(
            "PASS closed endpoint, worker exception, six-client limit and capacity recovery"
        );
    }

    static void VerifyRelay(int side, bool volume)
    {
        using (var hub = new SnowLink())
        using (var pc = new SnowLink())
        using (var phone = hub.Phone)
        {
            if (side > 0)
                PairLocal(pc, hub);
            else
                PairLocal(hub, pc);
            phone.Place(side);
            phone.Tick(true, 1);
            phone.StartLoopback();
            var url = new Uri(phone.Url);
            string token = url.Fragment.Substring(1);
            var poll = PhonePacket(0, 0, new Flight());
            PhoneRequest(url, poll, token);
            var desk = LocalScreen(hub, volume, 480, 560);
            try
            {
                var ball = new Flight
                {
                    r = 15,
                    y = .33f,
                    z = .5f,
                    vx = -side * 1400,
                    vy = -120,
                };
                var packet = PhonePacket(1, 0, ball);
                PhoneRequest(url, packet, token);
                PhoneRequest(url, packet, token);
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1)
                    {
                        ball.vx = side * 1400;
                        RequireLink(pc.Depart(ball, pc.Route), "return from PC");
                    }
                    byte[] reply = null;
                    for (int i = 0; i < 55; i++)
                    {
                        pc.Pump(true);
                        hub.Pump(true);
                        if (volume)
                            VolumeChecks.TestVolumeFrame(desk, -99, -99);
                        else
                            desk.Step(.02, -99, -99);
                        hub.Flush();
                        pc.Pump(true);
                        reply = phone.Exchange(poll, token);
                        if (pass == 0 ? pc.Received > 0 : BitConverter.ToUInt32(reply, 8) != 0)
                            break;
                        Thread.Sleep(2);
                    }
                    Flight got;
                    if (pass == 0)
                    {
                        RequireLink(
                            pc.Received == 1
                                && phone.Received == 1
                                && BitConverter.ToUInt32(reply, 8) == 0,
                            "phone across desktop to PC"
                        );
                        RequireLink(pc.Take(out got), "PC queue");
                    }
                    else
                    {
                        var seq = BitConverter.ToUInt32(reply, 8);
                        RequireLink(seq != 0 && hub.Received == 1, "PC across desktop to phone");
                        using (var reader = new BinaryReader(new MemoryStream(reply, 16, 44)))
                            got = Flight.Read(reader);
                        phone.Exchange(PhonePacket(0, seq, new Flight()), token);
                    }
                    RequireLink(
                        Math.Abs(got.r - 15) < .01
                            && got.vx * ball.vx > 0
                            && Math.Abs(got.vx) > 1100,
                        "relay radius and direction"
                    );
                }
                hub.Pump(true);
                RequireLink(
                    pc.Received == 1 && phone.Sent == 1 && hub.Sent == 1,
                    "one receipt per leg"
                );
                RequireLink(hub.ComputerEdgeOpen && hub.Exits.Gate == 2, "independent edges");
                int stale = phone.Route;
                phone.Place(-side);
                phone.Exchange(poll, token);
                RequireLink(
                    !hub.ComputerEdgeOpen
                        && hub.Exits.For(-side) == phone.Route
                        && hub.Exits.For(side) == 0
                        && !hub.Depart(ball, stale),
                    "same edge phone priority"
                );
                ball.vx = -side * 1400;
                RequireLink(!hub.Depart(ball, hub.Route), "same edge prevents stale PC departure");
                phone.Dispose();
                RequireLink(
                    hub.ComputerEdgeOpen
                        && hub.Exits.For(-side) == hub.Route
                        && hub.Exits.Gate == -side,
                    "PC restored"
                );
            }
            finally
            {
                desk.CloseVolume();
            }
            Console.WriteLine(
                "PASS simultaneous relay phone {0} via {1} desktop to PC and back",
                side > 0 ? "right" : "left",
                volume ? "3D" : "2D"
            );
        }
    }

    internal static void VerifyPhones()
    {
        VerifyPhoneRecovery();
        foreach (int side in new[] { 1, -1 })
        foreach (bool mode in new[] { false, true })
            VerifyRelay(side, mode);
        foreach (int sign in new[] { 1, -1 })
        foreach (bool volume in new[] { false, true })
        {
            using (var net = new SnowLink())
            using (var mobile = net.Phone)
            {
                mobile.Place(sign);
                mobile.Tick(true, 1);
                mobile.StartLoopback();
                var uri = new Uri(mobile.Url);
                string token = uri.Fragment.Substring(1);
                var empty = PhonePacket(0, 0, new Flight());
                RequireLink(
                    Encoding.UTF8.GetString(PhoneRequest(uri, null, "")).Contains("沿底部的雪"),
                    "page"
                );
                PhoneRequest(uri, empty, "invalid", false);
                RequireLink(!mobile.Connected && net.Exits.Gate == 0, "untrusted client");
                var welcome = PhoneRequest(uri, empty, token);
                RequireLink(
                    welcome.Length == 64
                        && welcome[2] == 1
                        && welcome[3] == 1
                        && (sbyte)welcome[1] == sign
                        && net.Exits.For(sign) * sign > 1000000,
                    "phone hello"
                );
                int route = net.Exits.For(sign);
                var field = LocalScreen(net, volume, 800, 442);
                try
                {
                    field.LaunchTrial(route);
                    byte[] state = null;
                    for (int i = 0; i < 36; i++)
                    {
                        if (volume)
                            VolumeChecks.TestVolumeFrame(field, -99, -99);
                        else
                            field.Step(.02, -99, -99);
                        state = mobile.Exchange(empty, token);
                        if (BitConverter.ToUInt32(state, 8) != 0)
                            break;
                    }
                    var send = BitConverter.ToUInt32(state, 8);
                    RequireLink(
                        send > 0
                            && send == BitConverter.ToUInt32(PhoneRequest(uri, empty, token), 8),
                        "pending retry"
                    );
                    Flight f;
                    using (var r = new BinaryReader(new MemoryStream(state, 16, 44)))
                        f = Flight.Read(r);
                    RequireLink(
                        Math.Abs(f.r - 15) < .01 && sign * f.vx > 660 && sign * f.vx < 701,
                        "phone size and speed"
                    );
                    var wrong = PhonePacket(1, send, f);
                    mobile.Exchange(wrong, token);
                    RequireLink(mobile.Sent == 1 && mobile.Received == 0, "wrong edge");
                    f.vx = -sign * 760;
                    f.vy = -225;
                    f.y = .45f;
                    var invalid = f;
                    invalid.r = float.NaN;
                    mobile.Exchange(PhonePacket(1, send, invalid), token);
                    RequireLink(mobile.Received == 0, "invalid float");
                    var back = PhonePacket(1, send, f);
                    var ack = PhoneRequest(uri, back, token);
                    PhoneRequest(uri, back, token);
                    RequireLink(
                        mobile.Received == 1
                            && BitConverter.ToUInt32(ack, 12) == 1
                            && BitConverter.ToUInt32(ack, 8) == 0,
                        "phone ack"
                    );
                    if (volume)
                    {
                        VolumeChecks.TestVolumeFrame(field, -99, -99);
                        var views = field.VolumeView.Solver.Balls;
                        RequireLink(
                            views.Length == 1
                                && Math.Abs(views[0].r - 15) < .01
                                && views[0].vx * sign < -745,
                            "phone 3D return"
                        );
                    }
                    else
                    {
                        field.Step(.02, -99, -99);
                        RequireLink(
                            field.Plane.Balls.Count == 1
                                && field.Plane.Balls[0].r == 15
                                && field.Plane.Balls[0].v * sign < -745,
                            "phone 2D return"
                        );
                    }
                    mobile.Tick(false, 2);
                    var pause = mobile.Exchange(empty, token);
                    RequireLink(
                        net.Exits.Gate == 0 && pause[2] == 2 && pause[3] == 0,
                        "paused phone weather"
                    );
                    mobile.Tick(true, 0);
                    mobile.Place(-sign);
                    mobile.Exchange(empty, token);
                    RequireLink(
                        net.Exits.For(-sign) * sign < 0 && !net.Depart(f, route),
                        "mobile swap and stale throw"
                    );
                    mobile.Dispose();
                    RequireLink(
                        !mobile.Running
                            && net.Exits.Gate == 0
                            && mobile.Exchange(empty, token) == null,
                        "session revoked"
                    );
                }
                finally
                {
                    field.CloseVolume();
                }
                Console.WriteLine(
                    "PASS phone {0} {1}, TCP loopback, retry, radius, speed, return, swap, pause, shutdown and token",
                    volume ? "3D" : "2D",
                    sign > 0 ? "right" : "left"
                );
            }
        }
    }
}

internal sealed partial class PhoneLink
{
    internal void StartLoopback()
    {
        Listen(
            new LinkAddress { IP = IPAddress.Loopback, Label = "Test" },
            0,
            IPAddress.IsLoopback
        );
    }
}
