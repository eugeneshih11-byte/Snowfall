using System;
using System.Net;
using System.Net.Sockets;

// Fixed length SnowLink packets over a single non-blocking stream. UDP
// remains the first choice. Both transports use the same authenticated
// packet format, session, sequence numbers and delivery acknowledgements.
internal sealed partial class SnowLink
{
    Socket listener,
        stream;
    IAsyncResult connecting;
    IPEndPoint streamRemote;
    bool streamVerified,
        listenerUnavailable;
    long began,
        nextConnect,
        streamSeen,
        observedAt;
    string observed;
    readonly byte[] partialPacket = new byte[PacketBytes];
    readonly byte[] writes = new byte[PacketBytes * 12];
    int filled,
        queued;
    internal string Transport
    {
        get { return Paired ? (streamVerified ? "TCP" : "UDP") : ""; }
    }
    internal string Diagnosis
    {
        get
        {
            if (!Running || Paired)
                return null;
            long now = watch.ElapsedMilliseconds;
            if (observed != null && now - observedAt < 5000)
                return observed;
            if (now - began < 3500)
                return null;
            if (listenerUnavailable)
                return UiLanguage.Text("TCP 備援埠無法使用，目前使用 UDP。請確認兩台都選對網路。");
            if (Side > 0)
                return peer == null
                    ? UiLanguage.Text(
                        "尚未收到右機的配對請求。右機請選「本機在右邊」並加入。兩台更新後可自動改用 TCP。"
                    )
                    : UiLanguage.Text("已指定右機，尚未配對。請核對右機 IP，或清空指定地址再試。");
            if (streamRemote != null)
                return UiLanguage.Text(
                    "已接通 TCP，正在等左機驗證。請確認兩台都使用新版和同一組配對碼。"
                );
            return UiLanguage.Text(
                "尚未收到左機回覆。請核對左機 IP、網卡及防火牆。兩台也可改用同一個虛擬區網。"
            );
        }
    }

    void Observe(string message, long now)
    {
        observed = message;
        observedAt = now;
    }

    bool AllowedRemote(IPAddress address)
    {
        return IPAddress.IsLoopback(BoundAddress)
            ? IPAddress.IsLoopback(address)
            : LocalNetwork(address) && !address.Equals(BoundAddress);
    }

    partial void ResetTransport();

    partial void FilterDatagram(ref bool skip);

    void BeginFallback()
    {
        observed = null;
        ResetTransport();
        listenerUnavailable = false;
        began = watch.ElapsedMilliseconds;
        nextConnect = began + 1250;
        if (Side < 0)
            return;
        try
        {
            listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.ExclusiveAddressUse = true;
            listener.Bind(new IPEndPoint(BoundAddress, BoundPort));
            listener.Listen(3);
            listener.Blocking = false;
        }
        catch (SocketException)
        {
            listenerUnavailable = true;
            if (listener != null)
                listener.Dispose();
            listener = null;
        }
    }

    void DropStream()
    {
        if (stream != null)
            stream.Dispose();
        stream = null;
        connecting = null;
        streamRemote = null;
        queued = filled = 0;
        if (streamVerified)
        {
            acknowledged = false;
            nextHello = 0;
            remoteId = 0;
            ResetRoute();
        }
        streamVerified = false;
        nextConnect = watch.ElapsedMilliseconds + 1000;
    }

    void EndFallback()
    {
        DropStream();
        if (listener != null)
            listener.Dispose();
        listener = null;
        observed = null;
        ResetTransport();
    }

    void DrainWrites()
    {
        if (queued == 0 || streamRemote == null)
            return;
        SocketError code;
        int n = stream.Send(writes, 0, queued, SocketFlags.None, out code);
        if (code == SocketError.WouldBlock)
            return;
        if (code != SocketError.Success || n <= 0)
        {
            DropStream();
            return;
        }
        queued -= n;
        if (queued > 0)
            Buffer.BlockCopy(writes, n, writes, 0, queued);
    }

    void WriteStream(byte[] packet)
    {
        if (streamRemote == null)
            return;
        try
        {
            if (queued + packet.Length > writes.Length)
            {
                DropStream();
                return;
            }
            Buffer.BlockCopy(packet, 0, writes, queued, packet.Length);
            queued += packet.Length;
            DrainWrites();
        }
        catch (SocketException)
        {
            DropStream();
        }
    }

    void ServiceStream(long now)
    {
        try
        {
            if (
                stream != null
                && (
                    now - streamSeen > (streamVerified ? 2100 : 3200) || (!streamVerified && Paired)
                )
            )
                DropStream();
            if (stream == null)
            {
                if (Paired)
                    return;
                if (Side > 0)
                {
                    if (listener == null || !listener.Poll(0, SelectMode.SelectRead))
                        return;
                    stream = listener.Accept();
                }
                else
                {
                    if (now < nextConnect || peer == null)
                        return;
                    stream = new Socket(
                        AddressFamily.InterNetwork,
                        SocketType.Stream,
                        ProtocolType.Tcp
                    );
                    stream.Bind(new IPEndPoint(BoundAddress, 0));
                    connecting = stream.BeginConnect(peer, null, null);
                }
                streamSeen = now;
            }
            if (connecting != null)
            {
                if (!connecting.IsCompleted)
                    return;
                stream.EndConnect(connecting);
                connecting = null;
            }
            if (streamRemote == null)
            {
                var source = (IPEndPoint)stream.RemoteEndPoint;
                if (
                    !AllowedRemote(source.Address)
                    || peer != null && !peer.Address.Equals(source.Address)
                )
                {
                    DropStream();
                    return;
                }
                // TCP uses an ephemeral source port. The association still
                // identifies the other machine by its fixed SnowLink port.
                streamRemote = new IPEndPoint(
                    source.Address,
                    peerPort == 0 ? source.Port : peerPort
                );
                stream.Blocking = false;
                stream.NoDelay = true;
                if (Side < 0)
                    nextHello = 0;
            }
            DrainWrites();
            for (int i = 0; i < 24 && stream != null; i++)
            {
                SocketError code;
                int n = stream.Receive(
                    partialPacket,
                    filled,
                    PacketBytes - filled,
                    SocketFlags.None,
                    out code
                );
                if (code == SocketError.WouldBlock)
                    break;
                if (code != SocketError.Success || n <= 0)
                {
                    DropStream();
                    return;
                }
                filled += n;
                if (filled < PacketBytes)
                    continue;
                Buffer.BlockCopy(partialPacket, 0, buffer, 0, PacketBytes);
                filled = 0;
                Receive(streamRemote, now, true);
                if (!streamVerified)
                {
                    DropStream();
                    return;
                }
            }
        }
        catch (SocketException)
        {
            DropStream();
        }
    }
}
