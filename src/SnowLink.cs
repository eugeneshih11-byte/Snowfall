using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// All lengths and speeds use desktop DIPs. Only the Y position and depth
// are relative to the receiving screen. Inset is local to the test launcher.
[StructLayout(LayoutKind.Sequential)]
internal struct Flight {
    public float y,r,vx,vy,spin,angle,loose,z,vz,wx,wy,inset;
    public bool Valid(int direction){
        return direction*vx>=24&&Math.Abs(vx)<=2300&&Math.Abs(vy)<=4200&&
               y>=-6&&y<=1.02f&&r>=1&&r<=98&&Math.Abs(spin)<=2000&&Math.Abs(angle)<=7&&
               loose>=0&&loose<=4000000&&z>=0&&z<=1&&Math.Abs(vz)<=2000&&
               Math.Abs(wx)<=2000&&Math.Abs(wy)<=2000&&inset==0;
    }
    public void Write(BinaryWriter w){
        w.Write(y);w.Write(r);w.Write(vx);w.Write(vy);w.Write(spin);w.Write(angle);
        w.Write(loose);w.Write(z);w.Write(vz);w.Write(wx);w.Write(wy);
    }
    public static Flight Read(BinaryReader b){
        return new Flight{y=b.ReadSingle(),r=b.ReadSingle(),vx=b.ReadSingle(),vy=b.ReadSingle(),
            spin=b.ReadSingle(),angle=b.ReadSingle(),loose=b.ReadSingle(),z=b.ReadSingle(),
            vz=b.ReadSingle(),wx=b.ReadSingle(),wy=b.ReadSingle()};
    }
}
internal sealed class LinkAddress {
    public IPAddress IP;
    public string Label;
    public int Rank;
    public override string ToString(){return IP+"   "+Label;}
}

// Two peers, one authenticated UDP association. No broadcasts, remote input,
// files, account identifiers or desktop pixels. The pairing secret stays local.
internal sealed class SnowLink : IDisposable {
    internal const int Port=48762;
    const uint Magic=0x314C4653;
    const byte Hello=1,Transfer=2,Receipt=3,Bye=4;
    const int BodyBytes=84, PacketBytes=BodyBytes+32;
    const string Alphabet="23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    readonly Stopwatch watch=Stopwatch.StartNew();
    readonly byte[] buffer=new byte[PacketBytes+1];
    readonly Queue<Flight> arriving=new Queue<Flight>();
    readonly object sync=new object();
    readonly Queue<Flight> outgoing=new Queue<Flight>();
    sealed class Pending {public Flight Shot; public long Id,Until,Next;}
    readonly List<Pending> pending=new List<Pending>();
    Socket socket;
    HMACSHA256 mac;
    IPEndPoint peer;
    int peerPort,epoch;
    long localId,remoteId,serial,nextBall,highest,topBall,lastSeen,nextHello;
    ulong window;
    bool acknowledged,playing,peerPlaying;
    public int Side{get;private set;}
    public bool Running{get{return socket!=null;}}
    public bool Paired{get{return Running&&acknowledged&&watch.ElapsedMilliseconds-lastSeen<1800;}}
    public bool PeerPlaying{get{return peerPlaying;}}
    public string Peer{get{return peer==null?"":peer.Address.ToString();}}
    public string Invitation{get;private set;}
    public int Sent{get;private set;}
    public int Received{get;private set;}
    public int Unconfirmed{get;private set;}
    public Flight LastFlight{get;private set;}
    public bool LastInbound{get;private set;}
    public string Error{get;private set;}
    public volatile int Route;
    internal int BoundPort{get{return ((IPEndPoint)socket.LocalEndPoint).Port;}}
    internal IPAddress BoundAddress{get{return ((IPEndPoint)socket.LocalEndPoint).Address;}}
    public static bool LocalNetwork(IPAddress ip){
        if(ip==null||ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        var a=ip.GetAddressBytes();
        return a[0]==10||(a[0]==192&&a[1]==168)||(a[0]==172&&a[1]>=16&&a[1]<=31)||
               (a[0]==100&&a[1]>=64&&a[1]<=127)||(a[0]==169&&a[1]==254);
    }
    public static List<LinkAddress> Addresses(){
        var list=new List<LinkAddress>();
        try{
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up)continue;
                var props=nic.GetIPProperties();
                foreach(var u in props.UnicastAddresses)if(LocalNetwork(u.Address)){
                    int rank=props.GatewayAddresses.Count>0?0:nic.Name.IndexOf("Tailscale",StringComparison.OrdinalIgnoreCase)>=0?1:2;
                    list.Add(new LinkAddress{IP=u.Address,Label=nic.Name,Rank=rank});
                }
            }
        }catch(NetworkInformationException){}
        list.Sort(delegate(LinkAddress a,LinkAddress b){return a.Rank.CompareTo(b.Rank);});return list;
    }
    public static IPAddress ParseAddress(string input){
        IPAddress ip;string text=input.Trim();
        if(!IPAddress.TryParse(text,out ip)||ip.ToString()!=text||!LocalNetwork(ip))
            throw new ArgumentException("請填區域網路或虛擬區網的 IPv4 位址。");
        return ip;
    }
    // The optional address box accepts copied invitations (including ones
    // truncated by the old box). Never adopt the other host's secret here.
    internal static IPAddress PeerAddress(string input){
        string s=(input??"").Trim();
        int separator=s.IndexOf('/');
        if(separator>=0)s=s.Substring(0,separator);
        try{return ParseAddress(s);}
        catch(ArgumentException){throw new ArgumentException("請填右機「本機網路」顯示的 IPv4 位址。配對碼要在右機輸入。");}
    }
    static byte[] RandomBytes(int length){
        var data=new byte[length];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(data);return data;
    }
    internal static string NewKey(){
        var s=new StringBuilder();
        foreach(byte n in RandomBytes(20))s.Append(Alphabet[n&31]);
        return s.ToString();
    }
    internal static string FormatKey(string key){
        return key.Insert(16,"-").Insert(12,"-").Insert(8,"-").Insert(4,"-");
    }
    internal static string Normalize(string key){
        string value=key.Replace("-","").Replace(" ","").Trim().ToUpperInvariant();
        if(value.Length!=20||value.Trim(Alphabet.ToCharArray()).Length!=0)
            throw new ArgumentException("請貼上左機的完整配對碼，包含 IP 和 20 個英數字。");
        return value;
    }
    public void Create(IPAddress local,string optionalPeer){
        IPAddress other=String.IsNullOrWhiteSpace(optionalPeer)?null:PeerAddress(optionalPeer);
        Start(local,other,1,NewKey(),Port,Port,false);
    }
    public void Join(IPAddress local,string invitation){
        string[] parts=invitation.Trim().Split('/');
        if(parts.Length!=2)throw new ArgumentException("請貼上左機的完整配對碼，包含 IP 和斜線。");
        Start(local,ParseAddress(parts[0]),-1,Normalize(parts[1]),Port,Port,false);
    }
    public void AimAt(string address){
        if(!Running||Side!=1||Paired)return;
        IPAddress other=PeerAddress(address);
        if(other.Equals(((IPEndPoint)socket.LocalEndPoint).Address))throw new ArgumentException("請填右邊那台電腦的 IP。");
        peer=new IPEndPoint(other,peerPort);remoteId=0;acknowledged=false;nextHello=0;
    }
    internal void Start(IPAddress local,IPAddress other,int side,string key,int localPort,int partnerPort,bool test){
        if((side!=1&&side!=-1)||(side==-1&&other==null))throw new ArgumentException("請先選擇左右位置。");
        if(test){
            if(!IPAddress.IsLoopback(local)||other!=null&&!IPAddress.IsLoopback(other))throw new ArgumentException("test endpoints");
        }else if(!LocalNetwork(local)||(other!=null&&(!LocalNetwork(other)||other.Equals(local))))
            throw new ArgumentException("請選擇不同電腦的區網 IP。");
        key=Normalize(key);
        Dispose();Error=null;
        var next=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        try{
            next.ExclusiveAddressUse=true;
            next.Bind(new IPEndPoint(local,localPort));next.Blocking=false;
            mac=new HMACSHA256(Encoding.ASCII.GetBytes(key));
            localId=BitConverter.ToInt64(RandomBytes(8),0)|1;
        }catch{next.Dispose();if(mac!=null){mac.Dispose();mac=null;}throw;}
        Side=side;peerPort=partnerPort;
        peer=other==null?null:new IPEndPoint(other,peerPort);
        Invitation=(side==1?local:other)+"/"+FormatKey(key);
        Sent=Received=Unconfirmed=0;serial=nextBall=highest=topBall=nextHello=remoteId=0;window=0;
        LastFlight=new Flight();LastInbound=false;
        acknowledged=peerPlaying=false;playing=true;socket=next;
    }
    void Transmit(byte kind,long id,Flight shot){
        if(socket==null||peer==null)return;
        byte[] packet=new byte[PacketBytes];
        using(var w=new BinaryWriter(new MemoryStream(packet))){
            w.Write(Magic);w.Write(kind);w.Write((sbyte)Side);w.Write((byte)(playing?1:0));w.Write((byte)0);
            w.Write(localId);w.Write(remoteId);w.Write(++serial);w.Write(id);shot.Write(w);
        }
        Buffer.BlockCopy(mac.ComputeHash(packet,0,BodyBytes),0,packet,BodyBytes,32);
        try{socket.SendTo(packet,peer);}
        catch(SocketException e){
            if(e.SocketErrorCode!=SocketError.WouldBlock&&e.SocketErrorCode!=SocketError.ConnectionReset)
                Error="傳送失敗，請確認兩台的網路和 IP。";
        }
    }
    bool Authentic(){
        byte[] expected=mac.ComputeHash(buffer,0,BodyBytes);
        int diff=0;
        for(int i=0;i<32;i++)diff|=expected[i]^buffer[BodyBytes+i];
        return diff==0;
    }
    bool Known(long id){
        if(id>topBall)return false;
        long gap=topBall-id;
        return gap>=64||(window&(1UL<<(int)gap))!=0;
    }
    void Remember(long id){
        if(id>topBall){
            long shift=id-topBall;window=shift>=64?0:window<<(int)shift;topBall=id;
        }
        window|=1UL<<(int)(topBall-id);
    }
    void Receive(IPEndPoint from,long now){
        if((from.Port!=peerPort&&!(peerPort==0&&IPAddress.IsLoopback(from.Address)))||peer!=null&&!peer.Equals(from)||
           (!LocalNetwork(from.Address)&&!IPAddress.IsLoopback(from.Address))||!Authentic())return;
        using(var r=new BinaryReader(new MemoryStream(buffer,0,BodyBytes,false))){
            if(r.ReadUInt32()!=Magic)return;
            byte kind=r.ReadByte();
            if(kind<Hello||kind>Bye||r.ReadSByte()!=-Side)return;
            byte active=r.ReadByte();if(active>1||r.ReadByte()!=0)return;
            long sender=r.ReadInt64(),target=r.ReadInt64(),seq=r.ReadInt64(),id=r.ReadInt64();
            if(sender==0||sender==localId||seq<=0||(target!=localId&&!(target==0&&kind==Hello)))return;
            if(remoteId!=sender){
                if(kind!=Hello||(remoteId!=0&&(Paired||target!=0)))return;
                ResetRoute();peer=from;peerPort=from.Port;remoteId=sender;
                highest=0;topBall=0;window=0;acknowledged=false;
            }
            if(seq<=highest)return;
            highest=seq;
            if(target==0){Transmit(Hello,0,new Flight());return;}
            if(kind==Bye){ResetRoute();acknowledged=false;nextHello=now+350;return;}
            bool first=!acknowledged;
            acknowledged=true;lastSeen=now;peerPlaying=active!=0;Error=null;
            if(first)Transmit(Hello,0,new Flight());
            if(id<=0)return;
            if(kind==Receipt){
                for(int i=0;i<pending.Count;i++)if(pending[i].Id==id){
                    LastFlight=pending[i].Shot;LastInbound=false;
                    pending.RemoveAt(i);Sent++;break;
                }
            }else if(kind==Transfer){
                var shot=Flight.Read(r);
                if(!shot.Valid(-Side))return;
                if(!Known(id)){
                    if(!playing||arriving.Count>=16)return;
                    Remember(id);arriving.Enqueue(shot);Received++;
                    LastFlight=shot;LastInbound=true;
                }
                Transmit(Receipt,id,new Flight());
            }
        }
    }
    void ResetRoute(){
        lock(sync){Route=0;Unconfirmed+=outgoing.Count;outgoing.Clear();}
        Unconfirmed+=pending.Count;pending.Clear();
    }
    // The native worker never calls sockets or WPF. A changing route token
    // prevents an old scene from delivering a throw to a newly paired device.
    public bool Depart(Flight f,int route){
        if(route==0||!f.Valid(Math.Sign(route)))return false;
        lock(sync){
            if(route!=Route||outgoing.Count>=16)return false;
            outgoing.Enqueue(f);return true;
        }
    }
    public bool Take(out Flight shot){
        if(arriving.Count>0){shot=arriving.Dequeue();return true;}
        shot=new Flight();return false;
    }
    public void Pump(bool ready){
        if(socket==null)return;
        long now=watch.ElapsedMilliseconds;
        if(playing!=ready){playing=ready;nextHello=0;}
        // Bounded work per desktop refresh, including on a busy network.
        for(int i=0;i<24;i++){
            try{
                if(!socket.Poll(0,SelectMode.SelectRead))break;
                EndPoint from=new IPEndPoint(IPAddress.Any,0);
                int n=socket.ReceiveFrom(buffer,ref from);
                if(n==PacketBytes)Receive((IPEndPoint)from,now);
            }catch(SocketException e){
                if(e.SocketErrorCode==SocketError.MessageSize)continue;
                if(e.SocketErrorCode==SocketError.NetworkDown||e.SocketErrorCode==SocketError.NetworkUnreachable)
                    Error="網路暫時無法使用，請確認連線。";
                break;
            }
        }
        if(now>=nextHello){Transmit(Hello,0,new Flight());nextHello=now+(Paired?330:450);}
        lock(sync){
            if(!Paired||!playing||!peerPlaying)Route=0;
            else if(Route==0)Route=Side*(++epoch);
        }
        Flush();
    }
    // Send a collision in the same UI tick instead of waiting for the next
    // redraw. Only the UI thread owns the UDP socket and acknowledgement list.
    public void Flush(){
        if(socket==null)return;
        long now=watch.ElapsedMilliseconds;
        lock(sync){
            while(outgoing.Count>0){
                Flight shot=outgoing.Dequeue();
                if(pending.Count>=24){Unconfirmed++;continue;}
                pending.Add(new Pending{Shot=shot,Id=++nextBall,Until=now+2200});
            }
        }
        for(int i=pending.Count-1;i>=0;i--){
            var p=pending[i];
            if(p.Until<=now){pending.RemoveAt(i);Unconfirmed++;continue;}
            if(p.Next>now||!Paired||!peerPlaying)continue;
            Transmit(Transfer,p.Id,p.Shot);p.Next=now+110;
        }
    }
    public void Dispose(){
        if(socket!=null){
            Transmit(Bye,0,new Flight());
            socket.Close();socket=null;
        }
        if(mac!=null){mac.Dispose();mac=null;}
        ResetRoute();arriving.Clear();peer=null;Invitation=null;acknowledged=false;Error=null;
    }
}
