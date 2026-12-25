using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// A phone is a single, short-lived second screen. Bluetooth PAN and Wi-Fi
// both carry local HTTP. All physics stays on the two ends. No cloud relay.
internal sealed partial class PhoneLink : IDisposable
{
    const int Port = 48763;
    const int Lifetime = 3000;
    readonly object gate = new object();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Queue<Flight> arrivals = new Queue<Flight>();
    readonly Queue<Flight> departures = new Queue<Flight>();
    readonly ArrivalPacer phonePacer = new ArrivalPacer();
    long seen,
        opened;
    uint peer,
        lastReceived,
        seq;
    int serial = 1000000,
        side = 1;
    readonly PhoneClients clients = new PhoneClients();
    bool ready;
    byte sky;
    string key;
    TcpListener server;
    MotionLink motion;
    long lastMotion = -4000;
    internal string MotionError
    {
        get
        {
            lock (gate)
                return MotionLink.Describe(motion?.Failure);
        }
    }
    public bool MotionChannel
    {
        get
        {
            lock (gate)
                return motion != null && motion.Active;
        }
    }
    public volatile int Route;
    public int Side
    {
        get
        {
            lock (gate)
                return side;
        }
    }
    public string Url { get; private set; }
    public bool Running
    {
        get
        {
            lock (gate)
                return server != null;
        }
    }
    public bool Connected
    {
        get
        {
            lock (gate)
                return peer != 0 && clock.ElapsedMilliseconds - seen < Lifetime;
        }
    }
    public int Sent { get; private set; }
    public int Received { get; private set; }
    public string Message { get; private set; }
    public LinkAddress Local { get; private set; }

    public void Place(int direction)
    {
        lock (gate)
        {
            if (direction == side || Math.Abs(direction) != 1)
                return;
            side = direction;
            Route = 0;
            // A shot from the old edge must not emerge from a reversed connection.
            if (departures.Count > 0)
                departures.Clear();
        }
    }

    void Expire()
    {
        Route = 0;
        peer = lastReceived = 0;
        departures.Clear();
        arrivals.Clear();
    }

    public void Tick(bool playing, byte weather)
    {
        lock (gate)
        {
            sky = weather;
            ready = playing;
            if (motion != null)
                motion.Paused = !playing;
            long now = clock.ElapsedMilliseconds;
            if (!playing)
                Route = 0;
            if (server == null)
                return;
            if (peer != 0 && now - seen >= Lifetime)
                Expire();
            if (now - Math.Max(opened, seen) > 600000)
            {
                Dispose();
                Message = UiLanguage.Text("閒置超過 10 分鐘，請重新開啟連線。");
            }
        }
    }

    public bool Depart(Flight f, int route)
    {
        lock (gate)
        {
            if (
                route == 0
                || route != Route
                || !ready
                || !Connected
                || departures.Count >= 8
                || !f.Valid(side)
            )
                return false;
            if (departures.Count == 0)
                seq++;
            departures.Enqueue(f);
            return true;
        }
    }

    public bool Take(out Flight f)
    {
        lock (gate)
        {
            if (arrivals.Count > 0)
            {
                f = arrivals.Dequeue();
                return true;
            }
            f = new Flight();
            return false;
        }
    }

    // Exactly 64 bytes per request and reply. Each side sends at most one
    // unacknowledged ball. Retries reuse its sequence number.
    internal byte[] Exchange(byte[] packet, string token)
    {
        if (packet == null || packet.Length != 64 || packet[0] != 17)
            return null;
        uint client = BitConverter.ToUInt32(packet, 4);
        uint incoming = BitConverter.ToUInt32(packet, 8),
            ack = BitConverter.ToUInt32(packet, 12);
        if (client == 0)
            return null;
        lock (gate)
        {
            if (server == null || String.IsNullOrEmpty(token) || token != key)
                return null;
            long now = clock.ElapsedMilliseconds;
            if (peer != 0 && now - seen >= Lifetime)
                Expire();
            if (peer != 0 && peer != client)
                return null;
            peer = client;
            seen = now;
            if (ready && Route == 0)
                Route = side * (++serial);
            if (departures.Count > 0 && ack == seq)
            {
                departures.Dequeue();
                Sent++;
                if (departures.Count > 0)
                    seq++;
            }
            if (ready && incoming != 0 && incoming > lastReceived && arrivals.Count < 8)
            {
                Flight f;
                using (var r = new BinaryReader(new MemoryStream(packet, 16, 44)))
                    f = Flight.Read(r);
                if (f.Valid(-side) && phonePacer.Admit(now))
                {
                    arrivals.Enqueue(f);
                    lastReceived = incoming;
                    Received++;
                }
            }
            byte[] data = new byte[64];
            using (var w = new BinaryWriter(new MemoryStream(data)))
            {
                w.Write((byte)17);
                w.Write((sbyte)side);
                w.Write(sky);
                w.Write(ready);
                w.Write(client);
                w.Write(ready && departures.Count > 0 ? seq : 0);
                w.Write(lastReceived);
                if (ready && departures.Count > 0)
                    departures.Peek().Write(w);
                w.BaseStream.Position = 60;
                w.Write((ushort)Math.Min(65535, Sent));
                w.Write((ushort)Math.Min(65535, Received));
            }
            return data;
        }
    }

    static byte[] ReadPage()
    {
        using (
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Snowfall.Phone.html")
        )
        using (var reader = new BinaryReader(s))
            return reader.ReadBytes((int)s.Length);
    }

    static readonly byte[] Page = ReadPage();

    public void Start(LinkAddress address)
    {
        if (address == null || !SnowLink.LocalNetwork(address.IP))
            throw new ArgumentException(UiLanguage.Text("請選擇藍牙個人區域網路或本機區網。"));
        Listen(address, Port, address.Matches);
    }

    void Listen(LinkAddress address, int port, Predicate<IPAddress> allowed)
    {
        lock (gate)
        {
            Dispose();
            byte[] bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create())
                random.GetBytes(bytes);
            string token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            var listener = new TcpListener(address.IP, port);
            listener.ExclusiveAddressUse = true;
            listener.Start(8);
            string host = listener.LocalEndpoint.ToString();
            Local = address;
            server = listener;
            key = token;
            Url = "http://" + host + "/#" + token;
            Sent = Received = 0;
            seq = 0;
            opened = seen = clock.ElapsedMilliseconds;
            Message = null;
            new Thread(() => Accept(listener, host, allowed))
            {
                IsBackground = true,
                Name = "Snowfall phone",
            }.Start();
        }
    }

    void Accept(TcpListener listener, string host, Predicate<IPAddress> allowed)
    {
        Action<TcpClient, IPAddress> serve = (client, remote) =>
            Serve(client, listener, host, remote);
        try
        {
            for (; ; )
            {
                try
                {
                    clients.Queue(listener.AcceptTcpClient(), allowed, serve);
                }
                catch (SocketException e)
                    when (e.SocketErrorCode == SocketError.ConnectionReset
                        || e.SocketErrorCode == SocketError.ConnectionAborted
                    )
                {
                    // A pending handshake can disappear before Accept returns.
                    lock (gate)
                        if (server != listener)
                            return;
                }
            }
        }
        catch (SocketException) { }
        catch (InvalidOperationException) { }
        // A replaced listener may wake long after a new pairing has started.
        lock (gate)
            if (server == listener)
            {
                Dispose();
                Message = UiLanguage.Text("網路已中斷，請重新選擇本機網路。");
            }
    }

    static void Reply(Stream s, int status, string mime, byte[] payload)
    {
        var head = Encoding.ASCII.GetBytes(
            "HTTP/1.1 "
                + (
                    status == 200 ? "200 OK"
                    : status == 503 ? "503 Service Unavailable"
                    : "403 Forbidden"
                )
                + "\r\n"
                + "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n"
                + "Content-Security-Policy: default-src 'none'; img-src data:; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n"
                + "Connection: close\r\nContent-Type: "
                + mime
                + "\r\nContent-Length: "
                + payload.Length
                + "\r\n\r\n"
        );
        s.Write(head, 0, head.Length);
        s.Write(payload, 0, payload.Length);
    }

    void Serve(TcpClient client, TcpListener listener, string host, IPAddress remote)
    {
        lock (gate)
            if (server != listener)
                return;
        client.ReceiveTimeout = 1800;
        client.SendTimeout = 1800;
        client.NoDelay = true;
        var s = client.GetStream();
        byte[] raw = new byte[8192];
        int used = 0,
            end = -1;
        long until = clock.ElapsedMilliseconds + 2600;
        while (end < 0 && used < raw.Length && clock.ElapsedMilliseconds < until)
        {
            int n = s.Read(raw, used, raw.Length - used);
            if (n <= 0)
                return;
            for (int i = Math.Max(0, used - 3); i < used + n - 3; i++)
                if (raw[i] == 13 && raw[i + 1] == 10 && raw[i + 2] == 13 && raw[i + 3] == 10)
                {
                    end = i + 4;
                    break;
                }
            used += n;
        }
        if (end < 0)
            return;
        string[] headers = Encoding
            .ASCII.GetString(raw, 0, end - 4)
            .Split(new[] { "\r\n" }, StringSplitOptions.None);
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < headers.Length; i++)
        {
            int k = headers[i].IndexOf(':');
            if (k <= 0)
                return;
            var name = headers[i].Substring(0, k).Trim();
            if (h.ContainsKey(name))
                return;
            h.Add(name, headers[i].Substring(k + 1).Trim());
        }
        string request = headers[0],
            value;
        if (
            !h.TryGetValue("Host", out value)
            || value != host
            || h.ContainsKey("Transfer-Encoding")
        )
            return;
        lock (gate)
            if (server != listener)
                return;
        if (request == "GET / HTTP/1.1")
        {
            Reply(s, 200, "text/html; charset=utf-8", Page);
            return;
        }
        string token;
        int size;
        bool offer = request == "POST /motion HTTP/1.1",
            answer = request == "POST /answer HTTP/1.1";
        if (
            (offer || answer || request == "POST /snow HTTP/1.1")
            && h.TryGetValue("Content-Length", out value)
            && int.TryParse(value, out size)
            && (answer ? size > 100 && size <= 4096 : size == 64)
            && h.TryGetValue("Origin", out value)
            && value == "http://" + host
            && h.TryGetValue("X-Snowfall", out token)
        )
        {
            var data = new byte[size];
            int k = used - end;
            if (k > size)
                return;
            Array.Copy(raw, end, data, 0, k);
            while (k < size)
            {
                if (clock.ElapsedMilliseconds >= until)
                    return;
                int n = s.Read(data, k, size - k);
                if (n <= 0)
                    return;
                k += n;
            }
            byte[] reply = null;
            MotionLink bridge = null;
            lock (gate)
            {
                if (server != listener)
                    return;
                if (offer)
                {
                    if (
                        key == token
                        && peer != 0
                        && peer == BitConverter.ToUInt32(data, 4)
                        && clock.ElapsedMilliseconds - lastMotion > 2300
                    )
                    {
                        lastMotion = clock.ElapsedMilliseconds;
                        if (motion != null)
                            motion.Dispose();
                        motion = bridge = new MotionLink(
                            Local.IP,
                            remote,
                            peer,
                            frame => Exchange(frame, token)
                        );
                    }
                }
                else if (answer)
                {
                    if (motion != null && motion.Answer(token, remote, data))
                        reply = new byte[] { 1 };
                }
                else
                {
                    // A suspended or closed secure page must not strand the local tab.
                    if (MotionChannel && key == token && clock.ElapsedMilliseconds - seen > 1700)
                    {
                        motion.Dispose();
                        motion = null;
                    }
                    if (!MotionChannel)
                        reply = Exchange(data, token);
                }
            }
            if (bridge != null)
            {
                reply = bridge.Offer();
                if (reply == null)
                {
                    Reply(
                        s,
                        503,
                        "text/plain",
                        Encoding.ASCII.GetBytes(bridge.Failure ?? "connection")
                    );
                    return;
                }
            }
            if (reply != null)
            {
                Reply(s, 200, "application/octet-stream", reply);
                return;
            }
        }
        Reply(s, 403, "text/plain", new byte[0]);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (motion != null)
            {
                motion.Dispose();
                motion = null;
            }
            var old = server;
            server = null;
            key = Url = null;
            Local = null;
            Message = null;
            Expire();
            if (old != null)
                old.Stop();
        }
    }
}
