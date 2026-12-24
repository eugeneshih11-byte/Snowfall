using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using static SnowPhysics;

internal static class LinkChecks
{
    internal static void RequireLink(bool value, string detail)
    {
        if (!value)
            throw new Exception("SnowLink " + detail);
    }

    internal static void PairLocal(SnowLink left, SnowLink right)
    {
        string key = SnowLink.NewKey();
        RequireLink(SnowLink.Normalize(SnowLink.FormatKey(key)) == key, "code format");
        left.StartLoopback(null, 1, key, 0);
        right.StartLoopback(IPAddress.Loopback, -1, key, left.BoundPort);
        var watch = Stopwatch.StartNew();
        while ((left.Route <= 0 || right.Route >= 0) && watch.ElapsedMilliseconds < 3000)
        {
            right.Pump(true);
            left.Pump(true);
            Thread.Sleep(2);
        }
        RequireLink(left.Route > 0 && right.Route < 0, "handshake");
    }

    static Flight ReceiveShot(SnowLink sender, SnowLink receiver)
    {
        Flight f;
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 3000)
        {
            sender.Pump(true);
            receiver.Pump(true);
            if (receiver.Take(out f))
            {
                sender.Pump(true);
                return f;
            }
            Thread.Sleep(2);
        }
        throw new Exception("no incoming snowball");
    }

    internal static Drift LocalScreen(SnowLink peer, bool volume, double width, double height)
    {
        var config = new Tuning();
        config.Set("volume", volume ? 1 : 0);
        config.Set("auto", 0);
        config.Set("settle", 0);
        return new Drift(width, height, config, peer);
    }

    static void LaunchAcross(Drift field, SnowLink a, SnowLink b)
    {
        int start = b.Received;
        field.LaunchTrial(a.Route);
        for (int i = 0; i < 35 && b.Received == start; i++)
        {
            if (field.InVolume)
                VolumeChecks.TestVolumeFrame(field, -90, -90);
            else
                field.Step(.02, -90, -90);
            a.Pump(true);
            b.Pump(true);
            a.Pump(true);
        }
        RequireLink(b.Received == start + 1, "gate missed by test shot");
        if (field.InVolume)
            RequireLink(
                field.VolumeView.Solver.Last.exported > 0
                    && field.VolumeView.Solver.Last.broken == 0,
                "3D wall fractured"
            );
        else
            RequireLink(
                field.Plane.Balls.Count == 0 && field.Plane.Debris.Breaks == 0,
                "2D wall fractured"
            );
    }

    static void CheckScenes(bool left3, bool right3)
    {
        using (var a = new SnowLink())
        using (var b = new SnowLink())
        {
            PairLocal(a, b);
            var first = LocalScreen(a, left3, 800, 442);
            var second = LocalScreen(b, right3, 556, 318);
            try
            {
                LaunchAcross(first, a, b);
                Flight flight;
                RequireLink(
                    b.Take(out flight)
                        && Math.Abs(flight.r - 15) < .01
                        && flight.vx > 660
                        && flight.vx < 700
                        && flight.spin > 7
                        && flight.y > .65
                        && flight.y < .9,
                    "outgoing kinematics"
                );
                second.Enter(flight);
                if (right3)
                {
                    VolumeChecks.TestVolumeFrame(second, -80, -80);
                    var orbs = second.VolumeView.Solver.Balls;
                    RequireLink(
                        orbs.Length == 1
                            && orbs[0].x > 20
                            && orbs[0].x < 55
                            && Math.Abs(orbs[0].r - 15) < .01
                            && Math.Abs(orbs[0].vx - flight.vx) < 1,
                        "3D entry"
                    );
                }
                else
                {
                    var q = second.Plane.Balls[0];
                    RequireLink(
                        q.x == 16
                            && q.r == flight.r
                            && q.spin == flight.spin
                            && q.u == flight.vy
                            && q.v == flight.vx
                            && Math.Abs(q.y - flight.y * 318) < .01,
                        "2D entry"
                    );
                    RequireLink(second.Hit(new Point(q.x, q.y)) == q, "catch incoming shot");
                }
                RequireLink(a.Sent == 1 && b.Sent == 0, "no echo");
                // Return the very same ball using real grab, drag and release.
                Snowball incoming;
                if (right3)
                {
                    var face = second.VolumeView.Solver.Balls[0];
                    incoming = second.Hit(new Point(face.x, face.y));
                }
                else
                    incoming = second.Plane.Balls[0];
                RequireLink(incoming != null, "no ball to return");
                second.Grab(incoming, new Point(incoming.x, incoming.y));
                for (int i = 0; i < 18; i++)
                {
                    double x = i < 12 ? 55 + i * 10 : 165 - (i - 11) * 17;
                    var p = new Point(x, 175);
                    second.Drag(p, .04);
                    if (right3)
                        VolumeChecks.TestVolumeFrame(second, p.X, p.Y);
                    else
                        second.Step(.04, p.X, p.Y);
                }
                second.Release();
                for (int i = 0; i < 25 && a.Received == 0; i++)
                {
                    if (right3)
                        VolumeChecks.TestVolumeFrame(second, -80, -80);
                    else
                        second.Step(.02, -80, -80);
                    b.Pump(true);
                    a.Pump(true);
                    b.Pump(true);
                }
                Flight back;
                RequireLink(
                    a.Take(out back) && back.vx < -80 && Math.Abs(back.r - 15) < .02,
                    "same ball return"
                );
                first.Enter(back);
                if (left3)
                {
                    VolumeChecks.TestVolumeFrame(first, -90, -90);
                    RequireLink(
                        first.VolumeView.Solver.Balls.Length == 1
                            && first.VolumeView.Solver.Balls[0].x > 690
                            && first.VolumeView.Solver.Balls[0].vx < 0,
                        "return right edge 3D"
                    );
                }
                else
                    RequireLink(
                        first.Plane.Balls.Count == 1
                            && first.Plane.Balls[0].x > 760
                            && first.Plane.Balls[0].v == back.vx,
                        "return right edge 2D"
                    );
                Console.WriteLine(
                    "PASS link {0} -> {1} -> {0}, radius {2:F2}, vx {3:F1} -> {4:F1}, spin {5:F2}",
                    left3 ? "3D" : "2D",
                    right3 ? "3D" : "2D",
                    back.r,
                    flight.vx,
                    back.vx,
                    flight.spin
                );
            }
            finally
            {
                first.CloseVolume();
                second.CloseVolume();
            }
        }
    }

    static void VerifyPacing()
    {
        using (var left = new SnowLink())
        using (var right = new SnowLink())
        {
            PairLocal(left, right);
            var shot = new Flight
            {
                y = .5f,
                z = .5f,
                r = 12,
                vx = 220,
            };
            for (int i = 0; i < 4; i++)
                RequireLink(left.Depart(shot, left.Route), "burst enqueue");
            var watch = Stopwatch.StartNew();
            int count = 0;
            while (watch.ElapsedMilliseconds < 3500 && left.Sent < 4)
            {
                left.Pump(true);
                right.Pump(true);
                while (right.Take(out _))
                    count++;
                Thread.Sleep(2);
            }
            RequireLink(
                count == 4
                    && right.Received == 4
                    && left.Sent == 4
                    && watch.ElapsedMilliseconds >= 3 * ArrivalPacer.IntervalMs,
                "pacing and reliable retry"
            );
            Console.WriteLine("PASS paired burst, rate-limited retries and single receipts");
        }
    }

    internal static void VerifyFastEdges()
    {
        foreach (bool held in new[] { false, true })
        foreach (bool volume in new[] { false, true })
        foreach (int side in new[] { 1, -1 })
            using (var sender = new SnowLink())
            using (var receiver = new SnowLink())
            {
                if (side == 1)
                    PairLocal(sender, receiver);
                else
                    PairLocal(receiver, sender);
                var desk = LocalScreen(sender, volume, 800, 520);
                try
                {
                    desk.Enter(
                        new Flight
                        {
                            r = 72,
                            y = .45f,
                            z = .5f,
                            vx = side * (held ? 24 : 2200),
                            inset = 68,
                        }
                    );
                    Action tick = () =>
                    {
                        if (volume)
                            VolumeChecks.TestVolumeFrame(desk, -99, -99);
                        else
                            desk.Step(.02, -99, -99);
                        sender.Pump(true);
                        receiver.Pump(true);
                    };
                    string mode = (volume ? "3D" : "2D") + " side " + side + " held " + held;
                    if (held)
                    {
                        tick();
                        var point = new Point(side > 0 ? 660 : 140, 234);
                        var q = desk.Hit(point);
                        RequireLink(q != null, "grabbable " + mode);
                        desk.Grab(q, point);
                        tick();
                        desk.Drag(new Point(side > 0 ? 799 : 1, 234), .02);
                        for (int i = 0; i < (volume ? 2 : 4); i++)
                            tick();
                        RequireLink(receiver.Received == 0, "no send before release " + mode);
                        RequireLink(
                            (volume ? desk.VolumeView.Solver.Balls.Length : desk.Plane.Balls.Count)
                                == 1,
                            "connected edge shattered held large ball " + mode
                        );
                        desk.Release();
                    }
                    for (int i = 0; i < 14 && receiver.Received == 0; i++)
                        tick();
                    Flight shot;
                    RequireLink(
                        receiver.Take(out shot)
                            && receiver.Received == 1
                            && Math.Abs(shot.r - 72) < .01
                            && shot.vx * side > 300,
                        "large ball did not cross " + mode
                    );
                    Console.WriteLine("PASS large ball " + mode + " speed " + shot.vx);
                }
                finally
                {
                    desk.CloseVolume();
                }
            }
    }

    internal static void VerifyLinks()
    {
        VerifyFastEdges();
        VerifyPacing();
        CheckScreenOrder();
        CheckFallback();
        RequireLink(
            !SnowLink.LocalNetwork(IPAddress.Any)
                && !SnowLink.LocalNetwork(IPAddress.Loopback)
                && !SnowLink.LocalNetwork(IPAddress.Parse("203.0.113.4")),
            "address policy"
        );
        using (var a = new SnowLink())
        using (var b = new SnowLink())
        {
            a.StartLoopback(null, 1, SnowLink.NewKey(), 0);
            b.StartLoopback(IPAddress.Loopback, -1, SnowLink.NewKey(), a.BoundPort);
            for (int i = 0; i < 12; i++)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(3);
            }
            RequireLink(!a.Paired && !b.Paired && a.Route == 0 && a.Peer == "", "wrong key");
            RequireLink(
                a.Diagnosis != null && a.Diagnosis.Contains("配對碼不同"),
                "wrong key diagnosis"
            );
            var waiting = new WeatherDesk(new Tuning(), delegate { }, delegate(string name) { }, a);
            try
            {
                waiting.VerifyWaitingPanel();
            }
            finally
            {
                waiting.Close();
            }
            PairLocal(a, b);
            var shot = new Flight
            {
                y = .41f,
                r = 17.25f,
                vx = 782.5f,
                vy = -98.25f,
                spin = 17.2f,
                z = .32f,
                vz = -46,
                wx = 3,
                wy = 2,
            };
            RequireLink(!a.Depart(shot, -a.Route) && !b.Depart(shot, b.Route), "wrong direction");
            var invalid = shot;
            invalid.r = Single.NaN;
            RequireLink(!a.Depart(invalid, a.Route), "invalid radius");
            RequireLink(a.Depart(shot, a.Route), "valid transfer");
            a.Pump(true);
            Thread.Sleep(130);
            a.Pump(true);
            var got = ReceiveShot(a, b);
            RequireLink(
                got.vx == shot.vx
                    && got.vy == shot.vy
                    && got.r == shot.r
                    && got.spin == shot.spin
                    && got.z == shot.z
                    && got.vz == shot.vz
                    && got.wx == 3
                    && got.wy == 2
                    && a.Sent == 1
                    && b.Received == 1
                    && !b.Take(out got),
                "dedup and fields"
            );
            RequireLink(
                a.LastFlight.vx == b.LastFlight.vx
                    && a.LastFlight.r == b.LastFlight.r
                    && !a.LastInbound
                    && b.LastInbound,
                "status"
            );
            var panel = new WeatherDesk(new Tuning(), delegate { }, delegate(string name) { }, a);
            try
            {
                panel.VerifyPairedPanel();
            }
            finally
            {
                panel.Close();
            }
            int route = a.Route;
            for (int i = 0; i < 8; i++)
            {
                b.Pump(false);
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(a.Route == 0 && !a.Depart(shot, route), "paused");
            for (int i = 0; i < 8; i++)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(
                a.Route > 0 && a.Route != route && !a.Depart(shot, route),
                "stale worker event"
            );
            b.Dispose();
            Thread.Sleep(10);
            a.Pump(true);
            RequireLink(a.Route == 0, "disconnect");
            var field = LocalScreen(a, false, 710, 414);
            field.Plane.Balls.Add(
                new Snowball
                {
                    r = 16,
                    x = 690,
                    y = 210,
                    v = 860,
                }
            );
            field.Step(.04, -100, -100);
            RequireLink(
                field.Plane.Debris.Breaks == 1 && field.Plane.Balls.Count == 0,
                "wall after disconnect"
            );
        }
        Console.WriteLine(
            "PASS link authentication, direction, validation, retries, pause, resume and disconnect"
        );
        CheckScenes(false, false);
        CheckScenes(true, true);
        CheckScenes(true, false);
        CheckScenes(false, true);
        VerifyPeerProcess();
    }

    static void CheckScreenOrder()
    {
        string json =
            "{\"MachineMatrixString\":[\"Winter-A\",\"Snow_B\",\"\",\"\"],\"MatrixOneRow\":{\"value\":true}}";
        RequireLink(
            ScreenOrder.Parse(json, "WINTER-A").Seat == 1
                && ScreenOrder.Parse(json, "snow_b").Seat == -1
                && ScreenOrder.Parse(json, "NoMatch").Seat == 0
                && ScreenOrder.Parse(json.Replace("true", "false"), "Snow_B").Seat == 0,
            "Mouse Without Borders layout"
        );
        var n1 = new LinkAddress
        {
            IP = IPAddress.Parse("10.44.0.55"),
            Mask = IPAddress.Parse("255.255.255.0"),
        };
        var n2 = new LinkAddress { IP = IPAddress.Parse("10.33.1.49"), Mask = n1.Mask };
        var list = new System.Collections.Generic.List<LinkAddress> { n1, n2 };
        RequireLink(SnowLink.ForInvitation(n1, "10.33.1.50/AAAA", list) == n2, "matching subnet");
        bool self = false;
        try
        {
            SnowLink.ForInvitation(n1, "10.44.0.55/AAAA", list);
        }
        catch (ArgumentException)
        {
            self = true;
        }
        RequireLink(self, "self invitation");
        using (var a = new SnowLink())
        using (var b = new SnowLink())
        {
            a.StartLoopback(null, 1, SnowLink.NewKey(), 0);
            b.StartLoopback(IPAddress.Loopback, 1, SnowLink.NewKey(), a.BoundPort);
            for (int i = 0; i < 10; i++)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(
                !a.Paired
                    && a.Route == 0
                    && a.Diagnosis != null
                    && a.Diagnosis.Contains("相同位置"),
                "same side warning"
            );
        }
        using (var a = new SnowLink())
        using (var b = new SnowLink())
        {
            PairLocal(a, b);
            RequireLink(
                a.Transport == "UDP" && b.Transport == "UDP" && a.CanReorder && b.CanReorder,
                "default UDP"
            );
            int savedA = 0,
                savedB = 0;
            a.OnRemoteReorder = delegate(int seat)
            {
                savedA = seat;
            };
            b.OnRemoteReorder = delegate(int seat)
            {
                savedB = seat;
            };
            int original = a.Route;
            RequireLink(b.SwapScreens(), "swap from right");
            for (int i = 0; i < 15; i++)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(1);
            }
            RequireLink(
                a.Route < 0 && b.Route > 0 && a.Seat == -1 && b.Seat == 1 && savedA == -1,
                "new edges"
            );
            var f = new Flight
            {
                r = 17,
                y = .35f,
                z = .41f,
                vx = -625,
                vy = -145,
                spin = 8,
            };
            RequireLink(!a.Depart(f, original) && a.Depart(f, a.Route), "new edge direction");
            var got = ReceiveShot(a, b);
            RequireLink(
                got.vx == f.vx && got.r == f.r && a.Sent == 1 && b.Received == 1,
                "reordered pass"
            );
            RequireLink(a.SwapScreens(), "swap from left");
            for (int i = 0; i < 12; i++)
            {
                a.Pump(true);
                b.Pump(true);
                Thread.Sleep(1);
            }
            RequireLink(
                a.Route > 0
                    && b.Route < 0
                    && a.Route != original
                    && a.Paired
                    && b.Paired
                    && savedB == -1,
                "swap back"
            );
        }
        Console.WriteLine(
            "PASS layout import, subnet selection, live screen swap, direction, return and stale route rejection"
        );
    }

    // Ask TCP first. Windows can repeatedly assign UDP ports inside ranges
    // excluded for TCP. A race between releasing the probe and binding the
    // two sockets is retried here, before any handshake or timeout begins.
    static void StartTestListener(SnowLink a, string key)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            int port;
            using (
                var probe = new Socket(
                    AddressFamily.InterNetwork,
                    SocketType.Stream,
                    ProtocolType.Tcp
                )
            )
            {
                probe.ExclusiveAddressUse = true;
                probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                port = ((IPEndPoint)probe.LocalEndPoint).Port;
            }
            try
            {
                a.StartLoopback(null, 1, key, 0, port);
            }
            catch (SocketException error)
                when (error.SocketErrorCode == SocketError.AddressAlreadyInUse
                    || error.SocketErrorCode == SocketError.AccessDenied
                )
            {
                continue;
            }
            if (a.HasTestListener)
                return;
            a.Dispose();
        }
        throw new Exception("No common loopback TCP and UDP port available");
    }

    static void CheckFallback()
    {
        using (var a = new SnowLink())
        using (var b = new SnowLink())
        {
            string key = SnowLink.NewKey();
            StartTestListener(a, key);
            b.StartLoopback(IPAddress.Loopback, -1, key, a.BoundPort);
            a.TestStreamOnly();
            b.TestStreamOnly();
            var watch = Stopwatch.StartNew();
            while ((a.Route == 0 || b.Route == 0) && watch.ElapsedMilliseconds < 4500)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(
                a.Transport == "TCP" && b.Transport == "TCP" && a.Route > 0 && b.Route < 0,
                "TCP handshake"
            );
            for (int i = 0; i < 2; i++)
            {
                var sender = i == 0 ? a : b;
                var receiver = i == 0 ? b : a;
                var f = new Flight
                {
                    r = 17,
                    y = .35f,
                    z = .41f,
                    vx = i == 0 ? 620 : -625,
                    vy = -145,
                    spin = 8,
                };
                RequireLink(sender.Depart(f, sender.Route), "TCP throw");
                var got = ReceiveShot(sender, receiver);
                for (int j = 0; j < 10; j++)
                {
                    a.Pump(true);
                    b.Pump(true);
                    Thread.Sleep(2);
                }
                RequireLink(
                    got.vx == f.vx && got.r == f.r && sender.Sent == 1 && receiver.Received == 1,
                    "TCP arrival"
                );
            }
            b.Dispose();
            for (int j = 0; j < 20; j++)
            {
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(!a.Paired && a.Route == 0, "TCP disconnect");
            b.StartLoopback(IPAddress.Loopback, -1, key, a.BoundPort);
            b.TestStreamOnly();
            watch.Restart();
            while ((a.Route == 0 || b.Route == 0) && watch.ElapsedMilliseconds < 3500)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(
                a.Transport == "TCP" && b.Transport == "TCP" && a.Route > 0 && b.Route < 0,
                "TCP reconnect"
            );
        }
        using (var a = new SnowLink())
        using (var b = new SnowLink())
        {
            StartTestListener(a, SnowLink.NewKey());
            b.StartLoopback(IPAddress.Loopback, -1, SnowLink.NewKey(), a.BoundPort);
            a.TestStreamOnly();
            b.TestStreamOnly();
            var watch = Stopwatch.StartNew();
            while (a.Diagnosis == null && watch.ElapsedMilliseconds < 2500)
            {
                b.Pump(true);
                a.Pump(true);
                Thread.Sleep(2);
            }
            RequireLink(
                !a.Paired
                    && !b.Paired
                    && a.Route == 0
                    && b.Route == 0
                    && a.Diagnosis != null
                    && a.Diagnosis.Contains("配對碼不同"),
                "TCP wrong code rejection"
            );
        }
        Console.WriteLine(
            "PASS authenticated TCP fallback without UDP, bidirectional receipt, disconnect, reconnect and wrong key"
        );
    }

    // A redirected .NET Framework writer may emit a UTF-8 signature on a
    // UTF-8 console. Detect the encoding before checking the line length.
    static string ReadPeerLine(Stream pipe)
    {
        using (var reader = new StreamReader(pipe, new UTF8Encoding(false, true), true))
            return reader.ReadLine();
    }

    static void VerifyPeerEncoding()
    {
        string sample = new string('A', 20);
        foreach (bool signature in new[] { false, true })
        {
            using (var pipe = new MemoryStream())
            {
                using (var writer = new StreamWriter(pipe, new UTF8Encoding(signature), 128, true))
                    writer.WriteLine(sample);
                pipe.Position = 0;
                RequireLink(ReadPeerLine(pipe) == sample, "redirected UTF-8 line");
            }
        }
        Console.WriteLine("PASS redirected peer input with and without UTF-8 signature");
    }

    // The test peer is restricted to the same machine. Its ephemeral key
    // comes from a redirected pipe, never an argument or a settings file.
    internal static void CheckPeer(string[] args)
    {
        Environment.ExitCode = 2;
        int port;
        if (
            args.Length != 2
            || !int.TryParse(args[1], out port)
            || port < 1024
            || port > 65535
            || !Console.IsInputRedirected
        )
        {
            Console.WriteLine("Missing loopback port or redirected input");
            return;
        }
        try
        {
            string key = ReadPeerLine(Console.OpenStandardInput());
            if (key == null || key.Length != 20)
            {
                Console.WriteLine("Invalid input line length");
                return;
            }
            using (var peer = new SnowLink())
            {
                peer.StartLoopback(IPAddress.Loopback, -1, key, port);
                var desk = LocalScreen(peer, false, 720, 365);
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 6500)
                {
                    peer.Pump(true);
                    Flight shot;
                    if (peer.Take(out shot))
                    {
                        RequireLink(shot.vx > 650 && shot.r == 15, "child forward");
                        desk.Enter(shot);
                        var q = desk.Plane.Balls[0];
                        RequireLink(q.x == 16 && q.v == shot.vx && q.u == shot.vy, "child entry");
                        q.body.LinearVelocity = Vec(-540, -147);
                    }
                    desk.Step(.01, -100, -100);
                    if (peer.Sent == 1 && peer.Received == 1)
                    {
                        Environment.ExitCode = 0;
                        return;
                    }
                    Thread.Sleep(3);
                }
                Console.WriteLine(
                    "Timed out: paired={0}, sent={1}, received={2}",
                    peer.Paired,
                    peer.Sent,
                    peer.Received
                );
            }
        }
        catch (Exception e)
        {
            Console.WriteLine("Peer failed ({0})", e.GetType().Name);
        }
    }

    static void VerifyPeerProcess()
    {
        VerifyPeerEncoding();
        using (var peer = new SnowLink())
        {
            string key = SnowLink.NewKey();
            peer.StartLoopback(null, 1, key, 0);
            var start = new ProcessStartInfo(
                System.Reflection.Assembly.GetExecutingAssembly().Location,
                "link-peer-test " + peer.BoundPort
            )
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
            };
            using (var child = Process.Start(start))
            {
                child.StandardInput.WriteLine(key);
                child.StandardInput.Close();
                var screen = LocalScreen(peer, false, 920, 502);
                bool sent = false,
                    returned = false;
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 9000)
                {
                    peer.Pump(true);
                    if (!sent && peer.Route > 0)
                    {
                        screen.LaunchTrial(peer.Route);
                        sent = true;
                    }
                    Flight ball;
                    if (peer.Take(out ball))
                    {
                        screen.Enter(ball);
                        RequireLink(
                            ball.vx < -520
                                && ball.vy < 0
                                && ball.r == 15
                                && screen.Plane.Balls.Count == 1
                                && screen.Plane.Balls[0].x > 900,
                            "separate process return"
                        );
                        returned = true;
                    }
                    if (child.HasExited)
                        break;
                    screen.Step(.01, -90, -90);
                    Thread.Sleep(3);
                }
                RequireLink(child.WaitForExit(1500), "child timeout");
                RequireLink(
                    child.ExitCode == 0 && sent && returned && peer.Sent == 1 && peer.Received == 1,
                    "independent process " + child.ExitCode + " " + child.StandardOutput.ReadToEnd()
                );
                Console.WriteLine(
                    "PASS two independent Snowfall processes over UDP loopback, both directions, one receipt per ball"
                );
            }
        }
    }
}

internal sealed partial class SnowLink
{
    bool offlineUdpTest;

    partial void ResetTransport()
    {
        offlineUdpTest = false;
    }

    partial void FilterDatagram(ref bool skip)
    {
        skip = offlineUdpTest;
    }

    internal void StartLoopback(
        IPAddress partner,
        int side,
        string key,
        int partnerPort,
        int localPort = 0
    )
    {
        if (partner != null && !IPAddress.IsLoopback(partner))
            throw new ArgumentException("loopback only");
        Open(IPAddress.Loopback, partner, side, key, localPort, partnerPort);
    }

    // Only available to the loopback regression test. This never modifies
    // Windows firewall settings and never disables UDP for a LAN address.
    internal bool HasTestListener
    {
        get { return Running && IPAddress.IsLoopback(BoundAddress) && listener != null; }
    }

    internal void TestStreamOnly()
    {
        if (!Running || !IPAddress.IsLoopback(BoundAddress))
            throw new InvalidOperationException();
        offlineUdpTest = true;
        nextConnect = 0;
    }
}
