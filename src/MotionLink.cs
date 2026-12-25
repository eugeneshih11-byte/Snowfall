using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// One data channel, one selected interface. No media tracks, ICE servers,
// cloud signaling or relay. The phone submits its answer to the LAN listener.
internal sealed class MotionLink : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct Config
    {
        public IntPtr servers;
        public int count;
        public IntPtr proxy;
        public string bind;
        public int certificate;
        public IntPtr pem,
            key,
            passphrase;
        public int policy;
        public byte tcp,
            mux,
            manual,
            media;
        public ushort first,
            last;
        public int mtu,
            max;
        public byte skipVerification;
    }

    const string DLL = "datachannel.dll";

    [DllImport(DLL)]
    static extern int rtcCreatePeerConnection(ref Config config);

    [DllImport(DLL)]
    static extern int rtcCreateDataChannel(int pc, string name);

    [DllImport(DLL)]
    static extern int rtcSetLocalDescription(int pc, string type);

    [DllImport(DLL)]
    static extern int rtcGetLocalDescription(int pc, StringBuilder s, int length);

    [DllImport(DLL)]
    static extern int rtcSetRemoteDescription(int pc, string s, string type);

    [DllImport(DLL)]
    static extern int rtcGetBufferedAmount(int id);

    [DllImport(DLL)]
    static extern int rtcReceiveMessage(int id, byte[] buffer, ref int length);

    [DllImport(DLL)]
    static extern int rtcSendMessage(int id, byte[] buffer, int length);

    [DllImport(DLL)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool rtcIsOpen(int id);

    [DllImport(DLL)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool rtcIsClosed(int id);

    [DllImport(DLL)]
    static extern int rtcDeleteDataChannel(int id);

    [DllImport(DLL)]
    static extern int rtcDeletePeerConnection(int id);

    readonly string ticket,
        remote,
        local;
    readonly uint client;
    readonly Func<byte[], byte[]> exchange;
    readonly Stopwatch elapsed = Stopwatch.StartNew();
    volatile bool stop,
        done;
    volatile string offer,
        answer;
    internal volatile bool Active;

    // Only fixed reason codes cross the network. Never include paths, SDP or exceptions.
    internal string Failure => failure;
    internal volatile bool Paused;
    volatile string failure;

    internal static string Describe(string code)
    {
        switch (code)
        {
            case "missing":
                return UiLanguage.Text("缺少 datachannel.dll，請完整解壓縮 Windows x64 版。");
            case "dependency":
                return UiLanguage.Text(
                    "無法載入體感相依項目，請安裝或修復 Visual C++ v14 x64，並確認解壓完整。"
                );
            case "format":
                return UiLanguage.Text("體感元件格式或架構不符，請重新解壓縮 Windows x64 版。");
            case "version":
                return UiLanguage.Text("體感元件版本不相容，請從同一份 ZIP 重新解壓縮。");
            case "connection":
                return UiLanguage.Text("體感連線未建立，請檢查區網與防火牆。仍可用觸控互丟。");
            default:
                return null;
        }
    }

    internal MotionLink(IPAddress here, IPAddress peer, uint id, Func<byte[], byte[]> exchange)
    {
        local = here.ToString();
        remote = peer.ToString();
        client = id;
        this.exchange = exchange;
        var token = new byte[16];
        using (var rng = RandomNumberGenerator.Create())
            rng.GetBytes(token);
        ticket = BitConverter.ToString(token).Replace("-", "").ToLowerInvariant();
        new Thread(Run) { IsBackground = true, Name = "Snowfall motion link" }.Start();
    }

    public void Dispose()
    {
        stop = true;
    }

    internal byte[] Offer()
    {
        while (!stop && !done && offer == null && elapsed.ElapsedMilliseconds < 2100)
            Thread.Sleep(14);
        if (done || stop || offer == null)
            return null;
        return Encoding.ASCII.GetBytes(ticket + "\n" + offer);
    }

    internal bool Answer(string code, IPAddress from, byte[] input)
    {
        if (
            code != ticket
            || remote != from.ToString()
            || stop
            || done
            || answer != null
            || elapsed.ElapsedMilliseconds > 60000
        )
            return false;
        if (input.Length < 100 || input.Length > 4096)
            return false;
        foreach (byte b in input)
            if ((b < 32 && b != 10 && b != 13) || b > 126)
                return false;
        string s = Encoding.ASCII.GetString(input);
        if (
            !s.StartsWith("v=0")
            || !s.Contains("webrtc-datachannel")
            || !s.Contains("a=fingerprint:sha-256 ")
            || !s.Contains("a=ice-pwd:")
            || !s.Contains("a=ice-ufrag:")
        )
            return false;
        // Only the browser's authenticated, observed address may be a peer.
        // Browsers using mDNS can initiate ICE towards our numeric offer.
        var filtered = new StringBuilder();
        int media = 0;
        foreach (var raw in s.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line == "a=end-of-candidates")
                continue;
            if (line.Contains("\r") || line.Length > 512 || line.Contains("remote-candidates:"))
                return false;
            if (line.StartsWith("m="))
            {
                if (!line.StartsWith("m=application ") || ++media > 1)
                    return false;
            }
            if (line.StartsWith("a=candidate:"))
            {
                var fields = line.Split(' ');
                int port;
                if (
                    fields.Length < 8
                    || fields[4] != remote
                    || fields[2].ToLowerInvariant() != "udp"
                    || fields[7] != "host"
                    || !int.TryParse(fields[5], out port)
                    || port < 1024
                    || port > 65535
                )
                    continue;
                line = String.Join(" ", fields, 0, 8);
            }
            filtered.Append(line).Append("\r\n");
        }
        if (media != 1)
            return false;
        answer = filtered.ToString();
        return true;
    }

    void Run()
    {
        try
        {
            RunChannel();
        }
        catch (DllNotFoundException)
        {
            failure = "dependency";
        }
        catch (EntryPointNotFoundException)
        {
            failure = "version";
        }
        catch (BadImageFormatException)
        {
            failure = "format";
        }
        finally
        {
            if (!stop && offer == null && failure == null)
                failure = "connection";
            Active = false;
            done = true;
        }
    }

    void RunChannel()
    {
        int pc = -1,
            channel = -1;
        try
        {
            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, DLL)))
            {
                failure = "missing";
                return;
            }
            var cfg = new Config
            {
                bind = local,
                manual = 1,
                max = 1024,
            };
            pc = rtcCreatePeerConnection(ref cfg);
            if (pc < 0)
                return;
            channel = rtcCreateDataChannel(pc, "snow");
            if (channel < 0 || rtcSetLocalDescription(pc, "offer") < 0)
                return;
            var s = new StringBuilder(4000);
            while (!stop && elapsed.ElapsedMilliseconds < 2000)
            {
                s.Length = 0;
                if (
                    rtcGetLocalDescription(pc, s, s.Capacity) > 0
                    && s.ToString().Contains("a=end-of-candidates")
                )
                {
                    string description = s.ToString();
                    if (!description.Contains(" " + local + " "))
                        return;
                    foreach (string line in description.Split('\n'))
                        if (line.StartsWith("a=candidate:") && !line.Contains(" " + local + " "))
                            return;
                    offer = description;
                    break;
                }
                Thread.Sleep(15);
            }
            if (offer == null)
                return;
            while (!stop && answer == null && elapsed.ElapsedMilliseconds < 60000)
                Thread.Sleep(25);
            if (stop || answer == null || rtcSetRemoteDescription(pc, answer, "answer") < 0)
                return;
            var data = new byte[64];
            var watch = Stopwatch.StartNew();
            while (!stop && !rtcIsOpen(channel) && watch.ElapsedMilliseconds < 16000)
                Thread.Sleep(20);
            watch.Restart();
            while (
                !stop
                && rtcIsOpen(channel)
                && !rtcIsClosed(channel)
                && watch.ElapsedMilliseconds < 18000
            )
            {
                int length = 64;
                int rc = rtcReceiveMessage(channel, data, ref length);
                if (rc == -3)
                {
                    Thread.Sleep(Paused ? 100 : 10);
                    continue;
                }
                if (
                    rc < 0
                    || length != 64
                    || BitConverter.ToUInt32(data, 4) != client
                    || rtcGetBufferedAmount(channel) > 2048
                )
                    return;
                byte[] reply = exchange(data);
                if (reply == null || rtcSendMessage(channel, reply, reply.Length) < 0)
                    return;
                Active = true;
                watch.Restart();
                Thread.Sleep(8);
            }
        }
        finally
        {
            try
            {
                if (channel >= 0)
                    rtcDeleteDataChannel(channel);
            }
            finally
            {
                if (pc >= 0)
                    rtcDeletePeerConnection(pc);
            }
        }
    }
}
