using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

internal sealed class LinkAddress
{
    public IPAddress IP;
    public IPAddress Mask;
    public string Label;
    public int Rank;

    public bool Matches(IPAddress address)
    {
        if (Mask == null || address == null || IP.Equals(address))
            return false;
        byte[] x = IP.GetAddressBytes(),
            y = address.GetAddressBytes(),
            m = Mask.GetAddressBytes();
        if (x.Length != 4 || y.Length != 4 || m.Length != 4)
            return false;
        bool masked = false;
        for (int i = 0; i < 4; i++)
        {
            if ((x[i] & m[i]) != (y[i] & m[i]))
                return false;
            if (m[i] != 0)
                masked = true;
        }
        return masked;
    }

    public override string ToString()
    {
        return IP + "   " + Label;
    }
}

// Two peers, one authenticated association. No broadcasts, remote input,
// files, account identifiers or desktop pixels. The pairing secret stays local.
internal sealed partial class SnowLink : IDisposable, ISnowballTransport
{
    internal const int Port = 48762;
    const uint Magic = 0x314C4653;
    const byte Hello = 1,
        Transfer = 2,
        Receipt = 3,
        Bye = 4;
    const int BodyBytes = 84,
        PacketBytes = BodyBytes + 32;
    const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly byte[] buffer = new byte[PacketBytes + 1];
    readonly ArrivalPacer peerPacer = new ArrivalPacer();
    readonly Queue<Flight> arriving = new Queue<Flight>();
    readonly object sync = new object();
    readonly Queue<Flight> outgoing = new Queue<Flight>();

    sealed class Pending
    {
        public Flight Shot;
        public long Id,
            Until,
            Next;
    }

    readonly List<Pending> pending = new List<Pending>();
    Socket socket;
    HMACSHA256 mac;
    IPEndPoint peer;
    int peerPort,
        epoch;
    long localId,
        remoteId,
        serial,
        nextBall,
        highest,
        topBall,
        lastSeen,
        nextHello;
    ulong window;
    bool acknowledged,
        playing,
        peerPlaying;
    public int Side { get; private set; }

    // A session's initiator remains fixed. A signed hello advertises the
    // current layout revision separately, so either end can swap monitors.
    // Old clients send zero and keep their original left/right ordering.
    long layout = 2;
    public bool CanReorder { get; private set; }
    public Action<int> OnRemoteReorder;
    public int Seat
    {
        get { return (layout & 1) == 0 ? Side : -Side; }
    }

    public bool SwapScreens()
    {
        if (!Paired || !CanReorder || layout >= Int32.MaxValue)
            return false;
        ChangeLayout(layout + 1);
        return true;
    }

    void ChangeLayout(long revision)
    {
        layout = revision;
        nextHello = 0;
        ResetRoute();
    }

    public bool Running
    {
        get { return socket != null; }
    }
    public bool Paired
    {
        get { return Running && acknowledged && watch.ElapsedMilliseconds - lastSeen < 1800; }
    }
    public bool PeerPlaying
    {
        get { return peerPlaying; }
    }
    public string Peer
    {
        get { return peer == null ? "" : peer.Address.ToString(); }
    }
    public string Invitation { get; private set; }
    public int Sent { get; private set; }
    public int Received { get; private set; }
    public int Unconfirmed { get; private set; }
    public Flight LastFlight { get; private set; }
    public bool LastInbound { get; private set; }
    public string Error { get; private set; }
    public volatile int Route;
    internal readonly PhoneLink Phone = new PhoneLink();
    public ExitRoutes Exits => new ExitRoutes(Route, Phone.Route);
    internal bool ComputerEdgeOpen => Route != 0 && Exits.For(Route) == Route;
    internal int BoundPort
    {
        get { return ((IPEndPoint)socket.LocalEndPoint).Port; }
    }
    internal IPAddress BoundAddress
    {
        get { return ((IPEndPoint)socket.LocalEndPoint).Address; }
    }

    public static bool LocalNetwork(IPAddress ip)
    {
        if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork)
            return false;
        var a = ip.GetAddressBytes();
        return a[0] == 10
            || (a[0] == 192 && a[1] == 168)
            || (a[0] == 172 && a[1] >= 16 && a[1] <= 31)
            || (a[0] == 100 && a[1] >= 64 && a[1] <= 127)
            || (a[0] == 169 && a[1] == 254);
    }

    public static List<LinkAddress> Addresses()
    {
        var list = new List<LinkAddress>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                    continue;
                var props = nic.GetIPProperties();
                foreach (var u in props.UnicastAddresses)
                    if (LocalNetwork(u.Address))
                    {
                        int rank =
                            props.GatewayAddresses.Count > 0 ? 0
                            : nic.Name.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0
                                ? 1
                            : 2;
                        list.Add(
                            new LinkAddress
                            {
                                IP = u.Address,
                                Mask = u.IPv4Mask,
                                Label = nic.Name,
                                Rank = rank,
                            }
                        );
                    }
            }
        }
        catch (NetworkInformationException) { }
        list.Sort(
            delegate(LinkAddress a, LinkAddress b)
            {
                return a.Rank.CompareTo(b.Rank);
            }
        );
        return list;
    }

    public static IPAddress ParseAddress(string input)
    {
        IPAddress ip;
        string text = input.Trim();
        if (!IPAddress.TryParse(text, out ip) || ip.ToString() != text || !LocalNetwork(ip))
            throw new ArgumentException(UiLanguage.Text("請填區域網路或虛擬區網的 IPv4 位址。"));
        return ip;
    }

    public static LinkAddress ForInvitation(
        LinkAddress current,
        string value,
        List<LinkAddress> networks
    )
    {
        string[] parts = value.Normalize(NormalizationForm.FormKC).Trim().Split('/');
        if (parts.Length != 2)
            return current;
        IPAddress host = ParseAddress(parts[0]);
        LinkAddress match = null;
        foreach (var n in networks)
            if (n.IP.Equals(host))
                throw new ArgumentException(
                    UiLanguage.Text("這是本機的 IP。請貼上左邊那台電腦產生的配對碼。")
                );
        if (current != null && current.Matches(host))
            return current;
        foreach (var n in networks)
            if (n.Matches(host))
            {
                if (match != null)
                    return current;
                match = n;
            }
        return match ?? current;
    }

    // The optional address box accepts copied invitations (including ones
    // truncated by the old box). Never adopt the other host's secret here.
    internal static IPAddress PeerAddress(string input)
    {
        string s = (input ?? "").Trim();
        int separator = s.IndexOf('/');
        if (separator >= 0)
            s = s.Substring(0, separator);
        try
        {
            return ParseAddress(s);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException(
                UiLanguage.Text("請填右機「本機網路」顯示的 IPv4 位址。配對碼要在右機輸入。")
            );
        }
    }

    static byte[] RandomBytes(int length)
    {
        var data = new byte[length];
        using (var rng = RandomNumberGenerator.Create())
            rng.GetBytes(data);
        return data;
    }

    internal static string NewKey()
    {
        var s = new StringBuilder();
        foreach (byte n in RandomBytes(20))
            s.Append(Alphabet[n & 31]);
        return s.ToString();
    }

    internal static string FormatKey(string key)
    {
        return key.Insert(16, "-").Insert(12, "-").Insert(8, "-").Insert(4, "-");
    }

    internal static string Normalize(string key)
    {
        string value = key.Replace("-", "").Replace(" ", "").Trim().ToUpperInvariant();
        if (value.Length != 20 || value.Trim(Alphabet.ToCharArray()).Length != 0)
            throw new ArgumentException(
                UiLanguage.Text("請貼上左機的完整配對碼，包含 IP 和 20 個英數字。")
            );
        return value;
    }

    public void Create(IPAddress local, string optionalPeer)
    {
        IPAddress other = String.IsNullOrWhiteSpace(optionalPeer)
            ? null
            : PeerAddress(optionalPeer);
        Start(local, other, 1, NewKey());
    }

    public void Join(IPAddress local, string invitation)
    {
        string[] parts = invitation.Normalize(NormalizationForm.FormKC).Trim().Split('/');
        if (parts.Length != 2)
            throw new ArgumentException(
                UiLanguage.Text("請貼上左機的完整配對碼，包含 IP 和斜線。")
            );
        IPAddress host = ParseAddress(parts[0]);
        if (local.Equals(host))
            throw new ArgumentException(
                UiLanguage.Text("這是本機的配對碼。請在右機貼上左邊那台電腦產生的完整配對碼。")
            );
        Start(local, host, -1, Normalize(parts[1]));
    }

    public void AimAt(string address)
    {
        if (!Running || Side != 1 || Paired)
            return;
        IPAddress other = String.IsNullOrWhiteSpace(address) ? null : PeerAddress(address);
        if (other != null && other.Equals(BoundAddress))
            throw new ArgumentException(UiLanguage.Text("請填右邊那台電腦的 IP。"));
        DropStream();
        observed = null;
        began = watch.ElapsedMilliseconds;
        peer = other == null ? null : new IPEndPoint(other, peerPort);
        remoteId = 0;
        acknowledged = false;
        nextHello = 0;
    }

    void Start(IPAddress local, IPAddress other, int side, string key)
    {
        if (
            !LocalNetwork(local) || (other != null && (!LocalNetwork(other) || other.Equals(local)))
        )
            throw new ArgumentException(UiLanguage.Text("請選擇不同電腦的區網 IP。"));
        Open(local, other, side, key, Port, Port);
    }

    void Open(
        IPAddress local,
        IPAddress other,
        int side,
        string key,
        int localPort,
        int partnerPort
    )
    {
        if ((side != 1 && side != -1) || (side == -1 && other == null))
            throw new ArgumentException(UiLanguage.Text("請先選擇左右位置。"));
        key = Normalize(key);
        Dispose();
        Error = null;
        var next = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            next.ExclusiveAddressUse = true;
            next.Bind(new IPEndPoint(local, localPort));
            next.Blocking = false;
            mac = new HMACSHA256(Encoding.ASCII.GetBytes(key));
            localId = BitConverter.ToInt64(RandomBytes(8), 0) | 1;
        }
        catch
        {
            next.Dispose();
            if (mac != null)
            {
                mac.Dispose();
                mac = null;
            }
            throw;
        }
        Side = side;
        peerPort = partnerPort;
        peer = other == null ? null : new IPEndPoint(other, peerPort);
        Invitation = (side == 1 ? local : other) + "/" + FormatKey(key);
        Sent = Received = Unconfirmed = 0;
        serial = nextBall = highest = topBall = nextHello = remoteId = 0;
        window = 0;
        LastFlight = new Flight();
        LastInbound = false;
        acknowledged = peerPlaying = CanReorder = false;
        layout = 2;
        playing = true;
        socket = next;
        BeginFallback();
    }

    void Transmit(byte kind, long id, Flight shot)
    {
        if (socket == null || peer == null)
            return;
        byte[] packet = new byte[PacketBytes];
        using (var w = new BinaryWriter(new MemoryStream(packet)))
        {
            w.Write(Magic);
            w.Write(kind);
            w.Write((sbyte)Side);
            w.Write((byte)(playing ? 1 : 0));
            w.Write((byte)0);
            w.Write(localId);
            w.Write(remoteId);
            w.Write(++serial);
            w.Write(kind == Hello ? -layout : id);
            shot.Write(w);
        }
        Buffer.BlockCopy(mac.ComputeHash(packet, 0, BodyBytes), 0, packet, BodyBytes, 32);
        if (streamVerified || (kind == Hello && Side < 0 && streamRemote != null))
        {
            bool active = streamVerified;
            WriteStream(packet);
            if (active)
                return;
        }
        bool skip = false;
        FilterDatagram(ref skip);
        if (skip)
            return;
        try
        {
            socket.SendTo(packet, peer);
        }
        catch (SocketException e)
        {
            if (
                e.SocketErrorCode != SocketError.WouldBlock
                && e.SocketErrorCode != SocketError.ConnectionReset
            )
                Error = UiLanguage.Text("傳送失敗，請確認兩台的網路和 IP。");
        }
    }

    bool Authentic()
    {
        byte[] expected = mac.ComputeHash(buffer, 0, BodyBytes);
        int diff = 0;
        for (int i = 0; i < 32; i++)
            diff |= expected[i] ^ buffer[BodyBytes + i];
        return diff == 0;
    }

    bool Known(long id)
    {
        if (id > topBall)
            return false;
        long gap = topBall - id;
        return gap >= 64 || (window & (1UL << (int)gap)) != 0;
    }

    void Remember(long id)
    {
        if (id > topBall)
        {
            long shift = id - topBall;
            window = shift >= 64 ? 0 : window << (int)shift;
            topBall = id;
        }
        window |= 1UL << (int)(topBall - id);
    }

    void Receive(IPEndPoint from, long now, bool viaStream = false)
    {
        if (streamVerified && !viaStream)
            return;
        if (!AllowedRemote(from.Address) || BitConverter.ToUInt32(buffer, 0) != Magic)
            return;
        if (
            !viaStream
            && from.Port != peerPort
            && !(peerPort == 0 && IPAddress.IsLoopback(from.Address))
        )
            return;
        if (peer != null && !peer.Equals(from))
            return;
        // Hints only. An unverified hello never sets a peer, a session ID or
        // a usable route, and never receives a reply.
        if (buffer[4] == Hello && !Paired && unchecked((sbyte)buffer[5]) == Side)
        {
            Observe(
                UiLanguage.Text(
                    "兩邊選了相同位置。左機按「建立配對」，右機改選「本機在右邊」加入。"
                ),
                now
            );
            return;
        }
        if (!Authentic())
        {
            if (buffer[4] == Hello && !Paired)
                Observe(
                    UiLanguage.Text(
                        "收到連線請求，但配對碼不同。請在右機重新貼上左機目前的完整配對碼。"
                    ),
                    now
                );
            return;
        }
        using (var r = new BinaryReader(new MemoryStream(buffer, 0, BodyBytes, false)))
        {
            if (r.ReadUInt32() != Magic)
                return;
            byte kind = r.ReadByte();
            if (kind < Hello || kind > Bye || r.ReadSByte() != -Side)
                return;
            byte active = r.ReadByte();
            if (active > 1 || r.ReadByte() != 0)
                return;
            long sender = r.ReadInt64(),
                target = r.ReadInt64(),
                seq = r.ReadInt64(),
                id = r.ReadInt64();
            if (
                sender == 0
                || sender == localId
                || seq <= 0
                || (target != localId && !(target == 0 && kind == Hello))
            )
                return;
            if (remoteId != sender)
            {
                if (kind != Hello || (remoteId != 0 && (Paired || target != 0)))
                    return;
                ResetRoute();
                peer = from;
                peerPort = from.Port;
                remoteId = sender;
                highest = 0;
                topBall = 0;
                window = 0;
                acknowledged = false;
            }
            if (seq <= highest)
                return;
            if (viaStream)
            {
                streamVerified = true;
                streamSeen = now;
            }
            observed = null;
            highest = seq;
            if (kind == Hello)
            {
                CanReorder = id <= -2 && id >= -Int32.MaxValue;
                if (CanReorder && -id > layout)
                {
                    ChangeLayout(-id);
                    if (OnRemoteReorder != null)
                        OnRemoteReorder(Seat);
                }
                else if (!CanReorder && layout != 2)
                    ChangeLayout(2);
                else if (CanReorder && -id < layout)
                    nextHello = 0;
            }
            if (target == 0)
            {
                Transmit(Hello, 0, new Flight());
                return;
            }
            if (kind == Bye)
            {
                ResetRoute();
                acknowledged = false;
                nextHello = now + 350;
                return;
            }
            bool first = !acknowledged;
            acknowledged = true;
            lastSeen = now;
            peerPlaying = active != 0;
            Error = null;
            if (first)
                Transmit(Hello, 0, new Flight());
            if (id <= 0)
                return;
            if (kind == Receipt)
            {
                for (int i = 0; i < pending.Count; i++)
                    if (pending[i].Id == id)
                    {
                        LastFlight = pending[i].Shot;
                        LastInbound = false;
                        pending.RemoveAt(i);
                        Sent++;
                        break;
                    }
            }
            else if (kind == Transfer)
            {
                var shot = Flight.Read(r);
                if (!shot.Valid(-Seat))
                    return;
                if (!Known(id))
                {
                    if (!playing || arriving.Count >= 16 || !peerPacer.Admit(now))
                        return;
                    Remember(id);
                    arriving.Enqueue(shot);
                    Received++;
                    LastFlight = shot;
                    LastInbound = true;
                }
                Transmit(Receipt, id, new Flight());
            }
        }
    }

    void ResetRoute()
    {
        lock (sync)
        {
            Route = 0;
            Unconfirmed += outgoing.Count;
            outgoing.Clear();
        }
        Unconfirmed += pending.Count;
        pending.Clear();
    }

    // The native worker never calls sockets or WPF. A changing route token
    // prevents an old scene from delivering a throw to a newly paired device.
    public bool Depart(Flight f, int route)
    {
        if (route == 0 || !f.Valid(Math.Sign(route)))
            return false;
        if (route > 1000000 || route < -1000000)
            return Phone.Depart(f, route);
        lock (sync)
        {
            if (route != Route || Exits.For(f.vx) != route || outgoing.Count >= 16)
                return false;
            outgoing.Enqueue(f);
            return true;
        }
    }

    public bool Take(out Flight shot)
    {
        if (Phone.Take(out shot))
            return true;
        if (arriving.Count > 0)
        {
            shot = arriving.Dequeue();
            return true;
        }
        shot = new Flight();
        return false;
    }

    public void Pump(bool ready)
    {
        if (socket == null)
            return;
        long now = watch.ElapsedMilliseconds;
        if (playing != ready)
        {
            playing = ready;
            nextHello = 0;
        }
        ServiceStream(now);
        // Bounded work per desktop refresh, including on a busy network.
        for (int i = 0; i < 24; i++)
        {
            try
            {
                if (!socket.Poll(0, SelectMode.SelectRead))
                    break;
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n = socket.ReceiveFrom(buffer, ref from);
                if (n == PacketBytes)
                    Receive((IPEndPoint)from, now);
            }
            catch (SocketException e)
            {
                if (e.SocketErrorCode == SocketError.MessageSize)
                    continue;
                if (
                    e.SocketErrorCode == SocketError.NetworkDown
                    || e.SocketErrorCode == SocketError.NetworkUnreachable
                )
                    Error = UiLanguage.Text("網路暫時無法使用，請確認連線。");
                break;
            }
        }
        if (now >= nextHello)
        {
            Transmit(Hello, 0, new Flight());
            nextHello = now + (Paired ? 330 : 450);
        }
        lock (sync)
        {
            if (!Paired || !playing || !peerPlaying)
                Route = 0;
            else if (Route == 0)
                Route = Seat * (++epoch);
        }
        Flush();
    }

    // Send a collision in the same UI tick instead of waiting for the next
    // redraw. Only the UI thread owns the UDP socket and acknowledgement list.
    public void Flush()
    {
        if (socket == null)
            return;
        long now = watch.ElapsedMilliseconds;
        lock (sync)
        {
            while (outgoing.Count > 0)
            {
                Flight shot = outgoing.Dequeue();
                if (pending.Count >= 24)
                {
                    Unconfirmed++;
                    continue;
                }
                pending.Add(
                    new Pending
                    {
                        Shot = shot,
                        Id = ++nextBall,
                        Until = now + 2200,
                    }
                );
            }
        }
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var p = pending[i];
            if (p.Until <= now)
            {
                pending.RemoveAt(i);
                Unconfirmed++;
                continue;
            }
            if (p.Next > now || !Paired || !peerPlaying)
                continue;
            Transmit(Transfer, p.Id, p.Shot);
            if (!Paired)
                return;
            p.Next = now + 110;
        }
    }

    public void Dispose()
    {
        if (socket != null)
        {
            Transmit(Bye, 0, new Flight());
            EndFallback();
            socket.Close();
            socket = null;
        }
        if (mac != null)
        {
            mac.Dispose();
            mac = null;
        }
        ResetRoute();
        arriving.Clear();
        peer = null;
        Invitation = null;
        acknowledged = false;
        Error = null;
    }
}
