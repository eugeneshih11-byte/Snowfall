using System;
using System.Net;
using System.IO;
using System.Net.Sockets;
using System.Text;

partial class Drift {
    static byte[] PhonePacket(uint send,uint receipt,Flight shot){
        byte[] data=new byte[64];
        using(var w=new BinaryWriter(new MemoryStream(data))){
            w.Write(17);w.Write(51);w.Write(send);w.Write(receipt);shot.Write(w);
        }
        return data;
    }
    static byte[] PhoneRequest(Uri url,byte[] packet,string token,bool ok=true){
        using(var connection=new TcpClient()){
            connection.Connect(IPAddress.Loopback,url.Port);
            connection.ReceiveTimeout=3500;
            var stream=connection.GetStream();
            var head=(packet==null?"GET /":"POST /snow")+" HTTP/1.1\r\nHost: "+url.Authority+
               "\r\nOrigin: http://"+url.Authority+"\r\nX-Snowfall: "+token+
               "\r\nContent-Length: "+(packet==null?0:packet.Length)+"\r\n\r\n";
            var raw=Encoding.ASCII.GetBytes(head);stream.Write(raw,0,raw.Length);
            if(packet!=null)stream.Write(packet,0,packet.Length);
            var data=new MemoryStream();stream.CopyTo(data);
            string output=Encoding.ASCII.GetString(data.ToArray());
            RequireLink(output.StartsWith(ok?"HTTP/1.1 200":"HTTP/1.1 403"),"phone HTTP status");
            int offset=output.IndexOf("\r\n\r\n")+4;
            var body=new byte[data.Length-offset];Array.Copy(data.ToArray(),offset,body,0,body.Length);return body;
        }
    }
    static void VerifyPhones(){
        foreach(int sign in new[]{1,-1})foreach(bool volume in new[]{false,true}){
            using(var net=new SnowLink())using(var mobile=net.Phone){
                mobile.Place(sign);mobile.Tick(true,1);
                mobile.StartLoopback();
                var uri=new Uri(mobile.Url);string token=uri.Fragment.Substring(1);
                var empty=PhonePacket(0,0,new Flight());
                RequireLink(Encoding.UTF8.GetString(PhoneRequest(uri,null,"")).Contains("沿底部的雪"),"page");
                PhoneRequest(uri,empty,"invalid",false);
                RequireLink(!mobile.Connected&&net.ExitRoute==0,"untrusted client");
                var welcome=PhoneRequest(uri,empty,token);
                RequireLink(welcome.Length==64&&welcome[2]==1&&welcome[3]==1&&
                            (sbyte)welcome[1]==sign&&net.ExitRoute*sign>1000000,"phone hello");
                int route=net.ExitRoute;
                var field=LocalScreen(net,volume,800,442);
                try{
                    field.LaunchTrial();
                    byte[] state=null;
                    for(int i=0;i<36;i++){
                        if(volume)TestVolumeFrame(field,-99,-99);else field.Step(.02,-99,-99);
                        state=mobile.Exchange(empty,token);
                        if(BitConverter.ToUInt32(state,8)!=0)break;
                    }
                    var send=BitConverter.ToUInt32(state,8);
                    RequireLink(send>0&&send==BitConverter.ToUInt32(PhoneRequest(uri,empty,token),8),"pending retry");
                    Flight f;
                    using(var r=new BinaryReader(new MemoryStream(state,16,44)))f=Flight.Read(r);
                    RequireLink(Math.Abs(f.r-15)<.01&&sign*f.vx>660&&sign*f.vx<701,"phone size and speed");
                    var wrong=PhonePacket(1,send,f);mobile.Exchange(wrong,token);
                    RequireLink(mobile.Sent==1&&mobile.Received==0,"wrong edge");
                    f.vx=-sign*760;f.vy=-225;f.y=.45f;
                    var invalid=f;invalid.r=float.NaN;
                    mobile.Exchange(PhonePacket(1,send,invalid),token);
                    RequireLink(mobile.Received==0,"invalid float");
                    var back=PhonePacket(1,send,f);
                    var ack=PhoneRequest(uri,back,token);
                    PhoneRequest(uri,back,token);
                    RequireLink(mobile.Received==1&&BitConverter.ToUInt32(ack,12)==1&&BitConverter.ToUInt32(ack,8)==0,"phone ack");
                    if(volume){
                        TestVolumeFrame(field,-99,-99);
                        var views=field.fluid.Balls;
                        RequireLink(views.Length==1&&Math.Abs(views[0].r-15)<.01&&views[0].vx*sign< -745,"phone 3D return");
                    }else{
                        field.Step(.02,-99,-99);
                        RequireLink(field.balls.Count==1&&field.balls[0].r==15&&field.balls[0].v*sign< -745,"phone 2D return");
                    }
                    mobile.Tick(false,2);var pause=mobile.Exchange(empty,token);
                    RequireLink(net.ExitRoute==0&&pause[2]==2&&pause[3]==0,"paused phone weather");
                    mobile.Tick(true,0);mobile.Place(-sign);mobile.Exchange(empty,token);
                    RequireLink(net.ExitRoute*sign<0&&!net.Depart(f,route),"mobile swap and stale throw");
                    mobile.Dispose();
                    RequireLink(!mobile.Running&&net.ExitRoute==0&&mobile.Exchange(empty,token)==null,"session revoked");
                }finally{field.CloseVolume();}
                Console.WriteLine("PASS phone {0} {1}, TCP loopback, retry, radius, speed, return, swap, pause, shutdown and token",volume?"3D":"2D",sign>0?"right":"left");
            }
        }
    }
}
internal sealed partial class PhoneLink {
    internal void StartLoopback(){
        Listen(new LinkAddress{IP=IPAddress.Loopback,Label="Test"},0,IPAddress.IsLoopback);
    }
}
