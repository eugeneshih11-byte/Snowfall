using System;
using B=nkast.Aether.Physics2D.Dynamics;
using Common=nkast.Aether.Physics2D.Common;
using Contacts=nkast.Aether.Physics2D.Dynamics.Contacts;
using Joints=nkast.Aether.Physics2D.Dynamics.Joints;
using V=nkast.Aether.Physics2D.Common.Vector2;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using C=System.Windows.Controls;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using F=System.Windows.Forms;
using D=System.Drawing;

using System.Collections.Generic;
using A=System.Windows.Automation;
[assembly: System.Reflection.AssemblyVersion("17.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("17.1.0.0")]
[assembly: System.Reflection.AssemblyProduct("Snowfall")]
class Composer {
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    public readonly IntPtr Handle;
    public readonly Rect Bounds;
    public Composer(IntPtr hwnd,Rect bounds){Handle=hwnd;Bounds=bounds;}
    static A.AutomationElement edit,box;
    static IntPtr owner; static int refresh;
    static bool web;
    static bool Match(Rect b,Rect e){
        return !e.IsEmpty&&!b.IsEmpty&&e.Width>235&&b.Width>=e.Width-2&&b.Width-e.Width<170&&
            b.Height>=55&&b.Height-e.Height<200&&e.Top>=b.Top-2&&e.Top-b.Top<=70&&b.Bottom>=e.Bottom-2;
    }
    public static Composer Browser(IntPtr hwnd){
        if(box==null||++refresh>=6){
            refresh=0;box=edit=null;
            var root=A.AutomationElement.FromHandle(hwnd);
            var doc=root.FindFirst(A.TreeScope.Descendants,new A.PropertyCondition(A.AutomationElement.ControlTypeProperty,A.ControlType.Document));
            if(doc==null)return null;
            var items=doc.FindAll(A.TreeScope.Descendants,new A.PropertyCondition(A.AutomationElement.ControlTypeProperty,A.ControlType.Edit));
            double best=0;
            foreach(A.AutomationElement item in items){
                if(item.Current.IsPassword||item.Current.IsOffscreen)continue;
                Rect e=item.Current.BoundingRectangle;
                if(e.IsEmpty||e.Width<235)continue;
                var a=item;
                for(int k=0;k<5;k++){
                    a=A.TreeWalker.ControlViewWalker.GetParent(a);if(a==null)break;
                    Rect b=a.Current.BoundingRectangle;
                    if(!Match(b,e)||b.Height-e.Height<15)continue;
                    double rank=b.Width+.3*b.Bottom;
                    if(rank>best){box=a;edit=item;best=rank;}
                    break;
                }
            }
        }
        if(box==null||edit==null)return null;
        var frame=box.Current.BoundingRectangle;
        if(edit.Current.IsOffscreen||edit.Current.IsPassword||!Match(frame,edit.Current.BoundingRectangle)){box=edit=null;return null;}
        return new Composer(hwnd,frame);
    }
    public static Composer Read(){
        IntPtr hwnd=GetForegroundWindow();
        try{
            if(owner!=hwnd){
                box=edit=null;owner=IntPtr.Zero;
                int pid;GetWindowThreadProcessId(hwnd,out pid);
                using(var p=System.Diagnostics.Process.GetProcessById(pid)){
                    web=Array.IndexOf(new[]{"chrome","msedge","brave","firefox","vivaldi","opera","arc"},p.ProcessName.ToLowerInvariant())>=0;
                    if(!web&&!string.Equals(p.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase)&&!string.Equals(p.ProcessName,"Codex",StringComparison.OrdinalIgnoreCase))return null;
                }
                owner=hwnd;
            }
            if(web)return Browser(hwnd);
            if(box==null||++refresh>=4){refresh=0;box=null;
                var root=A.AutomationElement.FromHandle(hwnd);
                edit=root.FindFirst(A.TreeScope.Descendants,new A.AndCondition(
                    new A.PropertyCondition(A.AutomationElement.ControlTypeProperty,A.ControlType.Edit),
                    new A.PropertyCondition(A.AutomationElement.NameProperty,"Work with Codex")));
                if(edit==null)return null;
                box=A.TreeWalker.ControlViewWalker.GetParent(edit);
                if(box==null)return null;
            }
            var b=box.Current.BoundingRectangle;
            var e=edit.Current.BoundingRectangle;
            if(e.IsEmpty||b.IsEmpty||b.Width<180||b.Width-e.Width>115||e.Top-b.Top>180||b.Height<60||edit.Current.IsOffscreen){
                box=edit=null;return null;
            }
            double top=e.Top-(e.Left-b.Left)*7/6;
            if(top>b.Top+5 && top<b.Bottom-45)b=new Rect(b.Left,top,b.Width,b.Bottom-top);
            return new Composer(hwnd,b);
        }catch{box=edit=null;return null;}
    }
}

class Pane {
    public IntPtr id;
    public Rect bounds;
    public bool preview,maximized;
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box b);
    internal static bool Thumbnail(string name,bool shell,Rect b,double height){
        if(name=="TaskListThumbnailWnd"||name=="TaskListThumbnailWindow")return true;
        if(!shell||b.Height<50||b.Height>height*.65||b.Bottom<height-70||b.Top>=height-15)return false;
        return name=="Xaml_WindowedPopupClass"||name.StartsWith("XamlExplorerHostIslandWindow")||name=="Windows.UI.Core.CoreWindow"||
            name=="Windows.UI.Composition.DesktopWindowContentBridge"||name=="TopLevelWindowForOverflowXamlIsland"||
            name.IndexOf("Thumbnail",StringComparison.OrdinalIgnoreCase)>=0;
    }
    delegate bool Visitor(IntPtr h,IntPtr state);
    [StructLayout(LayoutKind.Sequential)] struct Box {public int l,t,r,b;}
    [DllImport("user32.dll")]static extern bool EnumWindows(Visitor v,IntPtr s);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int n);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Box b,int len);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int b,int len);
    static readonly int me=System.Diagnostics.Process.GetCurrentProcess().Id;
    internal static bool IncludeProcess(int pid,IntPtr h,IntPtr desk){
        return pid!=me||h==desk&&desk!=IntPtr.Zero;
    }
    public static List<Pane> Read(Window host,Window settings){
        IntPtr desk=settings!=null&&settings.IsVisible?new WindowInteropHelper(settings).Handle:IntPtr.Zero;
        var panes=new List<Pane>();int shell;GetWindowThreadProcessId(GetShellWindow(),out shell);
        EnumWindows(delegate(IntPtr h,IntPtr ignored){
            if(!IsWindowVisible(h)||IsIconic(h))return true;
            int pid,hidden;GetWindowThreadProcessId(h,out pid);
            // Only the actual settings HWND is a ledge. The fullscreen
            // drawing surface and tiny mouse target must never catch snow.
            if(!IncludeProcess(pid,h,desk))return true;
            if(DwmGetWindowAttribute(h,14,out hidden,4)==0&&hidden!=0)return true;
            Box b;
            if(DwmGetWindowAttribute(h,9,out b,16)!=0||b.r<=b.l||b.b<=b.t)if(!GetWindowRect(h,out b))return true;
            if(b.r-b.l<95||b.b-b.t<55)return true;
            var name=new System.Text.StringBuilder(128);GetClassName(h,name,128);
            Rect frame=new Rect(host.PointFromScreen(new Point(b.l,b.t)),host.PointFromScreen(new Point(b.r,b.b)));
            bool thumb=Thumbnail(name.ToString(),pid==shell,frame,SystemParameters.WorkArea.Height);
            if(!thumb&&(GetWindowLong(h,-20)&0x080000A0)!=0)return true;
            if(!thumb)switch(name.ToString()){
                case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "Progman":case "WorkerW":case "Windows.UI.Core.CoreWindow":case "#32768":return true;
            }
            Rect r=frame;
            if(h==desk)r=new Rect(host.PointFromScreen(settings.PointToScreen(new Point())),
                host.PointFromScreen(settings.PointToScreen(new Point(settings.ActualWidth,settings.ActualHeight))));
            if(r.IntersectsWith(new Rect(0,0,host.Width,SystemParameters.WorkArea.Height)))panes.Add(new Pane{id=h,bounds=r,preview=thumb,maximized=!thumb&&IsZoomed(h)});
            return true;
        },IntPtr.Zero);
        return panes;
    }
}



// A taskbar preview may be composited into Explorer without a usable HWND.
// Use task-list button bounds as an anchor. Only inspect the strip immediately
// above a hovered app. No image, text, window name or pointer history is saved.
class TaskPreview {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    public volatile Pane Current;
    public volatile bool closed,paused;
    readonly System.Diagnostics.Stopwatch time=System.Diagnostics.Stopwatch.StartNew();
    readonly List<Rect> buttons=new List<Rect>();
    long updated=-10000, entered, lastGood;
    Rect button=Rect.Empty, lastBox=Rect.Empty;
    int hits;
    IntPtr Key {get{return new IntPtr(-72937-(int)button.X);}}
    static double Mid(Rect b){return b.Left+b.Width*.5;}
    void Buttons(IntPtr h){
        var root=A.AutomationElement.FromHandle(h);
        var items=root.FindAll(A.TreeScope.Descendants,new A.PropertyCondition(A.AutomationElement.ClassNameProperty,"Taskbar.TaskListButtonAutomationPeer"));
        buttons.Clear();
        foreach(A.AutomationElement item in items){
            var r=item.Current.BoundingRectangle;
            if(!r.IsEmpty && !item.Current.IsOffscreen && r.Width>16)buttons.Add(r);
        }
        updated=time.ElapsedMilliseconds;
    }
    public void Run(){
        while(!closed){
            int ms=140;
            try{if(paused)Reset();else ms=Tick();}
            catch(Exception){Reset();ms=420;}
            Thread.Sleep(ms);
        }
    }
    void Reset(){Current=null;button=lastBox=Rect.Empty;hits=0;}
    internal void Observe(Rect box, long now,double scale) {
        // Ignore the expanding/contracting animation. Keep the last stable edge
        // for a short interval, rather than drawing over a passing toolbar.
        if(!box.IsEmpty){
            double span=box.Width/scale;
            bool plausible=box.Height/scale>=94 && Math.Abs(Mid(box)-Mid(button))<=scale*14;
            if(span<115||span>682||!plausible)box=Rect.Empty;
        }
        if(!box.IsEmpty){
            if(Current!=null){
                var prev=Current.bounds;
                if(Math.Abs(box.Y-prev.Y)<=4*scale&&Math.Abs(box.Width-prev.Width)<12*scale&&Math.Abs(box.X-prev.X)<9*scale){
                    lastGood=now;lastBox=prev;hits=2;return;
                }
            }
            if(lastBox.IsEmpty||Math.Abs(box.Y-lastBox.Y)>3||Math.Abs(box.X-lastBox.X)>5||Math.Abs(box.Width-lastBox.Width)>6)hits=0;
            if(hits==0)lastBox=box;
            hits++;
            if(hits>=2){lastGood=now;Current=new Pane{id=Key,preview=true,bounds=lastBox};}
            else if(now-lastGood>150)Current=null;
        }else if(now-lastGood>145){lastBox=Rect.Empty;hits=0;Current=null;}
    }
    int Tick(){
        var bar=FindWindow("Shell_TrayWnd",null);
        var cursor=F.Cursor.Position;
        var p=new Point(cursor.X,cursor.Y);
        var screen=F.Screen.PrimaryScreen;
        int bottom=screen.WorkingArea.Bottom;
        long now=time.ElapsedMilliseconds;
        bool over=cursor.Y>=bottom && screen.Bounds.Contains(cursor);
        if(!over && (button.IsEmpty || now-lastGood>500 && Current==null)){
            Reset();return 95;
        }
        if(bar==IntPtr.Zero||!IsWindowVisible(bar)){Reset();return 300;}
        if(over){
            if(now-updated>2200||buttons.Count==0)Buttons(bar);
            Rect hover=Rect.Empty;
            foreach(Rect b in buttons)if(b.Contains(p)){hover=b;break;}
            if(hover.IsEmpty){Reset();return 80;}
            if(hover!=button){Reset();button=hover;entered=now;}
            if(now-entered<190)return 36;
        }else{
            if(lastBox.IsEmpty){Reset();return 90;}
            var zone=lastBox;zone.Inflate(25,52);
            if(!zone.Contains(p)){Reset();return 70;}
        }
        double scale=Math.Max(.8,Math.Min(3.5,button.Width/44.0));
        double cx=Mid(button);
        Rect box=Locate(screen.Bounds,bottom,cx,scale,lastBox);
        Observe(box,now,scale);
        return Current==null?39:86;
    }
    static int Delta(int a,int b){
        return Math.Max(Math.Abs((a&255)-(b&255)),Math.Max(Math.Abs(((a>>8)&255)-((b>>8)&255)),Math.Abs(((a>>16)&255)-((b>>16)&255))));
    }
    int[] data;
    Rect Locate(D.Rectangle screen,int bottom,double cx,double scale,Rect previous){
        int x0=Math.Max(screen.Left,(int)(cx-360*scale)),x1=Math.Min(screen.Right,(int)(cx+360*scale));
        int y0=Math.Max(screen.Top,bottom-(int)(302*scale));
        int w=x1-x0,h=bottom-y0;
        if(w<160||h<140)return Rect.Empty;
        if(data==null||data.Length!=w*h)data=new int[w*h];
        try{
        using(var map=new D.Bitmap(w,h,D.Imaging.PixelFormat.Format32bppRgb)){
            using(var g=D.Graphics.FromImage(map))
                g.CopyFromScreen(x0,y0,0,0,map.Size,D.CopyPixelOperation.SourceCopy);
            var bits=map.LockBits(new D.Rectangle(0,0,w,h),D.Imaging.ImageLockMode.ReadOnly,D.Imaging.PixelFormat.Format32bppRgb);
            try{Marshal.Copy(bits.Scan0,data,0,data.Length);}finally{map.UnlockBits(bits);}
        }
        return Find(data,w,h,x0,y0,cx-x0,scale,previous);
        }finally{Array.Clear(data,0,data.Length);}
    }

    // WinUI uses a solid header, including when the thumbnail itself is busy.
    // Check both side edges, the clear band above the title and the outside.
    internal static Rect Header(int[] data,int w,int h,int x0,int y0,double cx,double scale,Rect previous){
        int pad=(int)Math.Round(3*scale),gap=(int)Math.Round(9*scale);
        int bottom=h-(int)(60*scale),center=(int)cx;
        int best=-1;Rect found=Rect.Empty;
        for(int y=1;y<bottom;y++){
            int row=(y+pad)*w;
            int pixel=data[row+center];
            if(Delta(data[(y-1)*w+center],pixel)<9)continue;
            int l=center,r=center;
            while(l>0&&Delta(pixel,data[row+l-1])<=10)l--;
            while(r<w-1&&Delta(pixel,data[row+r+1])<=10)r++;
            double span=(r-l+1)/scale;
            if(span<124||span>680||r>=w-2||l<2||Math.Abs((r+l)*.5-cx)>20*scale)continue;
            int inner=0,outer=0,n=0;
            for(int yy=y+gap;yy<Math.Min(h,y+gap*4);yy+=2){
                int k=yy*w;
                if(Delta(data[k+l+pad],pixel)<13)inner++;
                if(Delta(data[k+r-pad],pixel)<13)inner++;
                if(Delta(data[k+Math.Max(0,l-pad)],pixel)>8)outer++;
                if(Delta(data[k+Math.Min(w-1,r+pad)],pixel)>8)outer++;
                n+=2;
            }
            if(inner*5<n*4||outer*5<n*3)continue;
            int above=0,same=0,count=0;
            for(int x=l+gap;x<r-gap;x+=Math.Max(1,pad)){
                if(Delta(data[(y-1)*w+x],pixel)>8)above++;
                if(Delta(data[(y+pad)*w+x],data[(y+1)*w+x])<12)same++;
                count++;
            }
            if(above<.57*count||same<.76*count)continue;
            int score=(inner+outer)*100/n+(same+above)*100/count-(int)Math.Min(50,Math.Abs(span-216));
            if(score>best){
                best=score;
                int k=(y+gap)*w;
                while(l>0&&l>center-span*scale*.5-10&&Delta(data[k+l-1],pixel)<13)l--;
                while(r<w-1&&r<center+span*scale*.5+10&&Delta(data[k+r+1],pixel)<13)r++;
                if(Delta(data[y*w+center],pixel)>16)y++;
                found=new Rect(x0+l,y0+y,r-l+1,h-y);
            }
        }
        return found;
    }
    internal static Rect Find(int[] data,int w,int h,int x0,int y0,double cx,double scale,Rect previous){
        var hdr=Header(data,w,h,x0,y0,cx,scale,previous);
        if(!hdr.IsEmpty)return hdr;
        // The two narrow vertical borders run along the preview, including the
        // thumbnail area. They remain visible after the snow has covered its top.
        int step=Math.Max(1,(int)Math.Round(scale)), pad=Math.Max(3,(int)Math.Round(scale*3));
        int low=h-(int)(20*scale),high=h-(int)(93*scale);
        int best=0,left=0,right=0,refColor=0;
        int minSide=(int)(57*scale), maxSide=(int)(336*scale);
        var L=new List<int>();var R=new List<int>();
        var scores=new int[w];
        for(int side=-1;side<=1;side+=2){
            int origin=(int)cx;
            for(int dist=minSide;dist<maxSide;dist++){
                int x=origin+dist*side;
                if(x<pad*2||x>=w-pad*2)break;
                int inner=x-side*pad,outer=x+side*pad;
                int color=data[(low+high)/2*w+inner],flat=0,border=0,n=0;
                for(int y=high;y<low;y+=step*2){
                    int val=data[y*w+inner];
                    if(Delta(color,val)<13){
                        flat++;
                        if(Delta(val,data[y*w+outer])>=8)border++;
                    }
                    n++;
                }
                if(flat<.73*n||border<.52*n)continue;
                scores[x]=(flat+border)*100/n;
                (side<0?L:R).Add(x);
            }
        }
        foreach(int l in L)foreach(int r in R){
            double width=(r-l)/scale;
            if(width<124||width>668||Math.Abs((l+r)*.5-cx)>scale*25)continue;
            int a=data[(low+high)/2*w+l+pad],b=data[(low+high)/2*w+r-pad];
            int diff=Delta(a,b);if(diff>26)continue;
            int score=scores[l]+scores[r]-diff*2-(int)(Math.Abs((l+r)*.5-cx)*2/scale)- (int)Math.Min(32,Math.Abs(width-216));
            if(score<=best)continue;
            best=score;left=l;right=r;refColor=a;
        }
        if(best==0)return Rect.Empty;
        int top=high;
        for(int y=high-1;y>=0;y--){
            int k=y*w;
            if(Delta(data[k+left+pad],refColor)>20 && Delta(data[k+right-pad],refColor)>20)break;
            top=y;
        }
        int flatStart=top;
        for(int y=Math.Max(0,flatStart-(int)(13*scale));y<=flatStart+(int)(8*scale)&&y<h;y++){
            int n=0,like=0;
            for(int x=left+pad*3;x<=right-pad*3;x+=step*2){
                n++;if(Delta(data[y*w+x],refColor)<21)like++;
            }
            if(like>n*.72){top=y;break;}
        }
        if(top<1||h-top<95*scale||h-top>290*scale)return Rect.Empty;
        int first=left,last=right,body=(low+high)/2*w;
        while(first>0&&left-first<pad*2&&Delta(data[body+first-1],refColor)<12)first--;
        while(last<w-1&&last-right<pad*2&&Delta(data[body+last+1],refColor)<12)last++;
        while(first<left+pad&&Delta(data[body+first],refColor)>=12)first++;
        while(last>right-pad&&Delta(data[body+last],refColor)>=12)last--;
        return new Rect(x0+first,y0+top,last-first+1,h-top);
    }
}

partial class Drift : FrameworkElement {
    internal readonly Tuning options;
    double gravityScale=1,resistance=1,shatter=1,fallSpeed=1,flakeSize=1,settleRate=1;
    double heatScale=1,thaw=1,dayLength=21,stormLength=14,windSpeed=1,airCount=1,flowSpeed=260;
    double maxRadius=43;
    bool allowMerge=true;
    bool allowWater=true,allowSun=true,allowStorm=true;
    public void Configure(){
        double oldDay=dayLength,oldStorm=stormLength;
        Count=options["flakes"];fallSpeed=options.Scale("fall");flakeSize=options.Scale("size");
        settleRate=options.Scale("settle");
        bool previous=Automatic;Automatic=options.Is("auto");Strong=options.Is("strong");
        dayLength=options["day"];stormLength=options["stormTime"];
        windSpeed=options.Scale("wind");airCount=options.Scale("powder");
        stormRadius=Limit(w*.135,92,215)*options.Scale("width");
        gravityScale=options.Scale("gravity");resistance=options.Scale("friction");
        if(!options.Is("motion"))motion=MotionFrame.Level;
        world.Gravity=Vec(Gravity*gravityScale*motion.side,Gravity*gravityScale*motion.down);
        shatter=options.Scale("strength");allowMerge=options.Is("merge");
        maxRadius=options["maxRadius"];thaw=options.Scale("thaw");heatScale=options.Scale("heat");
        flowSpeed=options["flow"];
        bool hadWeather=allowSun||allowStorm;
        if(allowWater&&!options.Is("water"))ClearWater();
        allowWater=options.Is("water");allowSun=options.Is("sun");allowStorm=options.Is("storm");
        if(!allowStorm)focusDelay=-1;
        if(sunAge<oldDay){
            sunAge*=dayLength/oldDay;
            nextWeather=dayLength-sunAge+options["calm"];
        }else if(stormAge<oldStorm+.4){
            stormAge*=stormLength/oldStorm;
            untilSun=stormLength+.4-stormAge;
        }else{
            sunAge=1000;
            if(calm!=options["calm"])nextWeather=Math.Max(0,nextWeather+options["calm"]-calm);
        }
        calm=options["calm"];
        if((previous&&!Automatic)||(!allowSun&&sunAge<dayLength)||
           (!allowStorm&&!double.IsInfinity(untilSun)))StopWeather();
        if((!previous||!hadWeather)&&Automatic&&sunAge>=dayLength&&stormAge>stormLength)nextWeather=calm;
        UpdateSun();
        Adjust(floor);foreach(var shelf in windows.Values)Adjust(shelf);
        foreach(var shelf in inputs.Values)Adjust(shelf);
        if(rim!=null)Adjust(rim);
        SelectSolver();
    }
    Shelf Adjust(Shelf s){
        s.maxBall=maxRadius;
        double old=s.heightLimit;
        s.heightLimit=options["height"];
        if(old>s.heightLimit){
            // Shave only the excess and keep the simulation and artwork on the same surface.
            for(int i=0;i<=320;i++)if(s.snow[i]>s.Ceiling){
                double excess=s.snow[i]-s.Ceiling;
                s.snow[i]=s.Ceiling;
                MeltOn(s,s.x+s.w*i/320,excess*s.w/320*24);
            }
        }
        return s;
    }
    internal byte MobileWeather{get{return (byte)(sunAge<dayLength?2:stormAge<stormLength?1:0);}}
    internal string WeatherName{get{return focusDelay>=0?"準備降暴雪":sunAge<dayLength?
        (sunAge<dayLength*.16?"日出":sunAge>dayLength*.84?"日落":"晴天"):stormAge<stormLength?"暴風雪":"一般飄雪";}}
    internal void StormHere(){focusDelay=-1;StartStorm(w*.48,h*.73);}
    readonly Dictionary<IntPtr,Shelf> windows=new Dictionary<IntPtr,Shelf>();
    readonly List<Shelf> edges=new List<Shelf>();
    public void Windows(List<Pane> panes,IntPtr drag=default(IntPtr),double sample=0){
        if(!options.Is("shakeWindow")||!panes.Exists(p=>p.id==drag&&!p.preview))drag=IntPtr.Zero;
        if(drag==IntPtr.Zero)flick.Clear();
        edges.Clear();popups.Clear();
        var covers=new List<Rect>();
        var gone=new HashSet<IntPtr>(windows.Keys);
        foreach(var p in panes){
            Rect b=p.bounds;if(p.preview)popups.Add(b);
            // A maximized or borderless full-screen client still occludes
            // ledges behind it. Only its own top stops collecting snow.
            if(!p.preview&&(p.maximized||(b.Left<=3&&b.Top<=3&&b.Right>=w-3&&b.Bottom>=h-3))){
                if(drag==p.id)flick.Clear();
                covers.Add(b);continue;
            }
            Shelf s;
            if(!windows.TryGetValue(p.id,out s))windows[p.id]=s=Adjust(new Shelf(b.Width,0));
            gone.Remove(p.id);
            double x=b.Left+3,width=b.Width-6;
            
            if(p.preview&&!s.preview){
                s.preview=true;

            }
            if(drag!=IntPtr.Zero&&drag==p.id){
                double speed=flick.Sample(drag,b,sample);
                if(speed!=0)FlingWindow(s,speed);
            }
            s.MoveTo(x,Math.Max(10,b.Top+.5),width,this,false,drag!=IntPtr.Zero&&drag==p.id);
            s.pieces=new List<Rect>();
            if(b.Top>=-12&&s.y<h-4){
                double l=Math.Max(0,x),r=Math.Min(w,x+width);
                if(r>l)s.pieces.Add(new Rect(l,0,r-l,h));
                foreach(var c in covers){if(p.preview)continue;
                    if(c.Bottom<s.y-2||c.Top>s.y+1)continue;
                    for(int i=s.pieces.Count-1;i>=0;i--){
                        Rect a=s.pieces[i];if(a.Right<=c.Left||a.Left>=c.Right)continue;
                        s.pieces.RemoveAt(i);
                        if(a.Left<c.Left)s.pieces.Add(new Rect(a.Left,0,c.Left-a.Left,h));
                        if(a.Right>c.Right)s.pieces.Add(new Rect(c.Right,0,a.Right-c.Right,h));
                    }
                }
            }
            if(s.pieces.Count>0)edges.Add(s);
            covers.Add(b);
        }
        foreach(var id in gone){
            var s=windows[id];
            s.MoveTo(s.x,s.y,s.w,this,true);
            windows.Remove(id);
        }
    }
    bool Shown(Orb q){
        return q.bed==null||q.bed==floor||((!q.bed.input||q.bed==rim)&&(q.bed!=rim||visible)&&q.bed.Open(q.x));
    }
    double Surface(Shelf s,double x,double radius){
        // Interpolate the same smoothed bank used for drawing. Smaller balls
        // sink slightly into powder. Keep at least a thin floor underneath.
        double k=Limit((x-s.x)*320/s.w,0,320);
        int i=(int)k;
        double depth=Smooth(s,i);
        if(i<320)depth+=(Smooth(s,i+1)-depth)*(k-i);
        if(s!=floor){
            double edge=Math.Max(0,Math.Min(x-s.x,s.x+s.w-x));
            double a=Math.Min(1,edge/Math.Max(10,depth*1.5));
            depth*=Math.Sqrt(a*(2-a));
        }
        return s.y-Math.Max(.6,depth-Math.Min(.15*radius,.34*depth));
    }
    // Aether runs in metres with Y increasing down the desktop. WPF uses DIPs.
    const double Scale=45;
    const double FixedDt=1.0/180;
    readonly B.World world=new B.World(new V(0,(float)(Gravity/Scale)));
    readonly Dictionary<Shelf,Bank> terrain=new Dictionary<Shelf,Bank>();
    readonly HashSet<Shelf> wanted=new HashSet<Shelf>();
    readonly List<Shelf> oldBanks=new List<Shelf>();
    readonly List<Pair> joins=new List<Pair>();
    readonly B.SolverIterations iterationsTemplate=new B.SolverIterations{
        VelocityIterations=12,PositionIterations=7,TOIVelocityIterations=12,
        TOIPositionIterations=8,AutoClearForces=true};
    double remainder;
    int stepsTaken,contactsSeen;
    static V Vec(double x,double y){return new V((float)(x/Scale),(float)(y/Scale));}
    sealed class Bank {
        internal B.Body body;
        internal double[] data=new double[0];
        internal bool dirty;
        internal double left,width;
    }
    struct Pair {public Orb a,b;}
    void SetupWorld(){
        world.ContactManager.PreSolve+=Contact;
        world.CreateEdge(Vec(0,-5000),Vec(0,h+150));
        world.CreateEdge(Vec(w,h+150),Vec(w,-5000));
        var baseLine=world.CreateEdge(Vec(-15,h+1),Vec(w+15,h+1));
        baseLine.Tag=floor;
    }
    void SyncTerrain(){
        wanted.Clear();
        wanted.Add(floor);
        if(visible)wanted.Add(rim);
        foreach(var s in edges)if(s.y>10)wanted.Add(s);
        oldBanks.Clear();
        foreach(var key in terrain.Keys)if(!wanted.Contains(key))oldBanks.Add(key);
        foreach(var key in oldBanks){

            var old=terrain[key];if(old.body!=null)world.Remove(old.body);
            terrain.Remove(key);
        }
        foreach(var s in wanted){
            Bank bank;
            if(!terrain.TryGetValue(s,out bank))terrain.Add(s,bank=new Bank());
            int n=(int)Limit(Math.Ceiling(s.w/5.2),6,320);
            if(bank.data.Length!=n+1){bank.data=new double[n+1];bank.dirty=true;}
            bool rebuild=bank.dirty||bank.left!=s.x||bank.width!=s.w;
            for(int i=0;!rebuild&&i<=n;i++){
                double line=Surface(s,s.x+s.w*i/n,0);
                if(Math.Abs(bank.data[i]-line)>.52)rebuild=true;
            }
            if(!rebuild)continue;
            bank.left=s.x;bank.width=s.w;bank.dirty=false;
            if(bank.body!=null)world.Remove(bank.body);
            var path=new Common.Vertices(n+1);
            for(int i=0;i<=n;i++){
                double x=s.x+s.w*i/n;
                double line=bank.data[i]=Surface(s,x,0);
                path.Add(Vec(x,line+.42));
            }
            bank.body=world.CreateBody(V.Zero,0,B.BodyType.Static);bank.body.Tag=s;
            var shape=bank.body.CreateChainShape(path);
            shape.Friction=.82f;shape.Restitution=0;
        }
    }
    void Fit(Orb q){
        var body=q.body;
        if(body==null){
            body=q.body=world.CreateBody(Vec(q.x,q.y),(float)q.angle,B.BodyType.Dynamic);
            body.Tag=q;body.IsBullet=true;body.SleepingAllowed=false;
            body.LinearVelocity=Vec(q.v,q.u);body.AngularVelocity=(float)q.spin;
        }
        if(q.fixture!=null && Math.Abs(q.r-q.fitted)<.22)return;
        if(q.fixture!=null)body.Remove(q.fixture);
        q.fitted=q.r;
        var f=q.fixture=body.CreateCircle((float)(q.r/Scale),(float)Math.Max(.09,q.r/18));
        f.Restitution=0;f.Friction=.87f;
        if(q is Fragment){
            f.CollisionCategories=B.Category.Cat3;f.CollidesWith=B.Category.Cat1;
            body.LinearDamping=.46f;body.AngularDamping=.3f;
        }else{
            f.CollisionCategories=B.Category.Cat2;f.CollidesWith=B.Category.Cat1|B.Category.Cat2;
        }
    }
    void Detach(Orb q){
        if(q==held)Release();
        if(q.body!=null){world.Remove(q.body);q.body=null;q.fixture=null;}
    }
    static void ReadBody(Orb q){
        V p=q.body.Position,v=q.body.LinearVelocity;
        q.x=p.X*Scale;q.y=p.Y*Scale;q.v=v.X*Scale;q.u=v.Y*Scale;
        q.angle=q.body.Rotation;q.spin=q.body.AngularVelocity;
    }
    void Contact(Contacts.Contact c,ref nkast.Aether.Physics2D.Collision.Manifold old){
        if(!c.IsTouching||!c.Enabled)return;
        var first=c.FixtureA.Body;var second=c.FixtureB.Body;
        Orb a=first.Tag as Orb,b=second.Tag as Orb;
        if(a==null&&b==null)return;
        V normal;Common.FixedArray2<V> points;
        c.GetWorldManifold(out normal,out points);
        var relative=first.LinearVelocity-second.LinearVelocity;
        double approach=Math.Max(0,(relative.X*normal.X+relative.Y*normal.Y)*Scale);
        contactsSeen++;
        if(a!=null&&b!=null){
            // CCD may revisit an orb during this step after a destructive
            // contact. It is already loose powder, so it cannot redirect a
            // neighbouring projectile while waiting for the world to unlock.
            if(a is Fragment||b is Fragment||a.shock>0||b.shock>0){c.Enabled=false;return;}
            c.Restitution=approach>120?.135f:0f;
            c.Friction=.66f;
            if(a==held||b==held)return;
            if(approach>=shatter*CriticalSpeed(Radius(a.Mass),0)&&a.bed==null)a.shock=Math.Max(a.shock,approach);
            if(approach>=shatter*CriticalSpeed(Radius(b.Mass),0)&&b.bed==null)b.shock=Math.Max(b.shock,approach);
            if(allowMerge&&a.shock==0&&b.shock==0&&Math.Max(a.r,b.r)>=1.25*Math.Min(a.r,b.r)
                &&a.Mass+b.Mass<=Volume(Math.Max(maxRadius*1.35,58))&&approach<440)
                joins.Add(new Pair{a=a,b=b});
            if(approach>50)a.press=b.press=Math.Min(.12,approach*.00026);
            return;
        }
        Orb q=a??b;
        var s=(a==null?first:second).Tag as Shelf;
        if(s==null){
            // The untagged edges are the two screen walls. Record the
            // incoming normal speed before Aether resolves the impulse.
            if(!(q is Fragment)&&approach>Math.Abs(q.wallIn)){
                q.wallIn=Math.Sign(q.body.LinearVelocity.X)*approach;
                int route=link==null?0:link.ExitRoute;
                if(q!=held&&route!=0&&Math.Sign(route)*q.wallIn>=24){
                    var v=q.body.LinearVelocity;
                    q.route=route;
                    q.shot=new Flight{r=(float)q.r,y=(float)(q.body.Position.Y*Scale/h),
                        vx=v.X*(float)Scale,vy=v.Y*(float)Scale,spin=q.body.AngularVelocity,
                        angle=(float)Math.IEEERemainder(q.body.Rotation,2*Math.PI),loose=(float)q.loose,z=.5f};
                }
            }
            c.Restitution=.07f;c.Friction=.24f;return;
        }
        double ny=a==null?normal.Y:-normal.Y;
        double x=points[0].X*Scale;
        // Let throws travel up through platforms. A shelf must never catch a
        // ball already rolling below it, even inside a narrow gap.
        if(s!=floor && (s==q.castFrom||!s.Open(x)||!s.Open(q.x)||ny>-.10 || q.body.LinearVelocity.Y<-.32f && q.bed!=s
               || !(q is Fragment)&&Surface(s,q.x,0)<q.r*2
               || q.bed!=s && q.y>Surface(s,q.x,0)+1 || q==held&&q.y>s.y)){
            c.Enabled=false;return;
        }
        if(ny>-.10){if(s!=floor)c.Enabled=false;return;}
        if(q is Fragment && q.body.LinearVelocity.Y<0){c.Enabled=false;return;}
        q.support=s;
        if(q is Fragment)return;
        q.tangentX=-ny;q.tangentY=a==null?normal.X:-normal.X;
        if(q==held)return;
        double depth=Smooth(s,(int)Limit((x-s.x)*320/s.w,0,320));
        if(approach>=shatter*CriticalSpeed(Radius(q.Mass),depth))q.shock=Math.Max(q.shock,approach);
        if(approach>75)q.press=Math.Max(q.press,Math.Min(.17,approach*.00024));
        c.Restitution=0;
        c.Friction=(float)Limit(.82+depth*.005,.8,1.12);
    }
    void Fuse(Orb a,Orb b){
        if(a.body==null||b.body==null||a.shock>0||b.shock>0||a==held||b==held)return;
        double ma=a.Mass,mb=b.Mass,m=ma+mb;
        if(!allowMerge||m>Volume(Math.Max(maxRadius*1.35,58))||Math.Max(a.r,b.r)<1.25*Math.Min(a.r,b.r))return;
        Orb big=ma>=mb?a:b, small=ma>=mb?b:a;
        fusions++;big.joining=small;small.joining=null;
        big.joinX=small.x-big.x;big.joinY=small.y-big.y;
        big.oldR=big.r;big.blend=1;
        big.v=(a.v*ma+b.v*mb)/m;big.u=(a.u*ma+b.u*mb)/m;
        big.spin=(a.spin*ma+b.spin*mb)/m;
        big.loose+=small.loose;
        big.r=Radius(m-big.loose);big.age=0;big.press=.07;
        if(big.bed==null)big.bed=small.bed;
        if(driven==small)driven=big;if(swept==small)swept=big;
        balls.Remove(small);Detach(small);
        Fit(big);big.body.LinearVelocity=Vec(big.v,big.u);big.body.AngularVelocity=(float)big.spin;
    }

    public class Orb {
        public int spatial;
        public bool visitor;
        public int route;
        public Flight shot;
        public B.Body body; public B.Fixture fixture;public double fitted,shock;public Shelf support;
        public double x,y,r,v,u,age,angle,free,press,spin,loose;
        public double tangentX=1,tangentY,wallIn,load;
        public Orb joining;
        public double blend,joinX,joinY,oldR;
        public readonly double seed=++serial*2.39996;
        public Shelf bed,castFrom;
        public double Mass {get{return Volume(r)+loose;}}
    }
    public class Shelf {
        public double x,y,w; public bool preview,input;
        public List<Rect> pieces;
        public bool Open(double pos){
            if(pos<x||pos>x+w)return false;
            if(pieces==null)return true;
            foreach(var part in pieces)if(pos>=part.Left&&pos<=part.Right)return true;
            return false;
        }
        public double[] snow=new double[321],cap=new double[321];
        readonly double[] delay=new double[321],speed=new double[321];
        // Mass is expressed as compact-snow volume. A 2D column represents
        // 24 DIPs of effective depth at the chosen loose/packed density ratio.
        public double time,stored;
        double unstable;
        public double heightLimit=64,maxBall=43;
        double Peak(int i){return Math.Min(Ceiling,(53+1.04*(cap[i]-12)+fringe[i])*(heightLimit/64));}
        double sampled=-1,driftSpeed;
        double[] shifted;
        public void MoveTo(double left,double top,double width,Drift scene,bool removed=false,bool dragging=false){
            if(width<=0)return;
            double elapsed=scene.phase-sampled;
            double dt=elapsed>0?Limit(elapsed,.012,.085):.064;
            sampled=scene.phase;
            if(!removed&&x==left&&w==width&&y==top){driftSpeed=0;return;}
            // Windows are sampled surfaces. Only friction can impart sideways
            // momentum. A receding surface cannot exert a downward pull.
            double dy=top-y,dx=Math.Abs(width-w)<.6?left-x:0;
            double gravity=Gravity*scene.gravityScale;
            double budget=.64*gravity*dt;
            double target=Limit(dx/dt,-95,95);
            double initial=driftSpeed;
            driftSpeed+=Limit(target-driftSpeed,-budget,budget);
            double carry=Limit((initial+driftSpeed)*.5*dt,Math.Min(0,dx),Math.Max(0,dx));
            if(Math.Abs(dx)<=.5*budget*dt)carry=dx;
            bool lateral=dragging&&Math.Abs(dx)>2*Math.Abs(dy);
            bool lost=removed||dy>Math.Max(lateral?4:.8,.5*gravity*dt*dt)||dy< -Math.Max(18,dt*540);
            if(lost){carry=0;driftSpeed=0;}
            foreach(var q in scene.balls)if(q.bed==this){
                if(lost||q.x<left||q.x>left+width||top<2*q.r){
                    q.bed=q.support=null;q.free=0;
                    if(q==scene.swept)scene.swept=null;
                    continue;
                }
                if(dy<0){
                    q.y+=dy;
                    if(q.body!=null)q.body.SetTransform(Vec(q.x,q.y),(float)q.angle);
                }
                double dv=Limit((dx/dt-q.v)*.22,-budget*.42,budget*.42);
                if(q.body!=null)q.body.ApplyLinearImpulse(Vec(dv*q.body.Mass,0),q.body.Position+Vec(0,q.r));
                else q.v+=dv;
            }
            if(scene.InVolume||Total()<=0){x=left;w=width;y=top;return;}
            // Keep the snow profile in desktop coordinates. A resize cannot
            // stretch a mound. Unsupported mass becomes real falling pieces.
            if(shifted==null)shifted=new double[321];
            Array.Clear(shifted,0,shifted.Length);
            double oldUnit=Unit,newUnit=width*24/320,amount=0,center=0,level=0;
            double first=0,whole=Total()-stored;
            for(int i=0;i<=320;i++){
                if(snow[i]<=0)continue;
                double at=x+i*w/320+carry;
                double volume=snow[i]*oldUnit*(1+stored/Math.Max(.000001,whole));
                double k=(at-left)*320/width;
                if(!lost&&k>=0&&k<=320){
                    int bin=(int)k;double f=k-bin;
                    shifted[bin]+=volume*(1-f)/newUnit;
                    if(bin<320)shifted[bin+1]+=volume*f/newUnit;
                    continue;
                }
                if(amount>0&&at-first>Math.Max(8,w/110)){
                    scene.Shed(center/amount,level/amount,amount,driftSpeed);
                    amount=center=level=0;
                }
                if(amount==0)first=at;
                amount+=volume;center+=at*volume;level+=(y-snow[i]*.53)*volume;
            }
            if(amount>0)scene.Shed(center/amount,level/amount,amount,driftSpeed);
            if(whole<=0&&stored>0)scene.Shed(x+w*.5,y-2,stored,driftSpeed);
            var swap=snow;snow=shifted;shifted=swap;
            stored=0;x=left;w=width;y=top;
            for(int i=0;i<=320;i++){
                double excess=Math.Max(0,snow[i]-Peak(i));
                stored+=excess*newUnit;snow[i]-=excess;
            }
            if(lost||Total()<.001)time=0;
            unstable=.45;
        }
        public readonly double[] render=new double[321],bottom=new double[321],fine=new double[321],fringe=new double[321];
        public bool ground;
        public double Ceiling { get {return y<=10?8:Math.Max(4,Math.Min(heightLimit,y-2));} }
        double Unit {get{return w/320.0*24;}}
        public double Total(){
            double total=stored;
            for(int i=0;i<=320;i++)total+=snow[i]*Unit;
            return total;
        }
        readonly double seed=++serial*2.399963;
        public Shelf(double width,double height){
            w=width;y=height;
            for(int i=0;i<=320;i++){
                double f=seed;
                double x=i*width/320;
                double shelfWave=f+.055*x+Math.Sin(.016*x+f)*1.35;
                double lip=.5+.5*Math.Cos(shelfWave);
                fringe[i]=.39+1.82*lip*lip+.34*Math.Cos(.25*x+f)+.22*Math.Sin(.08*x);
                fine[i]=.29*Math.Sin(.56*i+f)+.14*Math.Cos(1.36*i)+.28*Math.Sin(shelfWave*1.87);
                cap[i]=16+4.4*Math.Sin(i*.038+f)+2.1*Math.Cos(i*.079+f*.59)+1.4*Math.Sin(i*.155+2*f)+.6*Math.Cos(.332*i);
                double band=.5+.23*Math.Sin(i*.19+f)+.18*Math.Sin(i*.43+3*f)+.09*Math.Cos(i*.82);
                delay[i]=.065+band*band*6.7;
                speed[i]=.85+.1*Math.Cos(i*.13+f)+.05*Math.Sin(i*.33);
            }
        }
        public double Base(int i){
            if(y<=10)return Limit((cap[i]-11)*.54,1.65,7.4);
            double d=cap[i]+(ground?6:input?3:0);
            return Math.Min(Ceiling,preview?d*.90:d);
        }
        public void Refill(double dt,Drift weather=null){
            if(weather!=null&&weather.sunAge<weather.dayLength){
                time=0;
                double amount=dt*weather.sun*weather.thaw;
                for(int i=0;i<=320;i++){
                    if(snow[i]<=0)continue;
                    double at=x+i*w/320,priorDepth=snow[i];
                    double light=weather.Warmth(at);
                    double edge=dt*weather.thaw*weather.LowSun(at,y-priorDepth)*14;
                    snow[i]=Math.Max(0,snow[i]-(amount*(2.72+4.20*light)+edge)*(.93+.08*Math.Sin(i*.09+seed)));
                    weather.MeltOn(this,at,(priorDepth-snow[i])*Unit);
                }
                double surplus=stored;
                stored*=Math.Exp(-amount*1.8);
                if(stored<.001)stored=0;
                weather.MeltOn(this,x+w*.5,surplus-stored);
                return;
            }
            double prior=time;time+=dt*(weather==null?1:weather.settleRate);
            double duration=preview?11:ground?35:29;
            double warm=preview?.28:1,ceiling=Ceiling;
            bool storm=weather!=null&&weather.gust>.001&&y>10;
            for(int i=0;i<=320;i++){
                if(pieces!=null&&!Open(x+i*w/320.0))continue;
                double lag=delay[i]*warm;
                if(time<lag)continue;
                double step=time-Math.Max(prior,lag),normal=Base(i);
                double elapsed=(time-lag)*speed[i]/duration;
                if(snow[i]<normal){
                    double add=elapsed<1?normal*speed[i]/duration*(1.65-1.3*elapsed):.22*speed[i];
                    snow[i]=Math.Min(normal,snow[i]+step*add);
                }
                if(storm){
                    double wind=weather.Band(x+i*w/320.0,y);
                    double peak=Math.Min(ceiling-4,normal+35*heightLimit/64);
                    if(snow[i]<peak)snow[i]=Math.Min(peak,snow[i]+step*wind*(4.7+2.2*speed[i]));
                }
            }
            // Relax over-steep banks into the neighbouring bins without
            // deleting excess mass. Alternate sweep direction to avoid drift.
            double slope=Math.Max(.14,w/320*.51),factor=Math.Min(.44,dt*11);
            bool reverse=((int)(time*30)&1)!=0;
            if(unstable>0){
                unstable-=dt;
                for(int step=32;step>=2;step/=2){
                    double tolerance=step*slope;
                    for(int j=0;j<=320-step;j++){
                        int i=reverse?320-step-j:j;
                        double difference=snow[i]-snow[i+step];
                        if(Math.Abs(difference)<=tolerance)continue;
                        double move=(Math.Abs(difference)-tolerance)*factor*.63*Math.Sign(difference);
                        snow[i]-=move;snow[i+step]+=move;
                    }
                }
            }
            for(int j=0;j<320;j++){
                int i=reverse?319-j:j;
                double diff=snow[i]-snow[i+1];
                if(Math.Abs(diff)<=slope)continue;
                double transfer=(Math.Abs(diff)-slope)*factor*Math.Sign(diff);
                snow[i]-=transfer;snow[i+1]+=transfer;
            }
            if(stored>0){
                double remaining=stored;stored=0;Deposit(x+w*.5,remaining,w*.6);
            }
        }
        public void Settle(double at,double size){
            double center=(at-x)*320/w;
            int band=Math.Max(2,(int)Math.Ceiling((2+size*2)*320/w));
            for(int i=Math.Max(0,(int)center-band);i<=Math.Min(320,(int)center+band);i++){
                double weight=1-Math.Abs(i-center)/band;
                if(weight>0&&snow[i]<Base(i))snow[i]=Math.Min(Base(i),snow[i]+size*.62*weight);
            }
        }
        public void Deposit(double at,double volume,double width){
            if(volume<=0)return;
            double available=volume/Unit;
            unstable=.72;
            int center=(int)Limit(Math.Round((at-x)*320/w),0,320);
            int span=(int)Limit(Math.Ceiling(width*320/w),1,320);
            double norm=0;
            int first=Math.Max(0,center-span),last=Math.Min(320,center+span);
            for(int i=first;i<=last;i++)norm+=span+1-Math.Abs(i-center);
            double unit=available/norm;
            for(int i=first;i<=last;i++){
                double take=Math.Min(Math.Max(0,Peak(i)-snow[i]),unit*(span+1-Math.Abs(i-center)));
                snow[i]+=take;available-=take;
            }
            // At a hard cap spread into the nearest low spots. Only a
            // completely full shelf needs a reserve until a channel is dug.
            for(int j=0;available>1e-9&&j<=320;j++){
                for(int k=0;k<(j==0?1:2);k++){
                    int i=center+(k==0?j:-j);
                    if(i<0||i>320)continue;
                    double take=Math.Min(Math.Max(0,Peak(i)-snow[i]),available);
                    snow[i]+=take;available-=take;
                }
            }
            if(available>1e-9)stored+=available*Unit;
        }
        public double Seed(double position){
            int i=(int)Limit(Math.Round((position-x)*320/w),0,320);
            double amount=Math.Min(Volume(2.2),Math.Max(0,snow[i]-.15)*Unit);
            if(amount<Volume(1.05))return 0;
            snow[i]-=amount/Unit;
            return Radius(amount);
        }
        public void Gather(Orb b,double target){
            double d=w/320;
            int direction=target>=b.x?1:-1;
            // Integrate a smooth contact footprint over the distance rolled.
            // Powder peels off behind the contact instead of digging out the
            // entire support on the first substep to enter a column.
            double span=Math.Max(d*1.6,3.5+.46*b.r);
            double trail=direction*span*.96;
            double lo=Math.Min(b.x,target)-trail,hi=Math.Max(b.x,target)-trail;
            int first=(int)Math.Max(0,Math.Ceiling((lo-span-x)/d));
            int last=(int)Math.Min(320,Math.Floor((hi+span-x)/d));
            double adhesion=.47+.58*Ease((b.r-2)/12);
            double packed=0,room=Math.Max(0,Volume(maxBall)-b.Mass);
            for(int i=first;i<=last;i++){
                double at=x+i*d;
                if(!Open(at))continue;
                double swept=Ease(.5+(hi-at)/(2*span))-Ease(.5+(lo-at)/(2*span));
                double skin=Math.Min(1.8+.81*b.r,Math.Max(0,snow[i]-.8));
                double take=Math.Min(skin*Unit*(1-Math.Exp(-adhesion*swept)),room);
                snow[i]-=take/Unit;room-=take;packed+=take;
            }
            b.loose+=packed;
            b.x=target;
        }
    }
    readonly List<Orb> balls=new List<Orb>();
    Shelf floor,rim;
    readonly Dictionary<IntPtr,Shelf> inputs=new Dictionary<IntPtr,Shelf>();
    public void TrackInput(IntPtr owner,Rect b){
        if(b.IsEmpty){visible=false;return;}
        if(!inputs.TryGetValue(owner,out rim)){
            if(inputs.Count>=12){
                var key=new List<IntPtr>(inputs.Keys)[0];
                foreach(var z in balls)if(z.bed==inputs[key])Detach(z);balls.RemoveAll(ball=>ball.bed==inputs[key]);
                inputs.Remove(key);
            }
            Track(b);
            if(rim!=null){rim.input=true;inputs[owner]=rim;}
        }else Track(b);
    }
    bool visible;
    readonly List<Rect> popups=new List<Rect>();
    public Orb held;
    public bool Active{
        get{
            if(InVolume)return true;
            if(held!=null||gust>.01||sunAge<dayLength||fragments.Count>0||driven!=null)return true;
            foreach(var q in balls)if(q.bed==null||Math.Abs(q.v)>.1||q.blend>0||q.loose>.08)return true;
            return false;
        }
    }
    double ox,oy,cool;
    Orb driven,swept;
    Shelf sweptBed;
    double recent;
    double drive,handX;
    int handDirection;
    Shelf lastStroke;
    double strokeTime;
    double Rest(Shelf s,Orb q){return Math.Max(q.r,Surface(s,q.x,q.r)-q.r);}
    static double Limit(double n,double a,double b){return Math.Max(a,Math.Min(b,n));}
    public void Track(Rect b){
        visible=!b.IsEmpty&&b.Width>90;
        if(!visible)return;
        double width=b.Width-26;
        if(rim==null){
            rim=Adjust(new Shelf(width,b.Top));
            rim.input=true;
        }
        rim.MoveTo(b.Left+13,b.Top+.6,width,this);
        rim.pieces=null;
        foreach(var rect in popups){
            if(rect.Top>rim.y||rect.Bottom<rim.y)continue;
            if(rim.pieces==null)rim.pieces=new List<Rect>{new Rect(rim.x,0,rim.w,h)};
            for(int k=rim.pieces.Count-1;k>=0;k--){
                var strip=rim.pieces[k];
                if(strip.Right<=rect.Left||strip.Left>=rect.Right)continue;
                rim.pieces.RemoveAt(k);
                if(strip.Left<rect.Left)rim.pieces.Add(new Rect(strip.Left,0,rect.Left-strip.Left,h));
                if(strip.Right>rect.Right)rim.pieces.Add(new Rect(rect.Right,0,strip.Right-rect.Right,h));
            }
        }
    }
    public Orb Hit(Point p){
        if(InVolume)return Hit3(p);
        for(int i=balls.Count-1;i>=0;i--){
            var q=balls[i];
            if((q.bed!=null||q.visitor)&&Shown(q)&&new Vector(p.X-q.x,p.Y-q.y).Length<=q.r+1)return q;
        }
        return null;
    }
    Joints.FixedMouseJoint pull;
    public void Grab(Orb q,Point p){
        if(held!=null)Release();
        if(InVolume){
            held=q;ox=(q.x-p.X)/q.r;oy=(q.y-p.Y)/q.r;drag3X=(float)q.x;drag3Y=(float)q.y;return;
        }
        Fit(q);
        // Store the grab point relative to the ball as it shrinks.
        held=q;ox=(q.x-p.X)/q.r;oy=(q.y-p.Y)/q.r;q.bed=q.castFrom=null;q.age=0;
        pull=new Joints.FixedMouseJoint(q.body,q.body.Position);
        pull.Frequency=10f;pull.DampingRatio=.89f;
        pull.MaxForce=q.body.Mass*1040;
        world.Add(pull);
        q.body.Awake=true;
    }
    public void Drag(Point p,double dt){
        if(InVolume&&held!=null){
            drag3X=(float)Limit(p.X+ox*held.r,0,w);
            drag3Y=(float)Limit(p.Y+oy*held.r,0,h);return;
        }
        if(held==null||pull==null)return;
        double r=held.r;
        // Let the cursor reach the wall. The solver must arrest the ball,
        // otherwise the dragging spring brakes one radius before impact.
        pull.WorldAnchorB=Vec(Limit(p.X+ox*r,0,w),Limit(p.Y+oy*r,r,h-r));
    }
    public void Release(){
        if(held==null)return;
        if(InVolume){held=null;return;}
        if(pull!=null){world.Remove(pull);pull=null;}
        var q=held;
        ReadBody(q);
        double v=Math.Sqrt(q.u*q.u+q.v*q.v);
        double power=options.Scale("throw");
        if((v>0&&Math.Abs(power-1)>.001)||v>1575){
            double k=Math.Min(power,1575/Math.Max(.0001,v));
            q.body.LinearVelocity=Vec(q.v*k,q.u*k);
        }
        held=null;cool=.28;
    }
    void Evolve(double dt){
        if(balls.Count==0&&fragments.Count==0){remainder=0;return;}
        remainder+=dt;
        if(remainder+1e-10<FixedDt)return;
        SyncTerrain();
        while(remainder+1e-10>=FixedDt){
            remainder-=FixedDt;
            Simulate();
        }
    }
    void Simulate(){
        stepsTaken++;
        const double dt=FixedDt;
        joins.Clear();
        for(int i=balls.Count-1;i>=0;i--){
            var q=balls[i];
            q.press*=Math.Exp(-dt*14);
            if(q.joining!=null){
                q.blend=Math.Max(0,q.blend-dt/.32);
                if(q.blend<=0)q.joining=null;
            }
            double originalMass=q.Mass;
            if(q!=held){
                q.age+=dt;
                if(q.age>90)q.r-=dt*1.2;
            }
            if(sun>0){
                double direct=DirectHeat(q);
                q.r-=dt*thaw*(sun*(1.94+2.1*Warmth(q.x)+24*heatScale*direct)+8*LowSun(q.x,q.y));
                q.loose*=Math.Exp(-dt*sun*thaw*(2+8*heatScale*direct));
            }
            double liquid=originalMass-(q.r<1?0:q.Mass);
            if(liquid>0)MeltOrb(q,liquid);
            if(q.r<1){balls.RemoveAt(i);Detach(q);continue;}
            if(q.loose>.001){
                double old=q.r;
                double settled=q.loose*(1-Math.Exp(-dt/.12));
                q.r=Radius(Volume(q.r)+settled);q.loose-=settled;
                if(q.body!=null&&q!=held){
                    // Accreted snow is initially stationary. The growing
                    // radius also reduces the spin needed for pure rolling.
                    double ratio=old/q.r,slow=ratio*ratio*ratio;
                    q.body.LinearVelocity=Vec(q.v*slow,q.u);
                    q.body.AngularVelocity=(float)(q.spin*slow*ratio);
                }
            }
            Fit(q);var b=q.body;
            if(q==held&&pull!=null)pull.MaxForce=b.Mass*1040;
            if(q.bed!=null&&(q.x<q.bed.x||q.x>q.bed.x+q.bed.w))q.bed=null;
            bool active=Shown(q);
            if(b.Enabled!=active)b.Enabled=active;
            if(!active)continue;
            q.support=null;q.shock=0;q.wallIn=0;q.route=0;
            if(allowWater)WaterForce(q);
            ApplyRolling(q);
        }
        for(int i=0;i<fragments.Count;i++){
            var f=fragments[i];Fit(f);f.support=null;
            f.body.ApplyForce(Vec(Breeze(f.x,f.y)*.3*f.body.Mass,0));
        }
        var its=iterationsTemplate;
        world.Step((float)dt,ref its);
        for(int i=fragments.Count-1;i>=0;i--){
            var f=fragments[i];ReadBody(f);
            Shelf land=f.support;
            if(land==null&&f.y<h)continue;
            if(land==null)land=floor;
            land.Deposit(f.x,f.volume,Math.Max(4,Radius(f.volume)*1.65));
            returned+=f.volume;Detach(f);fragments.RemoveAt(i);
        }
        for(int i=balls.Count-1;i>=0;i--){
            var q=balls[i];if(!q.body.Enabled)continue;
            double before=q.x;
            ReadBody(q);
            // Capture the pre-impact velocity in PreSolve. Only detach a body
            // after Aether has unlocked and the active link accepted the shot.
            if(q.route!=0&&link!=null&&link.Depart(q.shot,q.route)){
                if(q==driven)driven=null;
                if(q==swept)swept=null;
                balls.RemoveAt(i);Detach(q);continue;
            }
            if(q.wallIn!=0&&WallFracture(q)){
                Burst(q,Math.Abs(q.wallIn),Math.Sign(q.wallIn));continue;
            }
            if(q==held)continue;
            if(q.shock>0){Burst(q,q.shock);continue;}
            FinishRolling(q,before);
        }
        foreach(var pair in joins)Fuse(pair.a,pair.b);
    }

    const double Gravity=1420;
    const double FourPiThird=4*Math.PI/3;
    static double Volume(double r){return FourPiThird*r*r*r;}
    static double Radius(double amount){return Math.Pow(amount/FourPiThird,1.0/3);}
    // Fracture energy scales with a cross section, kinetic energy with
    // volume. Calibrate a 20 DIP ball on hard ground to a 120 DIP drop.
    internal static double CriticalSpeed(double r,double depth){
        double height=Limit(2400/Math.Max(r,1),70,180)+.80*Limit(depth,0,64);
        return Math.Sqrt(2*Gravity*height);
    }
    class Fragment:Orb {public double volume;}
    readonly List<Fragment> fragments=new List<Fragment>();
    double released,returned;
    int breaks,fusions;
    void Shed(double at,double level,double amount,double speed){
        if(amount<=0)return;
        double r=Limit(Radius(amount)*.5,.65,5.5);
        var fragment=new Fragment{volume=amount,r=r,x=Limit(at,r,w-r),y=Math.Min(h-r,level),
            v=speed+random.NextDouble()*14-7,u=-random.NextDouble()*15,
            angle=random.NextDouble()*6.28,spin=random.NextDouble()*6-3};
        released+=amount;fragments.Add(fragment);
    }
    void Burst(Orb q,double speed,int wall=0){

        if(!balls.Remove(q))return;Detach(q);
        double material=q.Mass,radius=Radius(material);
        released+=material;breaks++;
        int count=(int)Limit(14+radius*1.95,19,105);
        double energy=Limit(speed*.54,125,600);
        double[] weight=new double[count];
        double sum=0;
        for(int i=0;i<count;i++){
            double t=random.NextDouble();
            weight[i]=.035+t*t*t*1.8;
            sum+=weight[i];
        }
        double left=material;
        for(int i=0;i<count;i++){
            double volume=i+1==count?left:material*weight[i]/sum;left-=volume;
            double side=(i%2==0?1:-1)*(.08+random.NextDouble()*.91);
            double impulse=energy*(.5+.62*random.NextDouble())/(1+.16*weight[i]);
            double r=Radius(volume)*.52;
            var piece=new Fragment{
                volume=volume,r=r,x=Limit(q.x+side*radius*.68,r,w-r),
                y=q.y-radius*(random.NextDouble()*.55-.15)-r,
                v=side*impulse*1.36+q.v*.32,u=-Math.Sqrt(1-side*side)*impulse*.99-15,
                angle=random.NextDouble()*6.28,spin=side*(3+random.NextDouble()*11)
            };
            if(wall!=0){
                piece.x=Limit(q.x-wall*radius*(.15+.4*weight[i]),r,w-r);
                piece.y=q.y+side*radius*.72;
                piece.v=-wall*(Math.Sqrt(1-side*side)*impulse+30);
                piece.u=side*impulse*1.13+q.u*.32;
            }
            fragments.Add(piece);
        }
    }
    void DrawFragments(DrawingContext g){
        foreach(var f in fragments){
            double x=f.x,y=f.y,r=f.r;
            double dx=r*.42*Math.Cos(f.angle),dy=r*.42*Math.Sin(f.angle);
            g.DrawEllipse(powder,null,new Point(x-dx*.45,y-dy*.45),r*.83,r*.84);
            g.DrawEllipse(powder,null,new Point(x+dx,y+dy),r*.71,r*.68);
        }
    }
    bool InSnow(Shelf s,double x,double y){
        if(!s.Open(x)||y>s.y+2)return false;
        double surface=Surface(s,x,0);
        return y>=Math.Min(s.y-16,surface-5);
    }
    void Roll(Shelf s,double mx,double my,double dt){
        double dx=mx-last;
        if(!InSnow(s,last,ly)||!InSnow(s,Limit(mx,s.x,s.x+s.w),my)||Math.Abs(dx)<.45||Math.Abs(dx)>230)return;
        bool ongoing=lastStroke==s&&strokeTime>0;
        lastStroke=s;strokeTime=.105;
        Orb q=null;double best=double.MaxValue;
        if(recent>0 && sweptBed==s && swept!=null && swept.body!=null
           && swept.bed==s&&s.Open(swept.x) && Math.Abs(swept.x-last)<swept.r+76)q=swept;
        if(q==null)foreach(var z in balls)if(z.bed==s&&Math.Abs(z.x-last)<z.r+13&&Math.Abs(z.x-last)<best){best=Math.Abs(z.x-last);q=z;}
        if(q==null){
            if(ongoing)return;
            if(Math.Abs(dx)>115||balls.Count>=32||s.snow[(int)Limit((last-s.x)*320/s.w,0,320)]<1.15)return;
            double seed=s.Seed(last);if(seed<1)return;
            balls.Add(q=new Orb{x=last,r=seed,bed=s});q.y=s.y<=10?q.r:Rest(s,q);
        }
        double velocity=Limit(dx/dt,-980,980);
        if(!ongoing||q!=swept)drive=velocity;
        else drive+=(velocity-drive)*(1-Math.Exp(-dt/.026));
        handDirection=Math.Sign(dx);handX=mx;
        swept=driven=q;sweptBed=s;recent=.14;q.age=0;
    }
    void Physics(double dt,double mx,double my){
        foreach(var s in edges)s.Refill(dt,this);floor.Refill(dt,this);if(visible)rim.Refill(dt,this);
        if(sunAge<dayLength){
            foreach(var s in inputs.Values)if(!visible||s!=rim)s.Refill(dt,this);
            foreach(var s in windows.Values)if(!edges.Contains(s))s.Refill(dt,this);
        }
        cool-=dt;recent-=dt;strokeTime-=dt;driven=null;
        if(held==null&&cool<=0){
            var focus=edges.Find(s=>s.preview&&InSnow(s,last,ly));
            if(focus!=null)Roll(focus,mx,my,dt);
            else if(visible&&InSnow(rim,last,ly))Roll(rim,mx,my,dt);
            else if(InSnow(floor,last,ly))Roll(floor,mx,my,dt);
            else foreach(var s in edges)if(InSnow(s,last,ly)){Roll(s,mx,my,dt);break;}
        }
        last=mx;ly=my;
        Evolve(dt);
    }
    // Sunlight replaces all sources of precipitation. A visible wave of
    // thaw moves with the sun, and a shaded area still receives diffuse light.
    const double Day=21,SunRadius=13;
    double calm=5,sunAge=1000,sun,untilSun=double.PositiveInfinity;
    SolarPath solar;
    double SunX{get{return solar.position.X;}}
    double SunY{get{return solar.position.Y;}}
    void UpdateSun(){
        solar=SolarPath.At(options,w,h,SunRadius,sunAge/dayLength);
        sun=allowSun&&sunAge<dayLength?solar.heat:0;
    }
    double LowSun(double x,double y){
        if(sun<=0||solar.grazing<=0)return 0;
        double dx=(x-SunX)/Math.Max(65,w*.142),dy=(h-y)/Math.Max(86,h*.36);
        double falloff=1/(1+dx*dx+dy*dy);
        return solar.grazing*falloff*falloff;
    }
    double Warmth(double x){
        double t=(x-SunX)/Math.Max(118,w*.21);
        return 1/(1+t*t*1.55);
    }
    // Measure the edge-to-edge distance in screen space. Passing directly
    // below the sun near the taskbar should only cause the normal thaw.
    double DirectHeat(Orb q){
        double dx=q.x-SunX,dy=q.y-SunY;
        double gap=Math.Sqrt(dx*dx+dy*dy)-q.r-SunRadius;
        double exposure=1-Ease(gap/104);
        return exposure*exposure;
    }
    public void StartSun(){
        if(!allowSun)return;
        stormAge=99;untilSun=double.PositiveInfinity;focusDelay=-1;
        gust=emit=0;squall.Clear();sunAge=0;UpdateSun();nextWeather=dayLength+calm;
    }
    static Brush Glow(){
        var gradient=new RadialGradientBrush();
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(174,255,230,142),0));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(85,255,185,59),.24));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(24,255,163,53),.51));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,161,54),1));
        gradient.Freeze();return gradient;
    }
    static readonly Brush glow=Glow();
    static Pen Stroke(Brush b,double width){
        var p=new Pen(b,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        p.Freeze();return p;
    }

    public bool Automatic=true;
    public bool Strong;
    double gust,stormX,stormY,stormAge=99,nextWeather=5,focusDelay=-1,stormRadius,lean,windPhase;
    readonly Random wind=new Random(726);
    readonly List<Flake> squall=new List<Flake>();
    double emit;
    public void StopWeather(){
        stormAge=99;sunAge=1000;sun=0;gust=emit=0;squall.Clear();
        untilSun=double.PositiveInfinity;focusDelay=-1;nextWeather=calm;
    }
    public void TargetStorm(){if(allowStorm)focusDelay=3;}
    public void StartStorm(double x,double y){
        if(!allowStorm)return;
        sunAge=1000;sun=0;untilSun=stormLength+.4;stormAge=0;stormX=Limit(x,0,w);stormY=Limit(y,0,h);
        stormRadius=Limit(w*.135,92,215)*options.Scale("width");
        lean=wind.Next(2)==0?-1:1;windPhase=wind.NextDouble()*6.28;
        nextWeather=double.PositiveInfinity;calm=options["calm"];
        wind.NextDouble(); // preserve seeded snowfall distribution across versions
    }
    double Axis(double y){
        return stormX+(y-stormY)*lean*.17+Math.Sin(stormAge*.57+y*.009+windPhase)*stormRadius*.19;
    }
    double Band(double x,double y){
        if(gust<.001)return 0;
        double d=(x-Axis(y))/stormRadius;
        if(Math.Abs(d)>1.4)return 0;
        double t=Math.Max(0,1-d*d*.51);
        return gust*t*t*(.78+.22*Math.Cos(d*5+stormAge*.43));
    }
    double Breeze(double x,double y){
        return Band(x,y)*(lean*(56+29*Math.Cos(stormAge*1.3))+Math.Sin(y*.035+phase*3)*31);
    }
    static double Ease(double v){v=Limit(v,0,1);return v*v*(3-2*v);}
    void Weather(double dt,double mx,double my){
        nextWeather-=dt;stormAge+=dt;sunAge+=dt;untilSun-=dt;
        if(focusDelay>=0){
            focusDelay-=dt;
            if(focusDelay<0)StartStorm(mx,my);
        }else if(untilSun<=0){
            if(allowSun)StartSun();else StopWeather();
        }else if(Automatic&&nextWeather<=0){
            if(allowStorm)StartStorm(w*(.16+.68*wind.NextDouble()),h*.73);
            else if(allowSun)StartSun();
            else nextWeather=calm;
        }
        if(sunAge<dayLength)UpdateSun();else sun=0;
        gust=allowStorm?Ease(stormAge/2.3)*Ease((stormLength-stormAge)/3)*(Strong?1.35:1):0;
        emit+=gust*dt*(Count<60?25:54);
        while(emit>=1){
            emit--;
            if(squall.Count>=310)break;
            double y=wind.NextDouble()*(h+72)-72;
            double x=Axis(y)+(wind.NextDouble()+wind.NextDouble()-1)*stormRadius*1.18;
            double a=wind.NextDouble();
            squall.Add(new Flake{x=x,y=y,r=.62+1.75*a,v=82+a*91,t=wind.NextDouble()*6.28,ink=flakes[wind.Next(84)].ink});
        }
        for(int i=squall.Count-1;i>=0;i--){
            var f=squall[i];double old=f.y;
            f.age+=dt;
            f.x+=dt*(Breeze(f.x,f.y)+Math.Sin(phase*4+f.t)*24);
            f.y+=dt*(f.v+11*Math.Cos(phase*3+f.t));
            Shelf land=null;
            foreach(var s in edges)land=Catch(s,f,old,land);
            if(visible)land=Catch(rim,f,old,land);
            land=Catch(floor,f,old,land);
            if(!InVolume&&land!=null&&settleRate>0)land.Settle(f.x,f.r*settleRate);
            if(land!=null||f.y>=h||f.x<-8||f.x>w+8||f.age>6)squall.RemoveAt(i);
        }
    }
    // Airborne powder, generated independently of the precipitation flux.
    // Neither its amount nor the random stream affects any snow deposit.
    struct Spindrift {
        public double x,y,vx,vy,seed,z,extent;
    }
    readonly Random air=new Random(55679);
    Spindrift[] spindrift;
    double pulse;
    static readonly Pen[] trails={
        Stroke(Paint(39,200,221,248),.78),Stroke(Paint(74,218,234,255),.91),
        Stroke(Paint(121,230,244,255),1.12),Stroke(Paint(162,238,249,255),1.36),
        Stroke(Paint(139,243,248,255),1.98),Stroke(Paint(84,231,242,255),2.78)};
    static Brush Mist(){
        var b=new RadialGradientBrush(Color.FromArgb(30,198,219,248),Color.FromArgb(0,211,233,255));
        b.Freeze();return b;
    }
    static readonly Brush mist=Mist();
    void Sweep(double dt){
        if(gust<.001){spindrift=null;return;}
        int count=(int)Limit(1350*h/700.0*(stormRadius/160.0)*(Count<60?.57:1)*(Strong?1.42:1)*airCount,65,4200);
        double span=Math.Max(stormRadius*2.18,208);
        if(spindrift==null||spindrift.Length!=count){
            spindrift=new Spindrift[count];
            for(int i=0;i<count;i++){
                double z=air.NextDouble();
                spindrift[i]=new Spindrift{x=span*(air.NextDouble()*2-1),y=air.NextDouble()*(h+60)-30,
                    z=z*z,seed=air.NextDouble()*Math.PI*2,extent=.45+air.NextDouble()*.86};
            }
        }
        double t=stormAge;
        pulse=.75+.22*Math.Sin(3.3*t+windPhase)+.145*Math.Sin(5.2*t+1.3);
        for(int i=0;i<count;i++){
            var p=spindrift[i];
            double layer=205+p.z*538;
            double twist=t*3.8+p.y*.026+p.seed*.37;
            double wave=Math.Sin(twist+p.x*.009);
            p.vx=lean*layer*(.46+.63*pulse+.24*wave)*(Strong?1.31:1)*windSpeed;
            p.vy=layer*(.33+.27*Math.Sin(p.x*.016+twist)+.14*Math.Cos(p.seed-t*2));
            p.x+=dt*p.vx;p.y+=dt*p.vy;
            if(Math.Abs(p.x)>span)p.x-=2*span*Math.Sign(p.x);
            if(p.y>h+30)p.y-=h+60;
            if(p.y<-30)p.y+=h+60;
            spindrift[i]=p;
        }
    }
    void Whiteout(DrawingContext g){
        if(spindrift==null||gust<.001)return;
        double span=Math.Max(stormRadius*2.18,208),clock=stormAge;
        g.PushOpacity(Math.Min(1,gust)*Math.Min(1,.62+.43*pulse));
        for(int i=0;i<6;i++){
            double y=(h+190)*((clock*.069+i*.1667)%1)-95;
            double center=Axis(y)+stormRadius*.51*Math.Sin(clock*2.5+i*2.3);
            g.PushTransform(new RotateTransform(lean*19,center,y));
            g.DrawEllipse(mist,null,new Point(center,y),stormRadius*1.68,54+26*Math.Cos(clock+i));
            g.Pop();
        }
        for(int i=0;i<spindrift.Length;i++){
            var p=spindrift[i];
            double edge=Ease((span-Math.Abs(p.x))/(span*.62));
            if(edge<.06)continue;
            double x=Axis(p.y)+p.x;
            if(x < -20||x>w+20)continue;
            double streak=(.80+.25*Math.Cos(p.seed+clock*3))*p.extent*(.0088+.014*p.z)*(.5+.5*pulse);
            int index=(int)Limit((.4+5.65*p.z)*edge,0,5);
            double dx=streak*p.vx,dy=streak*p.vy;
            // A thin translucent tail gives the fast, nearby flakes a soft edge.
            if(index>=3){
                g.DrawLine(trails[1],new Point(x-dx*.37,p.y-dy*.37),new Point(x-dx,p.y-dy));
                g.DrawLine(trails[index],new Point(x,p.y),new Point(x-dx*.37,p.y-dy*.37));
            }else g.DrawLine(trails[index],new Point(x,p.y),new Point(x-dx,p.y-dy));
        }
        // A gust picks up loose powder just above each exposed edge.
        Lift(g,floor);
        if(visible)Lift(g,rim);
        foreach(var s in edges)if(s.y>12)Lift(g,s);
        g.Pop();
    }
    void Lift(DrawingContext g,Shelf shelf){
        double axis=Axis(shelf.y);
        if(axis<shelf.x-2*stormRadius||axis>shelf.x+shelf.w+2*stormRadius)return;
        for(int i=0;i<68;i++){
            double f=(stormAge*(.9+i%5*.24)+i*.61803)%1;
            double seed=(i*.38197)%1;
            double x=axis+stormRadius*(seed*2-1)+lean*(f-.5)*(100+17*(i%7));
            if(!shelf.Open(x))continue;
            int ix=(int)Limit((x-shelf.x)*320/shelf.w,0,320);
            if(shelf.snow[ix]<1.5)continue;
            double loft=5+3*(i%8);
            double y=Surface(shelf,x,0)-1-loft*Math.Sin(f*3.14159);
            g.DrawLine(trails[i%3],new Point(x,y),new Point(x-lean*(1.8+i%6),y+2.4*Math.Cos(f*Math.PI)));
        }
    }
    void DrawWeather(DrawingContext g){
        Whiteout(g);
        foreach(var f in squall){
            double r=f.r*Ease(f.age*3)*Ease((6-f.age)*2);
            double slant=(Breeze(f.x,f.y)+Math.Sin(phase*4+f.t)*24)/f.v;
            g.DrawEllipse(f.ink,null,new Point(f.x,f.y),r*.74,r);
            g.DrawEllipse(f.ink,null,new Point(f.x-slant*r*.9,f.y-r*.8),r*.44,r*.56);
        }
    }
    class Flake { public double x,y,r,v,t,age; public Brush ink; }
    readonly Random random=new Random(125);
    readonly Flake[] flakes=new Flake[240];


    static Brush Grain(){
        var rng=new Random(43);
        byte[] pixels=new byte[128*128*4];
        for(int i=0;i<pixels.Length;i+=4){
            int v=232+rng.Next(-8,9)+rng.Next(-4,5);
            if(rng.Next(23)==0)v-=12;
            pixels[i]=(byte)(v+2);pixels[i+1]=(byte)v;pixels[i+2]=(byte)v;pixels[i+3]=255;
        }
        var bitmap=BitmapSource.Create(128,128,96,96,PixelFormats.Bgra32,null,pixels,512);
        bitmap.Freeze();
        var texture=new ImageBrush(bitmap){ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,98,98),TileMode=TileMode.Tile};
        texture.Freeze();return texture;
    }
    readonly Brush powder=Grain();
    // Soft packing marks travel with the snow. Diffuse illumination and
    // contact shadows stay in the scene as the material turns underneath.
    static Brush PackedSnow(){
        const int n=144;
        var rng=new Random(94);
        var pixels=new byte[n*n*4];
        for(int j=0;j<n;j++)for(int i=0;i<n;i++){
            double x=2.0*i/n-1,y=2.0*j/n-1;
            double bend=y+.14*Math.Sin(4*x+.6)+.032*Math.Sin(17*x+4*y)+.016*Math.Cos(36*x);
            double fold=bend+.27-.2*x*x+.09*x;
            double mottling=6.4*Math.Sin(8*y+x*4)+4*Math.Cos(x*12-9*y)+3*Math.Sin(21*x+y*19)+3*Math.Cos(25*bend);
            double tone=235+mottling-21*Math.Exp(-fold*fold*78)+12*Math.Exp(-(fold-.12)*(fold-.12)*123)
                +rng.Next(-11,12)+rng.Next(-8,9);
            int k=(i+n*j)*4;
            pixels[k]=(byte)Limit(tone+6,0,255);pixels[k+1]=(byte)Limit(tone+1,0,255);
            pixels[k+2]=(byte)Limit(tone-2,0,255);pixels[k+3]=255;
        }
        var bitmap=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,pixels,n*4);
        bitmap.Freeze();var b=new ImageBrush(bitmap);b.Freeze();return b;
    }
    static Brush SnowLight(){
        var b=new RadialGradientBrush{GradientOrigin=new Point(.28,.18),Center=new Point(.37,.29),RadiusX=.69,RadiusY=.71};
        b.GradientStops.Add(new GradientStop(Color.FromArgb(169,255,255,254),0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(47,254,254,253),.5));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(56,115,133,155),.88));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(90,106,124,149),1));
        b.Freeze();return b;
    }
    static readonly Brush packedSnow=PackedSnow(),light=SnowLight();
    static readonly Brush contactShade=new RadialGradientBrush(Color.FromArgb(95,51,72,97),Color.FromArgb(0,86,117,141));
    static int serial;
    void Lump(DrawingContext g,Orb q){
        double k=q.blend*q.blend*(3-2*q.blend);
        double r=q.r-(q.r-q.oldR)*k,rest=q.bed==null?0:q.load;
        if(q.joining!=null){
            var small=q.joining;
            g.PushTransform(new TranslateTransform(q.x+k*q.joinX,q.y+k*q.joinY+q.r-r));
            g.PushTransform(new ScaleTransform(Math.Sqrt(k),Math.Sqrt(k)));
            g.PushTransform(new TranslateTransform(-small.x,-small.y));
            Lump(g,small);g.Pop();g.Pop();g.Pop();
        }
        double squash=q.press+.021*rest;
        double ry=r*(1-squash),rx=r*(1+squash*.72);
        double y=q.y+(q.r-r)*rest+r*(squash+.039*rest),seed=q.seed;
        var shape=new StreamGeometry();
        using(var c=shape.Open()){
            for(int i=0;i<56;i++){
                double a=i*Math.PI/28,t=a-q.angle+seed;
                double rough=1+.028*Math.Sin(3*t)+.017*Math.Sin(5*t+seed)+.011*Math.Cos(8*t-1)+.005*Math.Sin(13*t+2*seed);
                double dy=Math.Sin(a)*rough;
                if(dy>.75)dy-=rest*.022*Math.Pow((dy-.75)*4,2);
                var p=new Point(rx*Math.Cos(a)*rough,ry*dy);
                if(i==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);
            }
        }
        shape.Freeze();
        g.PushTransform(new TranslateTransform(q.x,y));
        g.PushClip(shape);
        g.PushTransform(new RotateTransform(q.angle*180/Math.PI+seed*39));
        g.DrawRectangle(packedSnow,null,new Rect(-r*1.23,-r*1.23,r*2.46,r*2.46));
        g.Pop();g.Pop();
        g.DrawGeometry(light,null,shape);
        if(sun>.02){
            var lightDir=new Vector(SunX-q.x,SunY-y);
            if(lightDir.LengthSquared>1)lightDir.Normalize();
            g.PushClip(shape);g.PushOpacity(solar.visibility);
            g.DrawEllipse(SolarLight.Get(solar.low).snow,null,new Point(lightDir.X*r,lightDir.Y*r),r*1.85,r*1.85);
            g.Pop();g.Pop();
            double heat=sun*DirectHeat(q);
            if(heat>.01){
                // A warm patch follows the sun-facing side of the snow.
                g.PushClip(shape);
                g.PushOpacity(heat*.88);
                var hot=new Point(SunX-q.x,SunY-y);
                double span=r+SunRadius+26;
                g.DrawEllipse(glow,null,hot,span,span);
                g.Pop();g.Pop();
            }
        }
        g.Pop();
    }
    static Brush Paint(byte a,byte r,byte g,byte b){var p=new SolidColorBrush(Color.FromArgb(a,r,g,b));p.Freeze();return p;}
    double w,h,last=-1000,ly=-1000,phase;
    public int Count=84;
    readonly SnowLink link;
    public Drift(double width,double height,Tuning values=null,SnowLink connection=null){
        link=connection;
        Loaded+=delegate{presentLive=true;};
        Unloaded+=delegate{presentLive=false;};
        options=values??new Tuning();
        enableDesktop=values!=null;
        w=width; h=height;floor=new Shelf(w,h){ground=true};SetupWorld();SetUpWater();Configure();

        var more=new Random(7614);
        for(int i=0;i<flakes.Length;i++){
            var generator=i<84?random:more;
            double s=generator.NextDouble();
            flakes[i]=new Flake{x=generator.NextDouble()*w,y=generator.NextDouble()*h,r=.65+1.22*s,v=17+s*36,t=generator.NextDouble()*6.28,ink=Paint((byte)(55+130*s),244,249,255)};
        }
    }
    public void Step(double dt,double mx,double my){
        if(link!=null){
            Flight shot;
            for(int i=0;i<4&&link.Take(out shot);i++)Enter(shot);
        }
        phase+=dt;Weather(InVolume?WeatherInterval():dt,mx,my);Sweep(dt);
        for(int i=0;i<Count;i++)Fall(flakes[i],dt);
        if(InVolume)VolumeStep(dt,mx,my);
        else{Physics(dt,mx,my);if(allowWater)Flow(dt);}
        InvalidateVisual();
    }
    internal void Enter(Flight shot){
        if(InVolume){fluid.Enter(shot);return;}
        double x=shot.inset>0?(shot.vx>0?w-shot.r-shot.inset:shot.r+shot.inset)
                             :(shot.vx>0?shot.r+1:w-shot.r-1);
        var q=new Orb{x=x,y=Math.Min(h-shot.r,shot.y*h),v=shot.vx,u=shot.vy,
                      r=shot.r,loose=shot.loose,angle=shot.angle,spin=shot.spin,visitor=true};
        balls.Add(q);Fit(q);
    }
    internal void TestThrow(){
        int route=link==null?0:link.ExitRoute;
        if(route==0)return;
        Enter(new Flight{y=(float)Math.Max(.32,(h-108)/h),r=15,vx=690*Math.Sign(route),
                         vy=-230,spin=9*Math.Sign(route),z=.5f,inset=(float)Math.Min(170,w*.2)});
    }
    Shelf Catch(Shelf s,Flake f,double old,Shelf best){
        if(s.y<=12||s.y<old||s.y>f.y+options["height"]+2||!s.Open(f.x))return best;
        double line=s.y-Smooth(s,(int)Limit((f.x-s.x)*320/s.w,0,320));
        if(old<=line&&f.y>=line&&(best==null||s.y<best.y))return s;
        return best;
    }
    void Fall(Flake f,double dt){
        double old=f.y;
        f.y+=dt*f.v*fallSpeed;
        f.x+=dt*(Breeze(f.x,f.y)*.58+6*Math.Sin(phase*.52)+11*Math.Sin(phase*1.4+f.t)+motion.side*f.v*1.35);
        if(f.x<0)f.x+=w; if(f.x>w)f.x-=w;
        Shelf contact=null;
        if(f.r>1.06){
            foreach(var s in edges)contact=Catch(s,f,old,contact);
            if(visible)contact=Catch(rim,f,old,contact);
        }
        contact=Catch(floor,f,old,contact);
        if(contact!=null||f.y>=h){
            if(!InVolume&&sunAge>=dayLength&&settleRate>0)(contact??floor).Settle(f.x,f.r*settleRate);
            f.x=random.NextDouble()*w; f.y=-3;
        }
    }
    // Small wind-blown grains appear near a new ledge, settle into its surface
    // and taper off once a continuous bank has formed.
    void Flurry(DrawingContext g,Shelf s){
        if(s.y<20||s.time>16||sunAge<dayLength||settleRate<=0)return;
        int n=(int)Math.Min(52,s.w/(s.preview?10:18));
        for(int k=0;k<n;k++){
            double offset=(k*.61803398875)%1;
            double speed=.63+(k*1.41421%1)*.7;
            double t=s.time*speed+offset,cycle=Math.Floor(t);
            if(cycle<1)continue;
            t-=cycle;
            double px=s.x+s.w*((k*.73879+cycle*.38197)%1)+5*Math.Sin(k+t*3.7);
            if(!s.Open(px))continue;
            int i=(int)Limit((px-s.x)*320/s.w,0,320);
            double r=(.7+.59*(k%3))*(1-Math.Min(1,s.time/16))*Math.Min(1,t*4);
            if(r<.12)continue;
            g.DrawEllipse(flakes[(k*13)%flakes.Length].ink,null,new Point(px,s.y-Smooth(s,i)-(1-t)*(23+12*(k%3))),r*.72,r);
        }
    }
    double Smooth(Shelf s,int i){
        double sum=0;
        for(int j=-3;j<=3;j++)sum+=s.snow[(int)Limit(i+j,0,320)]*(4-Math.Abs(j));
        return sum/16;
    }
    static readonly Brush bankLight=BankLighting();
    static Brush BankLighting(){
        var brush=new LinearGradientBrush();
        brush.StartPoint=new Point(.5,0);brush.EndPoint=new Point(.5,1);
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(135,255,255,255),0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(48,254,253,251),.42));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(23,198,207,220),.76));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(57,134,145,162),1));
        brush.Freeze();return brush;
    }
    static readonly Pen crest=new Pen(Paint(110,255,255,255),.65);
    void ShelfArt(DrawingContext g,Shelf s){
        var snow=new StreamGeometry();
        double[] surface=s.render;
        for(int i=0;i<=320;i++)surface[i]=Smooth(s,i);
        bool roof=s.y<=10;
        double high=0;
        using(var c=snow.Open()){
            for(int i=0;i<=320;i++){
                double edge=Math.Min(i,320-i)*s.w/320;
                double a=s==floor?1:Math.Min(1,edge/Math.Max(10,surface[i]*1.5));
                double taper=Math.Sqrt(a*(2-a));
                double grain=Math.Min(1,surface[i]/6)*s.fine[i];
                double depth=Limit(taper*(surface[i]+grain),0,s.Ceiling);
                high=Math.Max(high,depth);
                double u=s.x+i*s.w/320;
                double top=roof?0:s.y-depth;
                double sag=depth/(depth+5)*s.fringe[i];
                s.bottom[i]=roof?Math.Max(0,depth+sag*.56-.8):s.y+(s==floor?0:sag);
                if(i==0)c.BeginFigure(new Point(u,top),true,true);
                else c.LineTo(new Point(u,top),depth>1.3&&!roof,true);
            }
            for(int i=320;i>=0;i--)c.LineTo(new Point(s.x+i*s.w/320,s.bottom[i]),false,true);
        }
        snow.Freeze();
        if(high>.03){
            g.DrawGeometry(powder,null,snow);
            g.DrawGeometry(bankLight,high>2?crest:null,snow);
            if(s==floor)WetSnow(g,snow);
            SunOnBank(g,s,snow);
            foreach(var q in balls)if(q.bed==s&&q.load>.08&&Shown(q)){
                g.PushClip(snow);g.PushOpacity(q.load);
                g.DrawEllipse(contactShade,null,new Point(q.x,Surface(s,q.x,0)),q.r*.85,q.r*.21);
                g.Pop();g.Pop();
            }
        }
        Flurry(g,s);
    }
    public Geometry panelMask;
    protected override void OnRender(DrawingContext g){
        if(OutletHeight>0)g.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
        if(panelMask!=null)g.PushClip(panelMask);
        Sunlight(g);
        if(sun<1){
        if(sun>0)g.PushOpacity(1-sun);
        for(int i=0;i<Count;i++){
            Flake f=flakes[i];g.DrawEllipse(f.ink,null,new Point(f.x,f.y),f.r*.84*flakeSize,f.r*flakeSize);
        }
        if(sun>0)g.Pop();
        DrawWeather(g);
        }
        if(InVolume){Render3(g);return;}
        if(allowWater)DrawWater(g);
        foreach(var q in balls){
            if(!Shown(q)||q.bed==null)continue;
            Lump(g,q);
        }
        if(panelMask!=null)g.Pop();
        foreach(var q in balls)if(q.bed==null)Lump(g,q);
        DrawFragments(g);
        if(panelMask!=null)g.PushClip(panelMask);
        if(allowWater)DrawPools(g);
        foreach(var s in edges)foreach(var part in s.pieces){
            g.PushClip(new RectangleGeometry(part));ShelfArt(g,s);g.Pop();
        }
        ShelfArt(g,floor);if(visible){
            if(rim.pieces==null)ShelfArt(g,rim);
            else foreach(var part in rim.pieces){g.PushClip(new RectangleGeometry(part));ShelfArt(g,rim);g.Pop();}
        }
        if(panelMask!=null)g.Pop();
        if(OutletHeight>0){g.Pop();if(allowWater)DrawOutlets(g);}
    }

    void Mature(){
        for(int i=0;i<500;i++){
            foreach(var s in edges)s.Refill(.1);
            if(visible)rim.Refill(.1);floor.Refill(.1);
        }
    }
    static void Preview(){
        var d=new Drift(760,220){Automatic=false};
        d.Track(new Rect(37,156,686,64));d.Mature();
        for(int i=0;i<88;i++)d.Step(.016,680-i*4,150);
        for(int i=0;i<38;i++)d.Step(.016,220,50);
        d.balls.Add(new Orb{x=565,y=136,r=19,bed=d.rim});
        d.Measure(new Size(760,220));d.Arrange(new Rect(0,0,760,220));
        var target=new RenderTargetBitmap(1140,330,144,144,PixelFormats.Pbgra32);
        var bg=new DrawingVisual();
        using(var c=bg.RenderOpen()){
            c.DrawRectangle(Paint(255,25,25,25),null,new Rect(0,0,760,220));
            c.DrawRoundedRectangle(Paint(255,50,50,50),null,new Rect(37,156,686,75),18,18);
        }
        target.Render(bg);target.Render(d);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));
        using(var stream=File.Create("snow6.png"))png.Save(stream);
    }
    static void TestSolarPickup(){
        const double tick=1.0/60;
        double[] losses=new double[3];
        double[] offsets={0,76,360};
        for(int n=0;n<offsets.Length;n++){
            var scene=new Drift(1280,672){Automatic=false};
            scene.StartSun();scene.Weather(Day*.5,0,0);
            scene.Enter(new Flight{y=(float)((scene.SunY+offsets[n])/scene.h),vx=244,r=25,z=.5f});
            var ball=scene.balls[0];ball.x=scene.SunX;ball.y=scene.SunY+offsets[n];
            ball.body.SetTransform(Vec(ball.x,ball.y),0);ball.body.LinearVelocity=V.Zero;
            scene.Grab(ball,new Point(ball.x,ball.y));
            for(int i=0;i<30;i++){
                var target=new Point(scene.SunX,scene.SunY+offsets[n]);
                scene.Drag(target,tick);scene.Step(tick,target.X,target.Y);
            }
            losses[n]=25-ball.r;
            if(scene.held!=ball||scene.pull==null||Math.Abs(ball.fitted-ball.r)>.23)
                throw new Exception("drag fixture during solar thaw");
            if(n==0){
                double start=ball.r;
                for(int i=0;i<30;i++){
                    scene.Drag(new Point(scene.SunX,scene.SunY+360),tick);
                    scene.Step(tick,scene.SunX,scene.SunY+360);
                }
                if(scene.held==null||ball.r<start-5||ball.r>=start)throw new Exception("moving away");
            }
            scene.Release();
        }
        if(losses[0]<13.8||losses[0]<6*losses[2]||losses[1]>=losses[0]||losses[1]<=losses[2]||
           Math.Abs(losses[2]-2.02)>.01)throw new Exception("2D radiant falloff");
        Console.WriteLine("PASS held radius lost in 0.5 s: contact {0:F2}, nearby {1:F2}, far below {2:F2}",
            losses[0],losses[1],losses[2]);
        foreach(int fps in new[]{30,60,120}){
            var scene=new Drift(1280,672){Automatic=false};
            scene.StartSun();scene.Weather(Day*.5,0,0);
            var ball=new Orb{x=scene.SunX,y=scene.SunY,r=25};
            scene.balls.Add(ball);scene.Grab(ball,new Point(ball.x+9,ball.y+5));
            double dt=1.0/fps,t=0;
            while(scene.held!=null&&t<2){
                scene.Drag(new Point(scene.SunX,scene.SunY),dt);
                scene.Step(dt,scene.SunX,scene.SunY);t+=dt;
            }
            if(t<.83||t>.91||scene.held!=null||scene.pull!=null||ball.body!=null||
               scene.balls.Count!=0||scene.fragments.Count!=0||scene.breaks!=0)
                throw new Exception("melted ball still attached");
            scene.Release();scene.StopWeather();
            var next=new Orb{x=scene.SunX,y=100,r=25};
            scene.balls.Add(next);scene.Grab(next,new Point(next.x,next.y));
            for(int i=0;i<fps;i++)scene.Step(dt,30,40);
            if(scene.held!=next||next.r!=25)throw new Exception("fresh grab without sun");
            scene.Release();
            Console.WriteLine("PASS complete melt {0} fps in {1:F3} s, clean release and re-grab",fps,t);
        }
    }
    public static void Test(){Preview();
        Console.WriteLine("Solver {0}, 180 Hz",typeof(B.World).Assembly.GetName().FullName);
        var sim=new Drift(1280,672){Automatic=false};
        var front=new Pane{id=(IntPtr)1,bounds=new Rect(350,110,300,350)};
        var back=new Pane{id=(IntPtr)2,bounds=new Rect(200,195,700,80)};
        var low=new Pane{id=(IntPtr)3,bounds=new Rect(50,290,1050,120)};
        sim.Windows(new List<Pane>{front,back,low});
        if(sim.windows[back.id].Open(450)||!sim.windows[back.id].Open(700))throw new Exception("overlap");
        var drop=new Orb{x=646,y=96,r=13,v=188,bed=sim.windows[front.id]};
        sim.balls.Add(drop);sim.Evolve(1.7);
        if(drop.bed!=sim.windows[back.id])throw new Exception("cascade 1 x="+drop.x+" y="+drop.y);
        drop.x=895;drop.body.SetTransform(Vec(895,drop.y),(float)drop.angle);drop.body.LinearVelocity=Vec(130,0);
        sim.Evolve(1.6);
        if(drop.bed!=sim.windows[low.id])throw new Exception("cascade 2");
        if(sim.stepsTaken!=594||sim.contactsSeen==0)throw new Exception("solver participation");
        Console.WriteLine("PASS partial occlusion and two ledge drops");
        var collide=new Drift(900,650);
        var one=new Orb{x=160,y=300,r=16,v=120};
        var two=new Orb{x=200,y=300,r=16,v=-120};
        collide.balls.Add(one);collide.balls.Add(two);collide.Evolve(.06);
        if(one.v>=0||two.v<=0||collide.balls.Count!=2)throw new Exception("bounce");
        var merge=new Drift(900,650);
        var tiny=new Orb{x=160,y=300,r=13,v=120};
        var large=new Orb{x=201,y=300,r=25,v=-120};
        double total=tiny.Mass+large.Mass;
        merge.balls.Add(tiny);merge.balls.Add(large);merge.Evolve(.05);
        if(merge.balls.Count!=1||large.joining!=tiny||large.blend<.65||Math.Abs(large.Mass-total)>.0001)throw new Exception("merge");
        merge.Evolve(.40);if(large.joining!=null||tiny.body!=null)throw new Exception("join release");
        Console.WriteLine("PASS momentum, unequal merge, volume, joint cleanup");
        foreach(double interval in new double[]{.016,.033,.065}){
            var flight=new Drift(1280,672);
            var projectile=new Orb{x=220,y=470,r=19,v=400,u=-610};
            flight.balls.Add(projectile);
            double t=0;
            while(t<.71){
                flight.Step(interval,80,80);t+=interval;
                if(Math.Abs(projectile.x-220-400*t)>6||Math.Abs(projectile.y-(470-610*t+710*t*t))>7)throw new Exception("trajectory");
            }
            while(t<1.45 && flight.balls.Count>0){flight.Step(interval,80,80);t+=interval;}
            if(flight.fragments.Count==0||flight.balls.Count!=0)throw new Exception("fast throw");
            Console.WriteLine("PASS arc and burst dt="+interval);
        }
        var desk=new Drift(1280,672){Automatic=false};
        var popup=new Pane{id=(IntPtr)88,preview=true,bounds=new Rect(270,490,216,175)};
        if(!Pane.Thumbnail("Xaml_WindowedPopupClass",true,popup.bounds,672))throw new Exception("popup filter");
        desk.Windows(new List<Pane>{popup});desk.Track(new Rect(220,542,810,112));
        var fresh=desk.windows[popup.id];
        double lastDepth=-1;
        for(int n=0;n<=1800;n++){
            if(n==0||n==30||n==120||n==300||n==600||n==1800){
                double avg=0,composer=0;int empty=0;
                for(int i=0;i<=320;i++){
                    avg+=fresh.snow[i]/321;composer+=desk.rim.snow[i]/321;
                    if(fresh.snow[i]==0)empty++;
                }
                Console.WriteLine("t={0:F1}s popup={1:F2} input={2:F2} bare={3}",n/60.0,avg,composer,empty);
                if(avg<lastDepth||n==0&&avg!=0||n==30&&(empty==0||empty==321)||n==120&&(avg<1||avg>7)||n==1800&&avg<10)throw new Exception("deposition");
                lastDepth=avg;
            }
            desk.Step(1.0/60,0,0);
        }
        if(desk.rim.Open(385)||!desk.rim.Open(670))throw new Exception("popup overlap");
        for(int i=0;i<24;i++)desk.Step(.016,300+i*4,485);
        if(desk.balls.Count==0||desk.balls[0].bed!=desk.windows[popup.id])throw new Exception("thumbnail snow");
        desk.Windows(new List<Pane>());desk.Track(new Rect(220,542,810,112));
        if(desk.edges.Count>0||desk.balls[0].bed!=null||!desk.rim.Open(385))throw new Exception("popup cleanup");
        Console.WriteLine("PASS shell thumbnail, input clipping, removal");
        var switching=new Drift(1280,672);
        var area=new Rect(140,500,730,140);
        switching.TrackInput((IntPtr)78,area);switching.Mature();
        switching.TrackInput((IntPtr)81,area);
        if(switching.rim.snow[90]!=0)throw new Exception("instant transfer");
        switching.TrackInput((IntPtr)78,area);
        if(switching.rim.snow[90]<9)throw new Exception("lost previous snow");
        var sky=new Drift(1280,672);
        var high=new Orb{x=250,y=230,u=-930,r=20};
        sky.balls.Add(high);for(int i=0;i<34;i++)sky.Step(.015,100,600);
        if(high.y>=0||high.u>=0)throw new Exception("ceiling reversal");
        for(int i=0;i<40;i++)sky.Step(.015,100,600);
        if(high.y<0||high.u<=0)throw new Exception("reentry");
        Console.WriteLine("PASS independent browser snow and projectile above screen");
        var roof=new Drift(1280,672);
        var fullPane=new Pane{id=(IntPtr)99,bounds=new Rect(0,0,1280,672)};
        var obscured=new Pane{id=(IntPtr)98,bounds=new Rect(60,215,850,220)};
        roof.Windows(new List<Pane>{fullPane,obscured});
        if(roof.edges.Count!=0||roof.windows.ContainsKey(fullPane.id))throw new Exception("full screen edge");
        fullPane.bounds=new Rect(0,0,1050,400);fullPane.maximized=true;
        roof.Windows(new List<Pane>{fullPane});
        if(roof.edges.Count!=0)throw new Exception("zoomed frame");
        fullPane.maximized=false;roof.Windows(new List<Pane>{fullPane});
        if(roof.edges.Count!=1)throw new Exception("restored frame");
        Console.WriteLine("PASS maximized and borderless top suppression, occlusion and restored window");
        roof.Track(new Rect(160,490,980,140));roof.Mature();
        for(int i=0;i<36;i++)roof.Step(.016,450+i*4,5);
        if(roof.balls.Count!=1)throw new Exception("roof roll");
        var falling=roof.balls[0];
        for(int i=0;i<20;i++)roof.Step(.016,600,100);
        if(falling.y<40||falling.bed!=null)throw new Exception("ceiling");
        for(int i=0;i<90;i++)roof.Step(.016,600,100);
        if(roof.breaks!=1||roof.returned<=0)throw new Exception("roof burst");
        Console.WriteLine("PASS ceiling detachment and high drop fragmentation");

        // Boundary cases use a dry bed so that snowfall cannot hide any
        // transfer error. Velocity is checked on both sides of the threshold.
        foreach(double radius in new[]{10.0,20,30,43}){
            foreach(double under in new[]{0.0,20.0,50.0}){
                double critical=CriticalSpeed(radius,under),dropHeight=critical*critical/(2*Gravity);
                Console.WriteLine("r={0} bed={1} threshold={2:F1} height={3:F1}",radius,under,critical,dropHeight);
                foreach(int sign in new[]{-1,1}){
                    var world=new Drift(900,650){Automatic=false};
                    for(int j=0;j<=320;j++)world.floor.snow[j]=under;
                    var q=new Orb{x=445,r=radius};
                    q.y=world.Surface(world.floor,q.x,0)-q.r-dropHeight-sign*8;
                    double start=world.floor.Total()+q.Mass;
                    world.balls.Add(q);
                    world.Evolve(3.0);
                    if((sign>0)!=(world.breaks==1))throw new Exception("threshold: "+radius+"/"+under+"/"+sign);
                    if(sign<0&&(q.bed!=world.floor||Math.Abs(q.u)>.1))throw new Exception("rest");
                    double after=world.floor.Total()+(world.balls.Count==0?0:q.Mass);
                    if(world.fragments.Count>0||Math.Abs(start-after)>1e-5)throw new Exception("material transfer");
                }
            }
        }
        var dry=new Drift(1000,680){Automatic=false};
        dry.Windows(new List<Pane>{new Pane{id=(IntPtr)74,bounds=new Rect(320,374,200,100)}});
        var deck=dry.windows[(IntPtr)74];
        var big=new Orb{x=500,y=65,r=32,v=18,loose=706};
        double starting=big.Mass;
        dry.balls.Add(big);
        for(int i=0;i<620;i++){
            dry.Evolve(.005);
            double live=deck.Total()+dry.floor.Total();
            foreach(var z in dry.fragments)live+=z.volume;
            foreach(var z in dry.balls)live+=z.Mass;
            if(Math.Abs(live-starting)>1e-5)throw new Exception("in-flight loss");
        }
        Console.WriteLine("PASS split: total {0:F3}, upper {1:F3}, lower {2:F3}, recovered {3:F3}",starting,deck.Total(),dry.floor.Total(),dry.returned);
        if(dry.breaks!=1||dry.fragments.Count!=0||deck.Total()<10||dry.floor.Total()<10)throw new Exception("debris split");
        double balance=dry.floor.Total();
        var collected=new Orb{x=295,r=1.8};
        balance+=collected.Mass;
        for(int i=0;i<380;i++)dry.floor.Gather(collected,296+i);
        if(collected.loose<10||Math.Abs(balance-dry.floor.Total()-collected.Mass)>.00001)throw new Exception("roll picked up too much");
        Console.WriteLine("PASS recollected {0:F2} from fragments",collected.loose);
        var full=new Shelf(225,648);
        for(int i=0;i<=320;i++)full.snow[i]=64;
        double limitStart=full.Total();
        full.Deposit(73,32222,14);full.Refill(.1);
        if(Math.Abs(full.Total()-limitStart-32222)>.0001)throw new Exception("overflow");
        var squallTest=new Drift(1280,672){Automatic=false};
        squallTest.StartStorm(330,670);
        for(int i=0;i<470;i++)squallTest.Step(.025,0,0);
        double near=0,far=0,peak=0;
        for(int i=0;i<=320;i++){
            double val=squallTest.floor.snow[i];
            if(i>=68&&i<98)near+=val/30;
            if(i>=258&&i<288)far+=val/30;
            peak=Math.Max(peak,val);
        }
        Console.WriteLine("PASS weather near={0:F2} far={1:F2} peak={2:F2}",near,far,peak);
        if(near<far*1.8||peak>64.0001)throw new Exception("storm");
        var shot=new Drift(1280,672){Automatic=false};
        var lower=new Orb{x=500,y=640,bed=shot.floor,r=30};
        shot.balls.Add(lower);shot.balls.Add(new Orb{x=500,y=598,r=13,u=970});
        shot.Evolve(.016);
        if(shot.breaks!=1||shot.balls.Count!=1||shot.fragments.Count==0)throw new Exception("air collision");
        Console.WriteLine("PASS high speed impact into another ball");

        double old=deck.Total();deck.MoveTo(306,deck.y,115,dry);
        double changed=deck.Total();
        foreach(var fragment in dry.fragments)changed+=fragment.volume;
        deck.MoveTo(306,deck.y,211,dry);
        double widened=deck.Total();
        foreach(var fragment in dry.fragments)widened+=fragment.volume;
        if(Math.Abs(old-changed)>.0001||Math.Abs(changed-widened)>.0001||deck.snow[318]!=0)
            throw new Exception("window scaling");
        Console.WriteLine("PASS resize preserves mass and keeps the new edge bare");

        foreach(int direction in new int[]{-1,1}){
            serial=17;
            var d=new Drift(1280,672){Automatic=false};
            d.Track(new Rect(250,610,780,60));d.Mature();
            for(int i=0;i<70;i++)d.Step(1.0/60,640+direction*(149+i*5),605);
            if(d.balls.Count!=1)throw new Exception("multiple seeds: "+d.balls.Count);
            var q=d.balls[0];
            Console.WriteLine("drop sample: x={0:F1} y={1:F1} r={2:F1} vy={3:F1} on floor={4}",q.x,q.y,q.r,q.u,q.bed==d.floor);
            if(q.r<14||q.y<603||q.bed==d.rim)throw new Exception("near edge "+direction+" y="+q.y);
            for(int i=0;i<90;i++)d.Step(1.0/60,120,150);
            if(q.bed!=d.floor||d.Hit(new Point(q.x,q.y))!=q)throw new Exception("pick");
            double x=q.x,y=q.y;
            d.Grab(q,new Point(x,y));
            for(int i=0;i<18;i++){d.Drag(new Point(x,y-2),.016);d.Evolve(.016);}
            d.Release();d.Evolve(.32);
            if(q.bed!=d.floor||d.breaks!=0)throw new Exception("gentle");
            x=q.x;y=q.y;d.Grab(q,new Point(x,y));
            for(int i=0;i<9;i++){d.Drag(new Point(x,y-(i+1)*15),.02);d.Evolve(.02);}
            d.Release();
            if(q.u>-420||d.pull!=null||q.y>=y-70)throw new Exception("launch");
            d.Evolve(2.65);
            if(d.breaks!=1||d.balls.Count>0||d.fragments.Count>0||Math.Abs(d.released-d.returned)>.001)throw new Exception("throw burst and recover");
            Console.WriteLine("PASS roll across edge {0}, shallow fall, pickup, gentle release, throw and recover",direction);
        }
        var narrow=new Drift(1000,680){Automatic=false};
        narrow.Track(new Rect(130,620,790,60));
        narrow.balls.Add(new Orb{x=535,y=648,r=30,bed=narrow.floor});
        narrow.balls.Add(new Orb{x=506,y=589,r=29,bed=narrow.rim});
        for(int k=0;k<280;k++){
            narrow.Evolve(.017);
            if(narrow.balls.Count!=2||narrow.balls[0].y<640||narrow.balls[1].y>601||Math.Abs(narrow.balls[1].v)>320)throw new Exception("gap launched");
        }
        Console.WriteLine("PASS tight gap without piercing or launch");
        var crowded=new Drift(1200,680){Automatic=false};
        double qty=0;
        for(int i=0;i<18;i++){
            var snowball=new Orb{x=72+i*61,r=15+i%5,y=111+i%7*12,v=i%2==0?38:-38};
            qty+=snowball.Mass;crowded.balls.Add(snowball);
        }
        int peakN=0;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<190;i++){
            crowded.Evolve(1.0/60);
            peakN=Math.Max(peakN,crowded.fragments.Count);
            foreach(var q in crowded.fragments)if(double.IsNaN(q.x)||double.IsNaN(q.y))throw new Exception("NaN");
        }
        Console.WriteLine("stress {0} broken, {1} live {2} left, {3} on floor, expected {4}",crowded.breaks,crowded.balls.Count,crowded.fragments.Count,crowded.floor.Total(),qty);
        foreach(var survivor in crowded.balls)Console.WriteLine("live={0:F2},{1:F2} speed={2:F1}/{3:F1} r={4:F2}",survivor.x,survivor.y,survivor.u,survivor.v,survivor.r);
        if(crowded.fusions!=2||crowded.breaks!=16||crowded.balls.Count!=0||crowded.fragments.Count!=0||Math.Abs(qty-crowded.floor.Total())>.01)throw new Exception("stress");
        Console.WriteLine("PASS 18 simultaneous drops, 2 fusions, 16 breaks, {0} fragments at peak, steps took {1} ms",peakN,clock.ElapsedMilliseconds);
        serial=5;
        var seasons=new Drift(1280,672);
        seasons.TrackInput((IntPtr)77,new Rect(145,498,818,80));
        seasons.Mature();var hidden=seasons.rim;
        seasons.TrackInput((IntPtr)87,new Rect(145,498,818,80));
        seasons.StartStorm(483,490);
        int gusts=0,days=0;bool lastGust=false,lastSun=false;
        double snowAtEnd=0,peakAir=0;
        for(int i=0;i<2820;i++){
            seasons.Step(1.0/60,-100,-100);
            if(seasons.gust>0&&!lastGust)gusts++;
            if(seasons.sun>0&&!lastSun)days++;
            lastGust=seasons.gust>0;lastSun=seasons.sun>0;
            if(lastGust&&lastSun)throw new Exception("overlapping sun and storm");
            if(seasons.spindrift!=null)peakAir=Math.Max(peakAir,seasons.spindrift.Length);
            if(i==855)snowAtEnd=seasons.floor.Total();
            if(i==1000&&(seasons.floor.Total()>=snowAtEnd||seasons.floor.Total()<1000))throw new Exception("abrupt thaw");
            if(i==2010&&(hidden.Total()>.01||seasons.floor.Total()>.01||seasons.rim.Total()>.01))throw new Exception("uncleared");
        }
        if(gusts!=2||days!=1||peakAir<900||seasons.floor.Total()<500)throw new Exception("cycle");
        seasons.StartSun();seasons.Step(.065,10,10);
        if(seasons.sun<=0||seasons.gust!=0||seasons.squall.Count!=0)throw new Exception("sun");
        seasons.StopWeather();seasons.Automatic=false;
        seasons.TargetStorm();for(int i=0;i<62;i++)seasons.Step(.05,712,280);
        if(seasons.stormX!=712||seasons.stormY!=280||seasons.gust<=0)throw new Exception("targeted storm");
        Console.WriteLine("PASS storm, progressive sun, hidden snow thaw, regrowth, manual sun and aimed storm");
        foreach(bool strong in new[]{false,true}){
            serial=27;
            var windtest=new Drift(1280,672){Automatic=false,Strong=strong};
            windtest.Windows(new List<Pane>{new Pane{id=(IntPtr)59,bounds=new Rect(101,370,310,90)}});
            windtest.Track(new Rect(240,562,760,110));windtest.StartStorm(432,560);
            for(int i=1;i<=840;i++){
                windtest.Step(1.0/60,80,125);
                if(i%120==0){
                    Console.WriteLine("snow {0} {1} {2:R} {3:R} {4:R}",strong,i,windtest.floor.Total(),windtest.rim.Total(),windtest.edges[0].Total());
                }
            }
        }
        TestSolarPickup();
        TestWeatherSwitches();
        VerifyMotion();
        VerifyFling();
        TestContact();
        TestWaterPhysics();
        TestWater();
        Volume3.Verify();
        VerifyDesktop();VolumeLab.Verify();VerifyLinks();VerifyPhones();
        var deskPreview=new WeatherDesk(new Tuning(),delegate{},delegate(string name){});
        deskPreview.VerifySwitch();
        deskPreview.VerifyWeatherControls();
        deskPreview.VerifyTiltControls();
        for(int page=0;page<7;page++)deskPreview.Snapshot(page,"panel"+page+".png");
        deskPreview.VerifyLinkLayout();
        deskPreview.Close();
        Console.WriteLine("PASS complete");
    }

}

class Snow : Window {
    readonly SnowLink network=new SnowLink();
    double linkRefresh;
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int n);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int n,int value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly F.NotifyIcon tray=new F.NotifyIcon();
    readonly System.Diagnostics.Stopwatch watch=System.Diagnostics.Stopwatch.StartNew();
    volatile Composer location;
    volatile bool closing;
    void MonitorComposer(){
        while(!closing){
            location=Composer.Read();
            Thread.Sleep(location==null?850:155);
        }
    }
    readonly TaskPreview taskPreview=new TaskPreview();
    double scan;
    IntPtr movingWindow;
    void PositionSnow(){
        var moving=settings.Is("shakeWindow")&&drift.held==null?WindowFlick.Dragged():IntPtr.Zero;
        if(moving!=movingWindow||watch.Elapsed.TotalSeconds>=scan){
            movingWindow=moving;
            var panes=Pane.Read(this,panel);
            var tip=taskPreview.Current;
            if(tip!=null && !panes.Exists(p=>p.preview)){
                var box=new Rect(PointFromScreen(tip.bounds.TopLeft),PointFromScreen(tip.bounds.BottomRight));
                panes.Insert(0,new Pane{id=tip.id,preview=true,bounds=box});
            }
            drift.Windows(panes,moving,watch.Elapsed.TotalSeconds);
            scan=watch.Elapsed.TotalSeconds+(moving==IntPtr.Zero?.064:.014);
        }
        var c=location;
        if(c==null||c.Handle!=Composer.GetForegroundWindow()){drift.Track(Rect.Empty);return;}
        var a=PointFromScreen(c.Bounds.TopLeft);
        var b=PointFromScreen(c.Bounds.BottomRight);
        drift.TrackInput(c.Handle,new Rect(a,b));
    }
    Drift drift; double previous; Rect area; bool paused;
    readonly Window grip=new Window{Title="Snowball",AllowsTransparency=true,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,ShowActivated=false,Focusable=false,Topmost=true,Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.Hand};
    double stamp;
    Point Pointer(){
        var p=F.Cursor.Position;return PointFromScreen(new Point(p.X,p.Y));
    }
    void SetupGrip(){
        grip.Content=new System.Windows.Shapes.Ellipse{Fill=new SolidColorBrush(Color.FromArgb(8,255,255,255))};
        grip.SourceInitialized+=delegate{
            var hwnd=new WindowInteropHelper(grip).Handle;
            SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000080);
            HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h,int msg,IntPtr a,IntPtr b,ref bool handled){
                if(msg==33){handled=true;return new IntPtr(3);}return IntPtr.Zero;
            });
        };
        grip.MouseLeftButtonDown+=delegate{
            Point p=Pointer();var q=drift.Hit(p);
            if(q!=null&&grip.CaptureMouse()){drift.Grab(q,p);stamp=watch.Elapsed.TotalSeconds;}
        };
        grip.MouseMove+=delegate{Sample();};
        grip.MouseLeftButtonUp+=delegate{Sample();drift.Release();grip.ReleaseMouseCapture();grip.Hide();};
        grip.LostMouseCapture+=delegate{drift.Release();};
    }
    void Sample(){
        double now=watch.Elapsed.TotalSeconds;
        if(drift.held!=null&&now-stamp>=.004){drift.Drag(Pointer(),now-stamp);stamp=now;}
    }
    void Aim(Point p){
        if(drift.held!=null){Sample();return;}
        // The last bit can melt while the button is still down.
        if(grip.IsMouseCaptured){grip.ReleaseMouseCapture();grip.Hide();return;}
        var q=drift.Hit(p);
        if(q==null||!play.Checked){if(grip.IsVisible)grip.Hide();return;}
        grip.Width=grip.Height=q.r*2;grip.Left=Left+q.x-q.r;grip.Top=Top+q.y-q.r;
        if(!grip.IsVisible)grip.Show();
    }
    readonly F.ToolStripMenuItem play=new F.ToolStripMenuItem("左鍵撿起雪球"){Checked=true,CheckOnClick=true};
    readonly Tuning settings=Tuning.Read(Tuning.Location);
    readonly MotionInput motionInput=new MotionInput();
    F.ToolStripMenuItem motionMenu;
    F.ToolStripItem shakeMenu;
    WeatherDesk panel;
    VolumeLab lab;
    F.ToolStripMenuItem pauseMenu,previewMenu,autoMenu,strongMenu,lightMenu,volumeMenu;
    F.ToolStripItem sunnyNow,aimNow;
    readonly Dictionary<string,F.ToolStripMenuItem> weatherMenus=new Dictionary<string,F.ToolStripMenuItem>();
    double saveAt=double.PositiveInfinity;
    Rect clipped=Rect.Empty;
    void PublishSettings(){
        play.Checked=settings.Is("pickup");previewMenu.Checked=settings.Is("preview");
        taskPreview.paused=paused||!previewMenu.Checked;
        autoMenu.Checked=settings.Is("auto");strongMenu.Checked=settings.Is("strong");
        foreach(var pair in weatherMenus)pair.Value.Checked=settings.Is(pair.Key);
        sunnyNow.Enabled=settings.Is("sun");aimNow.Enabled=strongMenu.Enabled=settings.Is("storm");
        lightMenu.Checked=settings["flakes"]==32;
        volumeMenu.Checked=settings.Is("volume");
        motionMenu.Checked=settings.Is("motion");
        shakeMenu.Enabled=motionMenu.Checked&&!paused;
        motionInput.Enable(shakeMenu.Enabled,settings.Scale("sensitivity"));
        if(!volumeMenu.Checked&&lab!=null)lab.Close();
        if(panel!=null){panel.SyncMode();panel.State(drift.WeatherName,paused);}
        pauseMenu.Text=paused?"繼續飄雪":"暫停飄雪";
        if(!play.Checked){drift.Release();grip.Hide();}
    }
    void Changed(){
        bool switching=settings.Is("volume")!=drift.InVolume;
        if(switching){
            drift.Release();
            if(grip.IsMouseCaptured)grip.ReleaseMouseCapture();
            grip.Hide();
        }
        drift.Configure();PublishSettings();
        saveAt=watch.Elapsed.TotalSeconds+.32;
        if(panel!=null)panel.SaveStatus("已套用，正在儲存…");
        if(switching)SaveNow();
    }
    void SaveNow(){
        if(double.IsPositiveInfinity(saveAt))return;
        bool ok=settings.Save(Tuning.Location);
        saveAt=ok?double.PositiveInfinity:watch.Elapsed.TotalSeconds+10;
        if(panel!=null)panel.SaveStatus(ok?"設定已儲存":"無法儲存，稍後重試");
    }
    void MenuChange(string key,int value){
        settings.Set(key,value);Changed();if(panel!=null)panel.RefreshPage();
    }
    void OpenDesk(int[] restore=null,bool pairing=false){
        if(panel==null){
            panel=new WeatherDesk(settings,Changed,Command,network,motionInput);
            if(pairing)panel.SelectPage(5);
            if(restore!=null){
                panel.ShowActivated=false;
                panel.SelectPage(restore[0]);
                Point p=PointFromScreen(new Point(restore[2],restore[3]));
                Point q=PointFromScreen(new Point(restore[2]+restore[4],restore[3]+restore[5]));
                panel.WindowStartupLocation=WindowStartupLocation.Manual;
                panel.Left=Left+p.X;panel.Top=Top+p.Y;
                panel.Width=q.X-p.X;panel.Height=q.Y-p.Y;
            }
            panel.Closed+=delegate{SaveNow();panel=null;};
            panel.Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            panel.State(drift.WeatherName,paused);panel.Show();
        }else{
            if(pairing)panel.SelectPage(5);
            if(panel.WindowState==WindowState.Minimized)panel.WindowState=WindowState.Normal;
            panel.Activate();
        }
    }
    void Command(string command){
        if((command=="放晴"&&!settings.Is("sun"))||
           ((command=="暴風雪"||command=="aim")&&!settings.Is("storm")))return;
        if(command=="trial"){if(!paused)drift.TestThrow();return;}
        if(command=="lab"){
            if(!settings.Is("volume")||!drift.InVolume)return;
            if(lab==null){
                lab=new VolumeLab(settings);lab.Icon=panel.Icon;
                lab.Closed+=delegate{lab=null;};lab.Show();
            }else{if(lab.WindowState==WindowState.Minimized)lab.WindowState=WindowState.Normal;lab.Activate();}
            return;
        }
        if(command=="pause"){
            paused=!paused;PublishSettings();previous=watch.Elapsed.TotalSeconds;
            if(paused){drift.Release();grip.Hide();Hide();}else Show();
        }else{
            if(paused)Command("pause");
            if(command=="放晴")drift.StartSun();
            if(command=="飄雪")drift.StopWeather();
            if(command=="暴風雪")drift.StormHere();
            if(command=="aim")drift.TargetStorm();
        }
        if(panel!=null)panel.State(drift.WeatherName,paused);
    }
    void ProtectPanel(){
        Rect bounds=Rect.Empty;
        if(panel!=null&&panel.IsVisible&&panel.WindowState!=WindowState.Minimized&&panel.IsActive){
            var top=PointFromScreen(panel.PointToScreen(new Point()));
            bounds=new Rect(new Point(top.X,top.Y+2),new Size(panel.ActualWidth,panel.ActualHeight-2));
        }
        if(clipped==bounds)return;
        clipped=bounds;
        drift.panelMask=bounds.IsEmpty?null:new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(0,0,Width,Height)),new RectangleGeometry(bounds));
    }
    void ResizeArea(){
        if(grip.IsVisible)grip.Hide();
        if(drift!=null)drift.CloseVolume();
        area=SystemParameters.WorkArea; Left=area.Left; Top=area.Top;Width=area.Width;
        double extra=Math.Max(0,SystemParameters.PrimaryScreenHeight-area.Bottom);
        Height=area.Height+extra;
        clipped=Rect.Empty;
        Content=drift=new Drift(Width,area.Height,settings,network){OutletHeight=extra};
    }
    public Snow(EventWaitHandle stop,EventWaitHandle open,bool showPanel,int[] restore,EventWaitHandle connect,bool showLink){
        Title="Snowfall";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowActivated=false;Focusable=false;ShowInTaskbar=false;Topmost=true;
        ResizeArea();
        network.OnRemoteReorder=delegate(int seat){
            settings.Set("seat",seat==1?1:2);saveAt=watch.Elapsed.TotalSeconds+.32;
        };
        SourceInitialized+=delegate{
            var hwnd=new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x080800A0);
            if((GetWindowLong(hwnd,-20)&0x080800A0)!=0x080800A0)throw new Exception("overlay style");
        };
        using(var bmp=new D.Bitmap(32,32))
        using(var graphics=D.Graphics.FromImage(bmp))
        using(var pen=new D.Pen(D.Color.White,2.4f)){
            graphics.SmoothingMode=D.Drawing2D.SmoothingMode.AntiAlias;
            graphics.FillEllipse(D.Brushes.SteelBlue,0,0,32,32);
            graphics.TranslateTransform(16,16);
            for(int i=0;i<6;i++){graphics.DrawLine(pen,0,0,0,13);graphics.DrawLines(pen,new[]{new D.Point(-4,7),new D.Point(0,10),new D.Point(4,7)});graphics.RotateTransform(60);}
            var handle=bmp.GetHicon();tray.Icon=(D.Icon)D.Icon.FromHandle(handle).Clone();DestroyIcon(handle);
        }
        SetupGrip();var menu=new F.ContextMenuStrip();
        menu.Items.Add("開啟雪景設定",null,delegate{OpenDesk();});
        menu.Items.Add("跨電腦丟雪球",null,delegate{OpenDesk(null,true);});
        menu.Items.Add("手機丟雪球",null,delegate{OpenDesk();panel.SelectPage(6);});
        volumeMenu=new F.ToolStripMenuItem("3D 模擬"){CheckOnClick=true};
        volumeMenu.Click+=delegate{MenuChange("volume",volumeMenu.Checked?1:0);};
        menu.Items.Add(volumeMenu);
        motionMenu=new F.ToolStripMenuItem("體感重力"){CheckOnClick=true};
        motionMenu.Click+=delegate{MenuChange("motion",motionMenu.Checked?1:0);};
        menu.Items.Add(motionMenu);
        shakeMenu=menu.Items.Add("搖一下",null,delegate{motionInput.Shake();});
        menu.Items.Add(new F.ToolStripSeparator());
        previewMenu=new F.ToolStripMenuItem("辨識工作列預覽邊緣"){CheckOnClick=true};
        previewMenu.Click+=delegate{MenuChange("preview",previewMenu.Checked?1:0);};
        play.Click+=delegate{MenuChange("pickup",play.Checked?1:0);};
        menu.Items.Add(play);menu.Items.Add(previewMenu);
        pauseMenu=new F.ToolStripMenuItem("暫停飄雪");menu.Items.Add(pauseMenu);
        pauseMenu.Click+=delegate{Command("pause");};
        tray.DoubleClick+=delegate{OpenDesk();};
        lightMenu=new F.ToolStripMenuItem("稀疏") {CheckOnClick=true};
        lightMenu.Click+=delegate{MenuChange("flakes",lightMenu.Checked?32:84);};menu.Items.Add(lightMenu);
        menu.Items.Add(new F.ToolStripSeparator());
        foreach(string key in new[]{"sun","water","storm"}){
            var item=new F.ToolStripMenuItem(key=="sun"?"太陽":key=="water"?"融水":"暴風雪"){CheckOnClick=true};
            weatherMenus.Add(key,item);menu.Items.Add(item);
            item.Click+=delegate{MenuChange(key,item.Checked?1:0);};
        }
        autoMenu=new F.ToolStripMenuItem("自動輪替天氣"){CheckOnClick=true};
        autoMenu.Click+=delegate{MenuChange("auto",autoMenu.Checked?1:0);};menu.Items.Add(autoMenu);
        sunnyNow=menu.Items.Add("立即放晴",null,delegate{Command("放晴");});
        aimNow=menu.Items.Add("在游標附近降暴雪（3 秒後）",null,delegate{Command("aim");});
        strongMenu=new F.ToolStripMenuItem("強烈暴風雪"){CheckOnClick=true};
        strongMenu.Click+=delegate{MenuChange("strong",strongMenu.Checked?1:0);};menu.Items.Add(strongMenu);
        PublishSettings();
        menu.Items.Add(new F.ToolStripSeparator());
        menu.Items.Add("重新鋪雪",null,delegate{ResizeArea();});
        menu.Items.Add("結束飄雪",null,delegate{Close();});
        tray.ContextMenuStrip=menu;tray.Text="Snowfall · Ctrl + Alt + Shift + S 開關飄雪";tray.Visible=true;
        Closed+=delegate{taskPreview.closed=true;closing=true;timer.Stop();motionInput.Enable(false,1);drift.CloseVolume();network.Phone.Dispose();network.Dispose();SaveNow();if(panel!=null)panel.Close();if(lab!=null)lab.Close();grip.Close();tray.Visible=false;tray.Icon.Dispose();tray.Dispose();menu.Dispose();};
        if(restore!=null){
            ContentRendered+=delegate{
                if(restore==null)return;
                var initial=restore;restore=null;
                if(initial[0]>=0)OpenDesk(initial);
                if(initial[1]==1&&!paused)Command("pause");
            };
        }else if(showPanel)Loaded+=delegate{OpenDesk(null,showLink);};
        timer.Interval=TimeSpan.FromMilliseconds(16);
        timer.Tick+=delegate{
            if(stop.WaitOne(0)){Close();return;}
            if(open.WaitOne(0))OpenDesk();
            if(connect.WaitOne(0))OpenDesk(null,true);
            network.Phone.Tick(!paused,drift.MobileWeather);
            network.Pump(!paused);
            if(panel!=null&&watch.Elapsed.TotalSeconds>=linkRefresh){
                panel.RefreshLink(paused);linkRefresh=watch.Elapsed.TotalSeconds+.18;
            }
            if(watch.Elapsed.TotalSeconds>=saveAt)SaveNow();
            if(panel!=null&&panel.ShowVolumeStats)panel.VolumeStatus(drift.VolumeLabel);
            if(paused)return;
            if(area!=SystemParameters.WorkArea)ResizeArea();
            PositionSnow();var p=F.Cursor.Position;var m=PointFromScreen(new Point(p.X,p.Y));
            ProtectPanel();
            if(settings.Is("motion")){
                var tilt=motionInput.ReadFrame();
                drift.Motion(tilt);
                if(lab!=null)lab.Motion(tilt);
                if(panel!=null)panel.MotionStatus();
            }
            if(drift.held==null&&clipped.Contains(m))m=new Point(-1000,-1000);
            double now=watch.Elapsed.TotalSeconds;
            if(drift.InVolume&&drift.held!=null)Sample();
            drift.Step(Math.Max(.001,Math.Min(.08,now-previous)),m.X,m.Y);previous=now;Aim(m);
            network.Flush();
            if(panel!=null){panel.State(drift.WeatherName,false);panel.SunPosition(drift.DayProgress);}
            var interval=TimeSpan.FromMilliseconds(drift.Active||movingWindow!=IntPtr.Zero?15:31);
            if(timer.Interval!=interval)timer.Interval=interval;
        };
        new Thread(taskPreview.Run){IsBackground=true}.Start();new Thread(MonitorComposer){IsBackground=true}.Start();timer.Start();
    }
    [STAThread] public static void Main(string[] args){
        SetProcessDPIAware();
        if(args.Length>1&&args[0]=="check-edge"){
            using(var img=new D.Bitmap(args[1])){
                int w=img.Width,h=img.Height;
                var data=new int[w*h];
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)data[y*w+x]=img.GetPixel(x,y).ToArgb();
                Console.WriteLine(TaskPreview.Find(data,w,h,0,0,w*.5,1.5,Rect.Empty));
            }
            return;
        }
        if(args.Length>1&&args[0]=="frame"){
            var result=Composer.Browser(new IntPtr(int.Parse(args[1])));
            Console.WriteLine(result==null?"not visible":result.Bounds.ToString());return;
        }
        if(args.Length>0 && args[0]=="link-peer-test"){Drift.CheckPeer(args);return;}
        if(args.Length>0 && args[0]=="test"){try{Drift.Test();}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}return;}
        using(var connect=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Snowfall.Pair.14"))
        using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Snowfall.Settings.3D"))
        using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Snowfall.Stop.3D")){
            if(args.Length>0 && args[0]=="stop"){stop.Set();return;}
            bool toggle=args.Length>0&&args[0]=="toggle";
            bool showLink=args.Length>0&&args[0]=="control";
            bool showPanel=!toggle&&(args.Length==0||args[0]=="settings"||showLink);
            bool first;
            using(var mutex=new Mutex(true,@"Local\Snowfall.Instance.3D",out first)){
                if(!first){if(toggle)stop.Set();else if(showLink)connect.Set();else if(showPanel)open.Set();return;}
                stop.Reset();open.Reset();connect.Reset();
                // A maintenance restart preserves a paused desktop and any
                // open settings page without changing future launch defaults.
                int[] restore=null;
                if(args.Length==7&&args[0]=="restore"){
                    int[] values=new int[6];bool ok=true;
                    for(int j=0;j<6;j++)ok&=int.TryParse(args[j+1],out values[j]);
                    if(ok&&values[0]>=-1&&values[0]<=6&&(values[1]==0||values[1]==1)
                       &&values[4]>0&&values[4]<32768&&values[5]>0&&values[5]<32768)restore=values;
                }
                new Application().Run(new Snow(stop,open,showPanel,restore,connect,showLink));
            }
        }
    }
}





// The Physics2D library is an embedded, unmodified NuGet binary.
class Boot {
    [STAThread] static void Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
            string name=new System.Reflection.AssemblyName(e.Name).Name;
            if(name!="Aether.Physics2D"&&name!="QRCoder")return null;
            using(var s=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name+".dll"))
            using(var r=new BinaryReader(s))return System.Reflection.Assembly.Load(r.ReadBytes((int)s.Length));
        };
        Snow.Main(args);
    }
}


partial class Drift {
    // Compare the resolved change in wall-normal velocity, using a fixed
    // contact interval, independent of UI refresh rate. A glancing pass
    // keeps most of its tangential velocity and should not fracture.
    bool WallFracture(Orb q){
        double normalLoss=Math.Max(0,Math.Abs(q.wallIn)-Math.Sign(q.wallIn)*q.v);
        double braking=normalLoss/FixedDt;
        double strength=shatter*.92*CriticalSpeed(Radius(q.Mass),0)/FixedDt;
        if(braking>=strength)return true;
        q.press=Math.Max(q.press,Math.Min(.11,normalLoss*.00019));
        return false;
    }
    bool CloseToSnow(Orb q,Shelf bed){
        double gap=double.MaxValue;
        for(int j=-3;j<=3;j++){
            double offset=j*q.r*.25,x=q.x+offset;
            if(!bed.Open(x))continue;
            gap=Math.Min(gap,Surface(bed,x,0)-q.y-Math.Sqrt(q.r*q.r-offset*offset));
        }
        return gap<=2.25;
    }
    void ApplyRolling(Orb q){
        var b=q.body;
        b.LinearDamping=.025f;b.AngularDamping=.18f;
        if(q==held||q.bed==null||!q.bed.Open(q.x))return;
        bool roof=q.bed.y<=10;
        bool pushing=q==driven&&q.bed==sweptBed;
        // At the upper screen boundary the visible strip is only a lip.
        // Gravity always acts. Allow a brief horizontal sweep through it.
        if(roof){
            if(pushing&&q.y<q.bed.y){
                double force=Limit((drive-q.v)*30,-5800,5800);
                b.ApplyForce(Vec(force*b.Mass,0),b.Position+Vec(0,-q.r*.5));
            }
            return;
        }
        double tx=q.tangentX,ty=q.tangentY;
        double v=(b.LinearVelocity.X*tx+b.LinearVelocity.Y*ty)*Scale;
        double r=Math.Max(1,q.fitted);
        // Static friction acts at the contact patch. Bound the correction
        // by the available shear force, preserving skids on sudden reversals.
        double slip=v-r*b.AngularVelocity;
        double inverse=1/b.Mass+(r/Scale)*(r/Scale)/Math.Max(1e-10,b.Inertia);
        double cap=b.Mass*Gravity*gravityScale*motion.down*FixedDt*(pushing?1.45:.94);
        double impulse=Limit(-slip/inverse,-cap,cap);
        b.ApplyLinearImpulse(Vec(impulse*tx,impulse*ty),b.Position+Vec(-ty*r,tx*r));
        double accel=0;
        if(pushing){
            // A compliant push only acts in the direction of the stroke.
            // A heavier ball takes longer to catch up to the same hand.
            double strain=(handX-q.x)*tx+handDirection*Math.Min(8,r*.26);
            double demand=strain*295+(drive-v)*28;
            double max=(8400+11000*Ease((Math.Abs(drive)-410)/360)*Ease((16-r)/12))/(1+Math.Pow(q.r/34,2));
            accel=handDirection*Limit(handDirection*demand,0,max);
        }
        double drag=(pushing?36:125)+Math.Abs(v)*(pushing?.3:1.35)+.00175*v*v;
        double potential=v+FixedDt*(accel+Gravity*gravityScale*(motion.down*ty+motion.side*tx));
        accel-=Limit(potential/FixedDt,-drag*resistance,drag*resistance);
        // Put the pushing force above centre according to the actual moment
        // of inertia instead of overwriting the solver's angular velocity.
        double arm=b.Inertia*Scale*Scale/(b.Mass*r);
        double pressure=pushing?Math.Min(4400,Math.Max(0,-q.u*46)+.12*Math.Abs(accel)):0;
        b.ApplyForce(Vec(accel*b.Mass,pressure*b.Mass),b.Position+Vec(0,-arm));
    }
    void FinishRolling(Orb q,double before){
        Shelf bed=q.support;
        bool contact=bed!=null&&(bed==floor||bed.Open(q.x));
        if(contact){q.bed=bed;q.free=0;q.castFrom=null;}
        else{
            q.free+=FixedDt;
            bed=q.bed;
            if(bed!=null){
                bool inSnow=bed.y<=10 ? q.y<bed.y && q.free<.095 :
                    (bed==floor||Surface(bed,q.x,0)>=2*q.r)&&CloseToSnow(q,bed);
                if(!inSnow||!bed.Open(q.x))q.bed=null;
            }
        }
        q.load+=((q.bed==null?0:1)-q.load)*(1-Math.Exp(-FixedDt/.042));
        if(q.bed==null||q.r>=maxRadius||Math.Abs(q.x-before)<.003)return;
        if(q==driven||Math.Abs(q.v)>23){
            double end=q.x;
            q.x=before;
            q.bed.Gather(q,end);
        }
    }
}
// The same schema drives validation, live controls, defaults and file storage.
sealed class Tuning {
    internal sealed class Option {
        public readonly string key,title,unit,hint;
        public readonly int page,min,max,step,initial;
        public bool Toggle{get{return unit=="switch";}}
        public Option(int page,string key,string title,string hint,int min,int max,int step,int initial,string unit){
            this.key=key;this.title=title;this.page=page;this.hint=hint;
            this.min=min;this.max=max;this.step=step;this.initial=initial;this.unit=unit;
        }
        public int Clamp(int n){
            double t=(Math.Max(min,Math.Min(max,n))-min)/(double)step;
            return Math.Min(max,min+(int)Math.Round(t,MidpointRounding.AwayFromZero)*step);
        }
    }
    public static readonly Option[] Options={
        new Option(0,"flakes","飄雪數量","畫面中一般雪花的數量",0,240,2,84," 顆"),
        new Option(0,"fall","飄落速度","調整一般雪花的下落速度",20,250,5,100,"%"),
        new Option(0,"size","雪花大小","只調整雪花的外觀",40,240,5,100,"%"),
        new Option(0,"settle","積雪速度","設為 0% 可只看飄雪",0,300,5,100,"%"),
        new Option(0,"height","積雪上限","調整一般視窗與桌面可堆積的高度",8,120,2,64," px"),
        new Option(0,"preview","工作列預覽積雪","偵測滑鼠停留時出現的預覽視窗",0,1,1,1,"switch"),
        new Option(1,"storm","暴風雪","關閉會立即停風，自動輪替時也會跳過暴風雪",0,1,1,1,"switch"),
        new Option(1,"auto","自動輪替天氣","只輪替已開啟的天氣，關閉後可用下方按鈕手動切換",0,1,1,1,"switch"),
        new Option(1,"stormTime","暴風雪時長","控制每一場暴風雪的持續時間",5,60,1,14," 秒"),
        new Option(1,"calm","一般飄雪時長","每一輪天氣開始前的飄雪時間",1,90,1,5," 秒"),
        new Option(1,"wind","陣風速度","調整風帶裡斜飛的雪粉，不加快積雪",20,250,5,100,"%"),
        new Option(1,"powder","飛雪密度","調整風帶內的視覺密度，不加快積雪",10,220,5,100,"%"),
        new Option(1,"width","風帶寬度","調整暴風雪影響的範圍",35,240,5,100,"%"),
        new Option(1,"strong","強烈暴風雪","同時增強風勢與局部降雪量",0,1,1,0,"switch"),
        new Option(2,"sun","太陽","關閉後停止日照與加熱",0,1,1,1,"switch"),
        new Option(2,"water","融水","關閉後清除積水，雪仍會消融",0,1,1,1,"switch"),
        new Option(2,"rise","日出位置","從螢幕左緣算起，調高可向右移",2,98,1,8,"%"),
        new Option(2,"set","日落位置","小於日出位置時，太陽由右向左走",2,98,1,92,"%"),
        new Option(2,"noon","正午高度","從螢幕底部往上量的最高點",35,96,1,91,"%"),
        new Option(2,"day","晴天時長","從日出到日落的時間",6,90,1,21," 秒"),
        new Option(2,"thaw","融雪速度","調整日照下雪堆與雪球消融的速度",15,300,5,100,"%"),
        new Option(2,"heat","靠近太陽加熱","拿起雪球靠近太陽時的額外熱度",0,300,5,100,"%"),
        new Option(2,"drops","水滴大小","調整融水聚成水滴的大小",50,180,5,100,"%"),
        new Option(2,"flow","排水速度","積水沿雪面流動，從兩側底角排出",70,650,10,260," px/s"),
        new Option(2,"depth","水面高度上限","僅二維模式限制底部可見的水深",4,40,1,18," px"),
        new Option(2,"alpha","融水不透明度","降低水滴與水流對畫面的遮擋",0,100,5,85,"%"),
        new Option(3,"shakeWindow","搖動視窗甩雪","抓住標題列快速左右搖，換向越快，積雪和雪球飛得越遠",0,1,1,1,"switch"),
        new Option(3,"motion","體感重力","使用加速度計感應傾斜與晃動，也能手動控制",0,1,1,0,"switch"),
        new Option(3,"sensitivity","體感靈敏度","控制感測反應與「搖一下」的力度",40,200,5,100,"%"),
        new Option(3,"pickup","左鍵撿起雪球","按住拖曳，放開就能丟出",0,1,1,1,"switch"),
        new Option(3,"gravity","重力","調整雪球、碎雪和水滴的下落加速度",30,230,5,100,"%"),
        new Option(3,"friction","滾動阻力","數值越高，雪球越快停下來",20,260,5,100,"%"),
        new Option(3,"strength","碎裂門檻","調整落地、撞牆和雪球互撞的碎裂難度",30,220,5,100,"%"),
        new Option(3,"maxRadius","滾球半徑上限","控制直接滾雪時能長到多大",12,72,1,43," px"),
        new Option(3,"throw","拋擲力道","調整放開滑鼠時的初速度",25,180,5,100,"%"),
        new Option(3,"merge","大小雪球融合","大球緩慢碰到小球時吸收小球",0,1,1,1,"switch"),
        new Option(4,"volume","3D 模擬","關閉會回到 2D 並關閉試驗場，兩種模式的積雪分開計算",0,1,1,0,"switch"),
        new Option(4,"smooth3","流暢優先","使用 7 px 雪粒、36 px 桌面景深和 2 次求解。關閉恢復下方設定。切換會重新積雪",0,1,1,1,"switch"),
        new Option(4,"spacing","雪粒間距","間距越小，粒子越細。改動會重建場景",3,7,1,5," px"),
        new Option(4,"tank","桌面景深","前後方向的空間。改動會重建場景",36,108,6,54," px"),
        new Option(4,"loops","求解次數","每次物理更新中校正水壓與接觸的次數",2,8,1,3," 次"),
        new Option(4,"stick","雪粒黏結力","增強相鄰雪粒結團的傾向",0,240,5,100,"%"),
        new Option(4,"viscosity","水的黏滯度","調高會減弱粒子之間的相對運動",10,250,5,100,"%"),
        new Option(7,"seat","螢幕位置","自動、左邊或右邊",0,2,1,0,"")
    };
    readonly Dictionary<string,int> values=new Dictionary<string,int>();
    public int this[string key]{get{return values[key];}}
    public double Scale(string key){return values[key]*.01;}
    public bool Is(string key){return values[key]!=0;}
    public Tuning(){Reset(-1);}
    public void Reset(int group){
        foreach(var p in Options)if(group<0||p.page==group)values[p.key]=p.initial;
    }
    public void Set(string key,int n){
        foreach(var p in Options)if(p.key==key){values[key]=p.Clamp(n);return;}
    }
    public static string Location{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Snowfall","settings.ini");}}
    public static Tuning Read(string path){
        var t=new Tuning();
        try{
            if(File.Exists(path))foreach(string line in File.ReadAllLines(path)){
                var item=line.Split('=');int n;
                if(item.Length==2&&Int32.TryParse(item[1],out n))t.Set(item[0].Trim(),n);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return t;
    }
    public bool Save(string path){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+".tmp";
            using(var output=new StreamWriter(temp,false,System.Text.Encoding.UTF8)){
                foreach(var p in Options)output.WriteLine(p.key+"="+values[p.key]);
            }
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
}
// Water and snow share a conserved volume budget. The bed is sampled on
// the snow grid. Face velocities are independent of the free-surface depth.
partial class Drift {
    sealed class Bead {
        public double x,y,amount,age,wait;
    }
    sealed class WaterDrop {
        public double x,y,vx,vy,amount,r;
        public bool spray;
    }
    readonly Dictionary<long,Bead> beads=new Dictionary<long,Bead>();
    readonly List<long> dried=new List<long>();
    readonly List<WaterDrop> drops=new List<WaterDrop>();
    readonly Random liquidRandom=new Random(427);
    const int NWater=321;
    readonly double[] pond=new double[NWater],soaked=new double[NWater],seep=new double[NWater];
    readonly double[] height=new double[NWater],capillary=new double[NWater],head=new double[NWater];
    readonly double[] velocity=new double[NWater+1],transfer=new double[NWater+1],slope=new double[NWater+1];
    readonly double[] drain=new double[NWater+1],waterDepth=new double[NWater],excludedDepth=new double[NWater];
    double dxWater,liquidUnit,generated,west,east;
    public double OutletHeight;
    struct StreamSlice { public double left,right,front,back,dt; }
    readonly List<StreamSlice> outlets=new List<StreamSlice>();
    int dripCount,caughtDrops,splashes;
    void SetUpWater(){
        dxWater=w/(NWater-1);liquidUnit=dxWater*48;
        // A very shallow crown drains the bare desktop to its nearer end.
        for(int i=0;i<=NWater;i++)slope[i]=Math.Tanh((i-NWater*.5)/2.6);
    }
    void ClearWater(){
        beads.Clear();dried.Clear();drops.Clear();outlets.Clear();
        foreach(var buffer in new[]{pond,soaked,seep,height,capillary,head,velocity,transfer,drain,waterDepth,excludedDepth})
            Array.Clear(buffer,0,buffer.Length);
        generated=west=east=tailLeft=tailRight=0;
        dripCount=caughtDrops=splashes=0;
    }
    double InTransit(){
        double total=0;
        foreach(var b in beads.Values)total+=b.amount;
        foreach(var d in drops)total+=d.amount;
        foreach(var s in outlets)total+=s.left+s.right;
        for(int i=0;i<NWater;i++)total+=pond[i]+soaked[i]+seep[i];
        return total;
    }
    void Pool(double x,double volume){
        double t=Limit(x/dxWater,0,NWater-1);
        int a=(int)t,b=Math.Min(a+1,NWater-1);
        double part=volume*(t-a);
        pond[a]+=volume-part;pond[b]+=part;
    }
    void Wake(double x,double impulse,double speed){
        int c=(int)Math.Round(x/dxWater);
        for(int j=Math.Max(1,c-2);j<=Math.Min(c+3,NWater-1);j++){
            double delta=j-.5-x/dxWater;
            velocity[j]+=((delta<0?-1:1)*impulse+speed)*Math.Max(0,1-Math.Abs(delta)/3);
        }
    }
    // A ball settling into a puddle displaces liquid and loses momentum.
    // Below the surface it feels buoyancy proportional to the submerged cap.
    void WaterForce(Orb q){
        if(generated-west-east<.001||q.y+q.r<h-floor.Ceiling-options["depth"]-2)return;
        int i=(int)Limit(Math.Round(q.x/dxWater),0,NWater-1);
        double depth=pond[i]/liquidUnit+excludedDepth[i];
        if(depth<.15)return;
        double cap=Limit(q.y+q.r-h+height[i]+depth,0,Math.Min(2*q.r,depth));
        if(cap<=0)return;
        double a=cap/q.r,fraction=.25*a*a*(3-a);
        double relative=q.v-.5*(velocity[i]+velocity[i+1]);
        double drag=Math.Min(16,12*fraction+1.4*cap/q.r);
        double lift=1.62*Gravity*gravityScale*fraction;
        q.body.ApplyForce(Vec(-drag*relative*q.body.Mass,-(lift+drag*q.u)*q.body.Mass));
        Wake(q.x,Math.Max(0,q.u)*a*FixedDt*6,relative*FixedDt*drag*.25);
    }
    // The immersed portion of a spherical ball occupies part of each
    // water column. It raises the local level but contributes no new mass.
    void Displace(){
        Array.Clear(excludedDepth,0,NWater);
        foreach(var q in balls){
            if(!Shown(q)||q.y+q.r<h-floor.Ceiling-options["depth"]-2)continue;
            int start=(int)Math.Max(0,Math.Ceiling((q.x-q.r)/dxWater));
            int end=(int)Math.Min(NWater-1,Math.Floor((q.x+q.r)/dxWater));
            for(int i=start;i<=end;i++){
                if(pond[i]<=0)continue;
                double dx=i*dxWater-q.x;
                double span=Math.Sqrt(Math.Max(0,q.r*q.r-dx*dx));
                double bed=h-height[i],surface=bed-pond[i]/liquidUnit;
                double top=Math.Max(surface,q.y-span),bottom=Math.Min(bed,q.y+span);
                if(bottom>top)excludedDepth[i]+=(bottom-top)*Math.Min(.75,span/32);
            }
        }
    }
    void MeltOn(Shelf shelf,double x,double amount){
        if(!allowWater||amount<=0)return;
        generated+=amount;
        bool hidden=shelf.input&&(!visible||shelf!=rim)||!shelf.Open(x);
        if(shelf==floor||hidden||x<0||x>w){Pool(x,amount);return;}
        Collect(x,shelf.y+1.5,amount,false);
    }
    void MeltOrb(Orb q,double volume){
        if(!allowWater)return;
        generated+=volume;
        if(q.bed==floor||!Shown(q)||q.y+q.r>=h-2){Pool(q.x,volume);return;}
        Collect(q.x,Math.Max(0,q.y+Math.Max(1,q.r)),volume,true);
    }
    void Collect(double x,double y,double amount,bool orb){
        x=Limit(x,0,w);
        if(y>=h-2){Pool(x,amount);return;}
        long key=(((long)(y/7))<<32)+(long)(x/(orb?14:33))+(orb?1000000L:0);
        Bead bead;
        if(!beads.TryGetValue(key,out bead)){
            bead=new Bead{wait=(orb?.032:.11)+liquidRandom.NextDouble()*(orb?.045:.27)};
            beads.Add(key,bead);
        }
        double share=amount/(bead.amount+amount);
        bead.x+=(x-bead.x)*share;bead.y+=(y-bead.y)*share;bead.amount+=amount;
    }
    void DropOn(Shelf s,WaterDrop d,double from,ref Shelf hit,ref double nearest){
        if(s.y<=from||!s.Open(d.x)||s.y>d.y+d.r+s.Ceiling+2)return;
        double top=Surface(s,d.x,0);
        if(d.y+d.r>=top&&top<nearest){hit=s;nearest=top;}
    }
    void Impact(WaterDrop d,int index,double line){
        double amount=d.amount;
        double wet=pond[index]/liquidUnit;
        double strength=Math.Min(1,amount/(liquidUnit*2.2));
        if(!d.spray&&d.vy>270&&wet>.6&&amount>145&&drops.Count<420){
            // Two ballistic secondary drops borrow a fraction of this drop.
            // They collide normally and cannot create more spray.
            double shed=amount*Math.Min(.16,.00016*(d.vy-230));
            amount-=shed;
            for(int sign=-1;sign<=1;sign+=2){
                double r=Limit(Math.Pow(shed/188,.3333)*options.Scale("drops"),.48,1.7);
                double v=Math.Min(214,d.vy*(.13+.14*liquidRandom.NextDouble()));
                drops.Add(new WaterDrop{x=d.x,y=line-r-.6,vx=sign*(v*.57+11),vy=-v,r=r,amount=shed*.5,spray=true});
                splashes++;
            }
        }
        Pool(d.x,amount);
        Wake(d.x,strength*Math.Min(108,d.vy*.16),strength*d.vx*.2);
    }
    void Flow(double dt){
        if(dt<=0||generated==0||generated-west-east<1e-7&&beads.Count==0&&drops.Count==0&&outlets.Count==0)return;
        double size=options.Scale("drops");
        dried.Clear();
        foreach(var entry in beads){
            var b=entry.Value;b.age+=dt;
            if(b.age<b.wait&&b.amount<2350*size*size)continue;
            if(b.amount<.000001){Pool(b.x,b.amount);dried.Add(entry.Key);continue;}
            if(drops.Count>=430)continue;
            double r=Limit(Math.Pow(b.amount/94,.3333)*size,.62,4.6);
            drops.Add(new WaterDrop{x=b.x,y=b.y,vx=(liquidRandom.NextDouble()-.5)*22,vy=20+9*r,
                r=r,amount=b.amount});
            dripCount++;dried.Add(entry.Key);
        }
        foreach(long key in dried)beads.Remove(key);
        for(int j=0;j<NWater;j++){
            double z=height[j]=Smooth(floor,j);
            capillary[j]=z*dxWater*2.8;
        }
        for(int i=drops.Count-1;i>=0;i--){
            var d=drops[i];double from=d.y;
            d.vy=Math.Min(920,d.vy+dt*Gravity*gravityScale*motion.down*.87);
            d.vx+=dt*Gravity*gravityScale*motion.side*.87;
            d.y+=dt*d.vy;d.x=Limit(d.x+dt*d.vx,0,w);
            int index=(int)Math.Round(d.x/dxWater);
            double nearest=h-height[index]-Math.Min(options["depth"],pond[index]/liquidUnit);
            Shelf hit=null;
            if(visible)DropOn(rim,d,from,ref hit,ref nearest);
            foreach(var s in edges)DropOn(s,d,from,ref hit,ref nearest);
            if(hit!=null){
                Collect(d.x,hit.y+1.5,d.amount,false);
                caughtDrops++;drops.RemoveAt(i);
            }else if(d.y+d.r>=nearest&&d.vy>=0){
                Impact(d,index,nearest);drops.RemoveAt(i);
            }
        }
        // Pore water is stored in the snow, released as it melts, or
        // slowly percolates to the substrate underneath an intact bank.
        double absorb=1-Math.Exp(-dt*11),percolate=1-Math.Exp(-dt*.38);
        for(int i=0;i<NWater;i++){
            double space=capillary[i]-soaked[i];
            double take=space>0?Math.Min(space,pond[i]*absorb):space;
            soaked[i]+=take;pond[i]-=take;
            double leach=soaked[i]*percolate;
            soaked[i]-=leach;seep[i]+=leach;
            if(height[i]<.035){pond[i]+=seep[i];seep[i]=0;}
        }
        Displace();
        // Finite-volume shallow-water update. Gravity responds to the
        // difference in total water level, not to the water depth alone.
        // Two adjacent faces cannot spend more than their donor contains.
        double limit=flowSpeed*1.34,gravity=Gravity*gravityScale*motion.down;
        int steps=Math.Max(1,(int)Math.Ceiling(dt*Math.Max(180,(limit+Math.Sqrt(48*gravity))/(dxWater*.45))));
        double t=dt/steps,ratio=t/dxWater,lOut=0,rOut=0;
        double relax=1-Math.Exp(-t*4.6),slow=ratio*flowSpeed*.32;
        // A buried outlet cannot pull water up a bank. Track the crest on
        // the complete path to each end. In enclosed basins only hydrostatic
        // pressure, gravity and inertia can move surface water over a sill.
        double barrierL=height[0],barrierR=height[NWater-1];
        for(int j=1;j<=NWater/2;j++){
            int r=NWater-j;
            barrierL=Math.Max(barrierL,height[j]);
            barrierR=Math.Max(barrierR,height[r-1]);
            drain[j]=flowSpeed*slope[j]/(1+barrierL*barrierL*8);
            drain[r]=flowSpeed*slope[r]/(1+barrierR*barrierR*8);
        }
        for(int k=0;k<steps;k++){
            for(int i=0;i<NWater;i++)head[i]=height[i]+pond[i]/liquidUnit+Math.Min(excludedDepth[i],pond[i]/liquidUnit);
            for(int j=1;j<NWater;j++){
                int a=j-1,b=j;
                // Deep water retains wave momentum longer than a thin film.
                double depth=Math.Min(pond[a],pond[b])/liquidUnit;
                double friction=relax/(1+.32*Math.Min(6,depth));
                double v=velocity[j]+(drain[j]-velocity[j])*friction;
                v+=gravity*ratio*(head[a]-head[b]);
                v+=Gravity*gravityScale*motion.side*t;
                int source=v>0?a:b,target=v>0?b:a;
                double available=Math.Min(pond[source],(head[source]-height[target])*liquidUnit);
                if(available<=0){
                    transfer[j]=0;velocity[j]=0;
                }else{
                    velocity[j]=v=Limit(v,-limit,limit);
                    transfer[j]=available*v*ratio;
                }
            }
            transfer[0]=-ratio*flowSpeed*pond[0];transfer[NWater]=ratio*flowSpeed*pond[NWater-1];
            lOut-=transfer[0];rOut+=transfer[NWater];
            for(int j=0;j<NWater;j++)pond[j]+=transfer[j]-transfer[j+1];
            // Below the snowpack, saturated water can drain along the desk.
            double center=seep[160]*slow*.5;seep[160]-=2*center;
            lOut+=slow*seep[0];rOut+=slow*seep[320];
            for(int j=0;j<159;j++){
                seep[j]+=(seep[j+1]-seep[j])*slow;
                seep[320-j]+=(seep[319-j]-seep[320-j])*slow;
            }
            seep[159]+=center-slow*seep[159];seep[161]+=center-slow*seep[161];
        }
        if(OutletHeight<=0){west+=lOut;east+=rOut;return;}
        for(int i=outlets.Count-1;i>=0;i--){
            var s=outlets[i];s.front+=dt;s.back+=dt;
            if(SpillDistance(s.back)>=OutletHeight){
                west+=s.left;east+=s.right;outlets.RemoveAt(i);
            }else outlets[i]=s;
        }
        if(lOut+rOut>1e-9)outlets.Add(new StreamSlice{left=lOut,right=rOut,front=dt,back=0,dt=dt});
        else{west+=lOut;east+=rOut;}
    }
    double SpillDistance(double time){return 105*time+Gravity*gravityScale*.5*time*time;}
    void DrawOutlets(DrawingContext g){
        if(outlets.Count==0||options["alpha"]==0)return;
        g.PushOpacity(options.Scale("alpha"));
        foreach(var s in outlets){
            double y0=h+SpillDistance(s.back),y1=h+Math.Min(OutletHeight,SpillDistance(s.front));
            for(int side=0;side<2;side++){
                double flux=(side==0?s.left:s.right)/s.dt;
                double width=Limit(Math.Sqrt(flux/2100),0,6.5);
                if(width<.12)continue;
                double x=side==0?0:w-width;
                g.DrawRectangle(liquidInk,null,new Rect(x,y0,width,Math.Max(.1,y1-y0+.28)));
                double line=side==0?width-.5:w-width+.5;
                if(width>1)g.DrawLine(liquidRim,new Point(line,y0),new Point(line,y1));
            }
        }
        g.Pop();
    }
    static Brush MakeWater(){
        var b=new LinearGradientBrush();
        b.StartPoint=new Point(.5,0);b.EndPoint=new Point(.5,1);
        b.GradientStops.Add(new GradientStop(Color.FromArgb(214,193,230,240),0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(176,106,179,210),.29));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(154,55,118,163),1));
        b.Freeze();return b;
    }
    static readonly Brush liquidInk=MakeWater();
    static readonly Pen liquidRim=Stroke(Paint(194,217,246,255),.86);
    static readonly Brush spark=Paint(230,231,246,255);
    static readonly Pen spray=Stroke(Paint(109,159,204,226),1.02);
    static readonly Pen[] glints={Stroke(Paint(45,243,248,244),1.12),Stroke(Paint(86,243,248,244),1.12),
        Stroke(Paint(138,243,248,244),1.12),Stroke(Paint(185,243,248,244),1.12)};
    void WetSnow(DrawingContext g,Geometry snow){
        if(options["alpha"]==0||generated-west-east<.01)return;
        var tint=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
        for(int i=0;i<NWater;i+=8){
            double saturation=soaked[i]/(capillary[i]+.1);
            double local=Limit(saturation+pond[i]/(liquidUnit*3),0,1);
            tint.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(options.Scale("alpha")*local*99),86,133,166),i/320.0));
        }
        tint.Freeze();g.DrawGeometry(tint,null,snow);
    }
    void DrawWater(DrawingContext g){
        if(options["alpha"]==0||generated-west-east<.00001&&drops.Count==0&&beads.Count==0)return;
        g.PushOpacity(options.Scale("alpha"));
        foreach(var bead in beads.Values){
            double r=Limit(Math.Sqrt(bead.amount/245)*options.Scale("drops"),0,3.2);
            if(r>.35)g.DrawEllipse(liquidInk,null,new Point(bead.x,bead.y),r,r*1.3);
        }
        foreach(var d in drops){
            double stretch=d.r*(1.08+Math.Min(.82,Math.Abs(d.vy)/940));
            double tail=Math.Min(9,Math.Abs(d.vy)*.011);
            if(!d.spray)g.DrawLine(spray,new Point(d.x-d.vx*.01,d.y-stretch-tail),new Point(d.x,d.y));
            g.DrawEllipse(liquidInk,null,new Point(d.x,d.y),d.r,stretch);
            g.DrawEllipse(spark,null,new Point(d.x-.25*d.r,d.y-stretch*.31),d.r*.32,d.r*.57);
        }
        g.Pop();
    }
    void DrawPools(DrawingContext g){
        if(options["alpha"]==0||generated-west-east<.00001)return;
        g.PushOpacity(options.Scale("alpha"));
        // Only wet cells contribute a visible surface. The actual snow
        // geometry is rendered afterwards, masking the submerged banks.
        double maxDepth=options["depth"];
        for(int j=0;j<NWater;j++){
            double depth=pond[j]/liquidUnit;
            waterDepth[j]=Math.Min(maxDepth,depth+Math.Min(depth,excludedDepth[j]));
        }
        int start=0;
        while(start<NWater){
            if(waterDepth[start]<.10){start++;continue;}
            int end=start;
            while(end+1<NWater&&waterDepth[end+1]>=.10)end++;
            var pool=new StreamGeometry();
            using(var c=pool.Open()){
                double x=start*dxWater,y=h-height[start];
                c.BeginFigure(new Point(x-dxWater*.5,y),true,true);
                for(int j=start;j<=end;j++){
                    double depth=waterDepth[j];
                    c.LineTo(new Point(j*dxWater,h-height[j]-depth),j>start&&depth>.6,true);
                }
                c.LineTo(new Point((end+.5)*dxWater,h-height[end]),false,false);
                for(int j=end;j>=start;j--)c.LineTo(new Point(j*dxWater,h-height[j]+.8),false,false);
            }
            pool.Freeze();g.DrawGeometry(liquidInk,liquidRim,pool);
            // Reflections follow real ripples and the sun's horizontal position.
            for(int j=start+1;j<end;j++){
                double x=j*dxWater,y=h-height[j]-waterDepth[j];
                double focus=sunAge<dayLength?solar.visibility*Limit(1-Math.Abs(x-SunX)/(42+34*solar.low),0,1):0;
                double slopeY=height[j+1]+waterDepth[j+1]-height[j]-waterDepth[j];
                if(waterDepth[j]<1||Math.Abs(slopeY)>1.5)continue;
                double rough=Limit(Math.Abs(velocity[j]-velocity[j+1])*.016,0,1);
                if(focus+rough<.2)continue;
                var glint=focus>.58?SolarLight.Get(solar.low).reflection:glints[(int)Math.Min(3,3.99*(.8*focus+rough))];
                g.DrawLine(glint,new Point(x,y+.2),new Point(x+dxWater*.9,y+.2-slopeY*.9));
            }
            start=end+1;
        }
        g.Pop();
    }
}
// Fixed templates only. The preferences file contains bounded integers, never XAML.
sealed partial class WeatherDesk : Window {
    const string ResourcesMarkup=@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='ScrollBar'>
 <Setter Property='Width' Value='11'/><Setter Property='Margin' Value='5,3,0,3'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
  <Border Background='#14263A' CornerRadius='5'>
   <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
    <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False' Opacity='0'/></Track.DecreaseRepeatButton>
    <Track.Thumb><Thumb MinHeight='24'><Thumb.Template><ControlTemplate TargetType='Thumb'>
      <Border Background='#4A6D86' CornerRadius='5' Margin='2,1'/>
    </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
    <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False' Opacity='0'/></Track.IncreaseRepeatButton>
   </Track>
  </Border>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='Button'>
 <Setter Property='Foreground' Value='#DBE9F7'/><Setter Property='Background' Value='#20334B'/>
 <Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='14,6'/>
 <Setter Property='Cursor' Value='Hand'/><Setter Property='Template'>
 <Setter.Value><ControlTemplate TargetType='Button'>
 <Grid><Border x:Name='Base' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8'/>
 <Border x:Name='Glow' CornerRadius='8'/>
 <ContentPresenter Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Grid>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Glow' Property='Background' Value='#18D5EFFF'/></Trigger>
 <Trigger Property='IsPressed' Value='True'><Setter TargetName='Glow' Property='Background' Value='#34152235'/></Trigger>
 <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Glow' Property='BorderBrush' Value='#99DCFF'/><Setter TargetName='Glow' Property='BorderThickness' Value='1'/></Trigger>
 </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='CheckBox'>
 <Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
 <Border x:Name='Frame' Padding='3' Width='43' Height='24' CornerRadius='12' Background='#40516A'>
 <Ellipse x:Name='Knob' Width='18' Height='18' Fill='#E1EAF4' HorizontalAlignment='Left'/></Border>
 <ControlTemplate.Triggers>
 <Trigger Property='IsChecked' Value='True'><Setter TargetName='Frame' Property='Background' Value='#6DDBD6'/><Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='Knob' Property='Fill' Value='#102834'/></Trigger>
 <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Knob' Property='Fill' Value='White'/></Trigger>
 <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Frame' Property='BorderThickness' Value='1'/><Setter TargetName='Frame' Property='BorderBrush' Value='#D1FFFF'/></Trigger>
 </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<ControlTemplate x:Key='TrackBar' TargetType='RepeatButton'>
 <Grid Background='Transparent'><Border Height='5' CornerRadius='2.5' Background='{TemplateBinding Background}'/></Grid></ControlTemplate>
<Style TargetType='Slider'>
 <Setter Property='Cursor' Value='Hand'/><Setter Property='MinHeight' Value='32'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
 <Grid Background='Transparent'>
 <Border Height='5' CornerRadius='2.5' Background='#344962' Margin='7,0'/>
 <Track x:Name='PART_Track' Height='30' VerticalAlignment='Center'>
 <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False' Background='#66D7D8' Template='{StaticResource TrackBar}'/></Track.DecreaseRepeatButton>
 <Track.Thumb><Thumb Width='18' Height='28' Focusable='False'><Thumb.Template>
 <ControlTemplate TargetType='Thumb'><Grid><Ellipse Width='16' Height='16' Fill='#C6FFFF' Stroke='#6CDBDC' StrokeThickness='3'/></Grid></ControlTemplate>
 </Thumb.Template></Thumb></Track.Thumb>
 <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False' Background='Transparent' Template='{StaticResource TrackBar}'/></Track.IncreaseRepeatButton>
 </Track>
 <Border x:Name='Focus' IsHitTestVisible='False' CornerRadius='6' BorderThickness='1'/>
 </Grid><ControlTemplate.Triggers>
 <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Focus' Property='BorderBrush' Value='#5096AAC5'/></Trigger>
 </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
    static Brush Ink(string s){
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));b.Freeze();return b;
    }
    sealed class Landscape:FrameworkElement {
        public bool sunny,storm;
        static void Polygon(DrawingContext g,string fill,string path){g.DrawGeometry(Ink(fill),null,Geometry.Parse(path));}
        protected override void OnRender(DrawingContext g){
            g.PushTransform(new ScaleTransform(ActualWidth/200,ActualHeight/134));
            g.PushClip(new RectangleGeometry(new Rect(0,0,200,134),12,12));
            var sky=new LinearGradientBrush(((SolidColorBrush)Ink(sunny?"#37547D":"#1E355F")).Color,((SolidColorBrush)Ink(sunny?"#FFD69A":"#75A6C9")).Color,90);
            g.DrawRectangle(sky,null,new Rect(0,0,200,134));
            var ball=new Point(153,34);
            g.DrawEllipse(new RadialGradientBrush(sunny?Color.FromArgb(194,255,201,108):Color.FromArgb(97,164,226,255),Colors.Transparent),null,ball,46,46);
            g.DrawEllipse(Ink(sunny?"#FFF2BD":"#DEFAFF"),null,ball,13,13);
            Polygon(g,"#7298BC","M0,85 L31,64 46,72 79,48 96,59 111,55 141,75 172,49 200,67 200,128 0,127 Z");
            Polygon(g,"#CBECFA","M43,75 L79,48 96,59 111,55 126,65 111,61 105,66 93,64 79,56 71,64 68,61 Z");
            Polygon(g,"#38638C","M0,93 L29,71 57,83 110,38 152,81 176,62 200,74 200,128 0,128 Z");
            Polygon(g,"#DFF4FC","M57,83 L110,38 144,73 129,64 133,74 115,60 110,65 104,51 90,70 91,63 78,77 77,72 Z");
            Polygon(g,"#608AB0","M90,70 L104,51 110,65 115,60 133,74 108,66 111,72 105,69 103,61 Z");
            Polygon(g,"#1B4263","M0,78 L47,89 96,98 150,79 200,82 200,134 0,134 Z");
            Polygon(g,"#91C6DC","M0,104 Q36,97 83,102 T200,101 L200,134 0,134 Z");
            Polygon(g,"#497DA4","M0,111 Q70,104 111,108 T200,101 L200,134 0,134 Z");
            Polygon(g,"#B9E4F1","M0,132 Q49,119 78,120 C165,120 151,113 103,112 Q83,108 157,105 Q119,109 137,110 C170,117 148,121 117,123 L93,134 Z");
            for(int i=0;i<28;i++){
                double x=(i*47)%200,y=113-Math.Abs(x-93)*.17+3*Math.Cos(i),s=(.27+.6*(i%7)/6)*Math.Abs(x-96)/62;
                if(s<.16)continue;
                g.PushTransform(new TranslateTransform(x,y));g.PushTransform(new ScaleTransform(s,s));
                Polygon(g,i%3==0?"#16344D":"#102F49","M0,-27 L5,-15 3,-16 7,-8 4,-10 9,0 -9,0 -4,-10 -7,-8 -3,-16 -5,-15 Z");
                Polygon(g,"#A8D6E7","M0,-27 L2,-21 -1,-22 -4,-17 Z");g.Pop();g.Pop();
            }
            if(!sunny)for(int i=0;i<(storm?48:23);i++){
                double x=3+((i*121.7)%193),y=7+((i*27.4)%104);
                if(x<105&&y<50)continue;
                if(storm)g.DrawLine(new Pen(Ink("#A6D9F6FF"),1),new Point(x,y),new Point(x+4,y-3));
                else g.DrawEllipse(Ink("#CDF0FCFF"),null,new Point(x,y),.55+i%3*.36,.55+i%3*.36);
            }
            g.Pop();g.Pop();
        }
    }
    internal readonly Tuning model;
    readonly Action changed;
    readonly Action<string> action;
    static readonly string[] titles={"飄雪與積雪","暴風雪","太陽與融水","雪球物理","三維模擬","跨電腦丟雪球","手機丟雪球"};
    static readonly string[] icons={
        "M10 1 V19 M2 5 L18 15 M2 15 L18 5 M7 3 L10 6 13 3 M7 17 L10 14 13 17 M2 9 L6 8 5 4 M15 16 L14 12 18 11 M2 11 L6 12 5 16 M15 4 L14 8 18 9",
        "M2 7 H10 A3 3 0 1 0 7 4 M1 11 H16 A2.5 2.5 0 1 0 14 7 M4 15 H11 A2 2 0 1 1 9 17",
        "M10 2 C8 6 3.5 9 3.5 13 A6.5 6.5 0 0 0 16.5 13 C16.5 9 12 6 10 2 Z M7 13 Q7 15 9 16",
        "M12 18 A6.2 6.2 0 1 0 12 5.6 A6.2 6.2 0 1 0 12 18 M9 11 Q9.5 9 11.5 9 M1 3 H8 M1 7 H4 M1 11 H2",
        "M10 1 L18 5.4 18 14.6 10 19 2 14.6 2 5.4 Z M2 5.4 L10 10 18 5.4 M10 10 V19",
        "M1 6 H8 V14 H1 Z M12 6 H19 V14 H12 Z M3 17 H6 M14 17 H17 M4 3 H16 L14 1 M16 3 L14 5",
        "M6 1 H14 Q16 1 16 3 V17 Q16 19 14 19 H6 Q4 19 4 17 V3 Q4 1 6 1 M8 4 H12 M9 16 H11"};
    readonly C.Button[] nav=new C.Button[titles.Length];
    readonly C.CheckBox modeSwitch=new C.CheckBox{VerticalAlignment=VerticalAlignment.Center};
    C.CheckBox pageSwitch;
    public bool ShowVolumeStats{get{return page==4&&WindowState!=WindowState.Minimized;}}
    C.Button laboratory;
    readonly C.TextBlock particleCount=Text("3D",11,"#84BFCA",false);
    readonly C.TextBlock current=Text("一般飄雪",17,"#F4FBFF",true);
    readonly C.TextBlock save=Text("設定會自動儲存",12,"#91ABC2",false);
    readonly C.TextBlock heading=Text("",22,"#F1F7FC",true);
    readonly C.StackPanel rows=new C.StackPanel();
    readonly Landscape land=new Landscape();
    readonly C.ScrollViewer scroller=new C.ScrollViewer();
    readonly C.Button pause=Button("暫停雪景");
    readonly C.DockPanel root=new C.DockPanel();
    int page=-1;
    static C.TextBlock Text(string t,double size,string color,bool bold){
        return new C.TextBlock{Text=t,FontSize=size,Foreground=Ink(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static C.Button Button(string title){
        var button=new C.Button{Content=title,Height=34,FontSize=13,HorizontalContentAlignment=HorizontalAlignment.Center};
        AutomationProperties.SetName(button,title);return button;
    }
    static FrameworkElement NavSymbol(string data,string ink,double size){
        var drawing=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=Ink(ink),StrokeThickness=1.5,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var cell=new C.Grid{Width=22,Height=22};cell.Children.Add(drawing);
        return new C.Viewbox{Width=size,Height=size,Child=cell,VerticalAlignment=VerticalAlignment.Center};
    }
    static void DockIn(C.DockPanel parent,UIElement e,C.Dock side){
        C.DockPanel.SetDock(e,side);parent.Children.Add(e);
    }
    static C.StackPanel Row(){return new C.StackPanel{Orientation=C.Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    static C.Border Line(){return new C.Border{Height=1,Background=Ink("#23364B")};}
    static void NameControl(FrameworkElement control,string name,string note){
        AutomationProperties.SetName(control,name);AutomationProperties.SetHelpText(control,note);control.ToolTip=note;
    }
    public WeatherDesk(Tuning settings,Action onChange,Action<string> onAction,SnowLink network=null,MotionInput input=null){
        model=settings;changed=onChange;action=onAction;
        tiltInput=input??new MotionInput();
        link=network;
        Title="Snowfall 控制中心";Background=Ink("#101C2C");WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Microsoft JhengHei UI, Microsoft JhengHei, Segoe UI");FontSize=14;UseLayoutRounding=true;
        var bounds=SystemParameters.WorkArea;Width=Math.Min(916,bounds.Width-22);Height=Math.Min(622,bounds.Height-20);
        MinWidth=Math.Min(760,Width);MinHeight=Math.Min(522,Height);
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{
            CaptionHeight=46,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5),CornerRadius=new CornerRadius(9),UseAeroCaptionButtons=false});
        root.Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Parse(ResourcesMarkup);
        root.Background=Background;root.SnapsToDevicePixels=true;root.SetValue(C.TextBlock.FontFamilyProperty,FontFamily);
        Content=root;
        var bar=new C.DockPanel{Background=Ink("#0C1726"),Height=48};
        var brand=Row();brand.Margin=new Thickness(19,0,0,0);
        brand.Children.Add(NavSymbol(icons[0],"#78E0DF",24));
        var word=Text("Snowfall",18,"#F1FBFF",true);word.FontFamily=new FontFamily("Segoe UI");word.Margin=new Thickness(9,0,13,1);
        brand.Children.Add(word);brand.Children.Add(Text("控制中心",13,"#93ACC4",false));
        var build=Text("v17.1.0",11,"#82C9D1",true);
        build.ToolTip="3D 粒子模擬 100 Hz · 2D Aether.Physics2D 180 Hz";
        brand.Children.Add(new C.Border{Background=Ink("#15313E"),CornerRadius=new CornerRadius(4),
            Padding=new Thickness(7,2,7,3),Margin=new Thickness(11,1,0,0),VerticalAlignment=VerticalAlignment.Center,Child=build});
        var caps=Row();caps.Margin=new Thickness(0,0,7,0);
        var mode=Row();mode.Margin=new Thickness(6,0,19,0);
        var modeTitle=Text("3D 模擬",13,"#D6E6F5",true);modeTitle.Margin=new Thickness(0,0,10,0);
        mode.Children.Add(modeTitle);mode.Children.Add(modeSwitch);
        NameControl(modeSwitch,"3D 模擬總開關","關閉可切回 2D，繼續飄雪、滾球和融雪");
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(modeSwitch,true);
        modeSwitch.Click+=delegate{SetMode(modeSwitch.IsChecked==true);};
        caps.Children.Add(mode);
        caps.Children.Add(new C.Border{Width=1,Height=19,Margin=new Thickness(0,0,8,0),Background=Ink("#2B415A")});
        foreach(string key in new[]{"最小化","關閉設定"}){
            bool minimize=key=="最小化";var b=Button(key);b.Padding=new Thickness(0);b.Width=43;
            b.Background=Brushes.Transparent;b.ToolTip=key;b.Content=NavSymbol(minimize?"M4,10 H16":"M4,4 L16,16 M4,16 L16,4","#BBD1E3",18);
            b.Click+=delegate{if(minimize)WindowState=WindowState.Minimized;else Close();};
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b,true);caps.Children.Add(b);
        }
        DockIn(bar,caps,C.Dock.Right);bar.Children.Add(brand);DockIn(root,bar,C.Dock.Top);DockIn(root,Line(),C.Dock.Top);
        var side=new C.DockPanel{Width=226,Background=Ink("#0D1827"),LastChildFill=false};
        DockIn(root,side,C.Dock.Left);
        var hero=new C.Grid{Height=Height<590?95:125,Margin=new Thickness(15,17,15,16)};
        hero.Children.Add(land);
        var title=new C.StackPanel{Margin=new Thickness(14,12,0,0),VerticalAlignment=VerticalAlignment.Top};
        title.Children.Add(Text("目前天氣",11,"#CEE4F4",false));current.Margin=new Thickness(0,4,0,0);title.Children.Add(current);
        hero.Children.Add(title);DockIn(side,hero,C.Dock.Top);
        var bottom=new C.StackPanel{Margin=new Thickness(16,6,16,20)};
        pause.Height=35;pause.Click+=delegate{action("pause");};
        bottom.Children.Add(pause);
        var hot=Text("開關  Ctrl + Alt + Shift + S",12,"#8FA8C0",false);
        hot.Margin=new Thickness(0,11,0,0);hot.HorizontalAlignment=HorizontalAlignment.Center;bottom.Children.Add(hot);
        DockIn(side,bottom,C.Dock.Bottom);
        for(int i=0;i<nav.Length;i++){
            int p=i;
            var btn=nav[i]=Button(titles[i]);btn.Height=Height<590?28:36;btn.FontSize=14;
            btn.Margin=new Thickness(14,2,14,2);btn.HorizontalContentAlignment=HorizontalAlignment.Left;
            btn.Click+=delegate{SelectPage(p);};DockIn(side,btn,C.Dock.Top);
        }
        DockIn(root,new C.Border{Width=1,Background=Ink("#203145")},C.Dock.Left);
        var area=new C.DockPanel{Margin=new Thickness(29,0,29,0)};root.Children.Add(area);
        var cap=new C.DockPanel{Height=73,LastChildFill=true};
        reset=Button("還原此頁");reset.Background=Ink("#1D3046");reset.Foreground=Ink("#BFD5E7");
        reset.Click+=delegate{model.Reset(page);changed();SelectPage(page);};
        DockIn(cap,reset,C.Dock.Right);DockIn(cap,linkStatus,C.Dock.Right);cap.Children.Add(heading);DockIn(area,cap,C.Dock.Top);
        laboratory=Button("開啟 3D 試驗場");laboratory.Background=Ink("#12465A");laboratory.Foreground=Ink("#A3F5EE");
        laboratory.Margin=new Thickness(6,0,10,0);
        laboratory.Click+=delegate{action("lab");};
        cap.Children.Remove(heading);DockIn(cap,laboratory,C.Dock.Right);
        var labels=new C.StackPanel{VerticalAlignment=VerticalAlignment.Center};labels.Children.Add(heading);
        labels.Children.Add(particleCount);cap.Children.Add(labels);
        DockIn(area,Line(),C.Dock.Top);
        BuildWeatherStrip();DockIn(area,weatherStrip,C.Dock.Top);
        var footer=new C.DockPanel{Height=70};
        var group=Row();
        int z=0;
        foreach(string label in new[]{"飄雪","暴風雪","放晴"}){
            string name=label;var b=Button(name);b.Height=36;
            if(z==1)stormNow=b;
            if(z==2)sunNow=b;
            b.Margin=new Thickness(7,0,0,0);
            var face=Row();
            face.Children.Add(NavSymbol(z==2?sunSymbol:icons[z],z==2?"#FFDA8E":"#93DDE8",17));
            var t=Text(name,13,z==2?"#FFE0A4":"#CEEBF4",true);t.Margin=new Thickness(7,0,0,0);face.Children.Add(t);b.Content=face;
            if(z==2)b.Background=Ink("#40352C");
            b.Click+=delegate{action(name);};group.Children.Add(b);z++;
        }
        DockIn(footer,group,C.Dock.Right);footer.Children.Add(save);DockIn(area,footer,C.Dock.Bottom);
        DockIn(area,Line(),C.Dock.Bottom);
        scroller.VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto;scroller.HorizontalScrollBarVisibility=C.ScrollBarVisibility.Disabled;
        scroller.Content=rows;area.Children.Add(scroller);
        PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Escape){Close();e.Handled=true;}};
        SelectPage(0);
    }
    void AddSetting(Tuning.Option option){
        var panel=new C.Grid{MinHeight=page==0?58:56,Margin=new Thickness(0,0,0,0)};
        weatherRows[option.key]=panel;
        panel.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new GridLength(1.18,GridUnitType.Star)});
        panel.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        panel.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new GridLength(96)});
        var desc=new C.StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(1,6,16,6)};
        if(model.Is("smooth3")&&(option.key=="spacing"||option.key=="tank"||option.key=="loops")){
            panel.IsEnabled=false;panel.Opacity=.52;
        }
        desc.Children.Add(Text(option.title,14,"#E9F2FA",true));
        var desc2=Text(option.hint,12,"#96ADC4",false);desc2.Margin=new Thickness(0,4,0,0);
        desc2.TextWrapping=TextWrapping.Wrap;desc.Children.Add(desc2);panel.Children.Add(desc);
        if(option.Toggle){
            C.Grid.SetColumnSpan(desc,2);
            var box=new C.CheckBox{IsChecked=model.Is(option.key),VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,3,0)};
            NameControl(box,option.title,option.hint);
            if(option.key=="volume"){
                pageSwitch=box;
                box.Click+=delegate{SetMode(box.IsChecked==true);};
            }else box.Click+=delegate{
                model.Set(option.key,box.IsChecked==true?1:0);changed();
                if(option.key=="motion"||option.key=="auto")SyncMode();
                if(option.key=="smooth3")RefreshPage();
            };
            C.Grid.SetColumn(box,2);panel.Children.Add(box);
        }else{
            var slider=new C.Slider{Minimum=option.min,Maximum=option.max,TickFrequency=option.step,SmallChange=option.step,
                LargeChange=option.step*5,IsMoveToPointEnabled=true,IsSnapToTickEnabled=true,
                Value=model[option.key],VerticalAlignment=VerticalAlignment.Center};
            if(!panel.IsEnabled)slider.Value=option.key=="spacing"?7:option.key=="tank"?36:2;
            var amount=Text(slider.Value+option.unit,13,"#8FE4E2",true);
            amount.FontFamily=new FontFamily("Segoe UI, Microsoft JhengHei UI");amount.HorizontalAlignment=HorizontalAlignment.Center;
            var display=new C.Border{Background=Ink("#183444"),CornerRadius=new CornerRadius(6),Child=amount,Height=29,Width=79,
                HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,2,0)};
            NameControl(slider,option.title,option.hint);
            slider.ValueChanged+=delegate{
                model.Set(option.key,(int)Math.Round(slider.Value));amount.Text=model[option.key]+option.unit;
                if(page==2)trajectory.InvalidateVisual();
                changed();
            };
            C.Grid.SetColumn(slider,1);panel.Children.Add(slider);
            C.Grid.SetColumn(display,2);panel.Children.Add(display);
        }
        rows.Children.Add(panel);
    }
    internal void SelectPage(int n){
        page=n;heading.Text=titles[page];
        if(n>=5)SaveStatus("配對僅本次有效");
        else if(save.Text=="配對僅本次有效")SaveStatus("設定會自動儲存");
        reset.Visibility=page>=5?Visibility.Collapsed:Visibility.Visible;
        linkStatus.Visibility=page==5?Visibility.Visible:Visibility.Collapsed;
        laboratory.Visibility=particleCount.Visibility=page==4?Visibility.Visible:Visibility.Collapsed;
        for(int k=0;k<nav.Length;k++){
            bool selected=k==page;
            nav[k].Background=selected?Ink("#183949"):Brushes.Transparent;
            var view=Row();view.Children.Add(NavSymbol(icons[k],selected?"#7CE3DB":"#8FAEC7",20));
            var t=Text(titles[k],14,selected?"#9EECE8":"#B6CADD",selected);
            t.Margin=new Thickness(13,0,0,0);view.Children.Add(t);nav[k].Content=view;
        }
        rows.Children.Clear();weatherRows.Clear();pageSwitch=null;
        weatherStrip.Visibility=page<=2?Visibility.Visible:Visibility.Collapsed;
        if(page==2)rows.Children.Add(trajectory);
        if(page==5)ShowLink();
        if(page==6)ShowPhone();
        foreach(var option in Tuning.Options)if(option.page==page&&!weatherSwitches.ContainsKey(option.key)){
            if(rows.Children.Count>0)rows.Children.Add(Line());
            AddSetting(option);
            if(option.key=="motion")AddMotionControls();
        }
        scroller.ScrollToTop();
        SyncMode();
    }
    void SetMode(bool active){
        model.Set("volume",active?1:0);SyncMode();changed();
    }
    public void SyncMode(){
        SyncWeather();
        MotionStatus();
        bool active=model.Is("volume");
        modeSwitch.IsChecked=active;
        if(pageSwitch!=null)pageSwitch.IsChecked=active;
        laboratory.IsEnabled=active;
        laboratory.Opacity=active?1:.48;
        if(!active)particleCount.Text="目前使用 2D，開啟 3D 後即可進入試驗場";
        else if(particleCount.Text.StartsWith("目前使用 2D"))particleCount.Text="3D 模擬已開啟";
    }
    internal void VerifySwitch(){
        if(model.Is("volume")||modeSwitch.IsChecked!=false||laboratory.IsEnabled)
            throw new Exception("2D default");
        SetMode(true);SelectPage(4);
        if(pageSwitch.IsChecked!=true||!laboratory.IsEnabled||!model.Is("volume"))
            throw new Exception("3D header");
        SetMode(false);
        if(pageSwitch.IsChecked!=false||modeSwitch.IsChecked!=false||laboratory.IsEnabled)
            throw new Exception("3D page");
        model.Set("volume",1);SyncMode();
        if(modeSwitch.IsChecked!=true||pageSwitch.IsChecked!=true)throw new Exception("3D tray");
        model.Reset(4);SelectPage(4);
        if(model.Is("volume")||modeSwitch.IsChecked!=false||laboratory.IsEnabled)
            throw new Exception("3D reset");
        Console.WriteLine("PASS 2D default, synced 3D controls, lab availability and reset");
    }
    public void RefreshPage(){SelectPage(page);}
    public void VolumeStatus(string status){if(page==4&&model.Is("volume")&&particleCount.Text!=status)particleCount.Text=status;}
    public void SaveStatus(string s){save.Text=s;save.Foreground=Ink(s.Contains("無法")?"#FFB385":"#9AB7CC");}
    public void State(string weather,bool paused){
        if(tiltPaused!=paused){tiltPaused=paused;MotionStatus();}
        var label=paused?"已暫停":weather;
        if(label!=current.Text){
            current.Text=label;land.sunny=weather=="晴天"||weather=="日出"||weather=="日落";land.storm=weather=="暴風雪";land.InvalidateVisual();
        }
        string msg=paused?"繼續雪景":"暫停雪景";
        if((string)pause.Content!=msg){pause.Content=msg;AutomationProperties.SetName(pause,msg);}
    }
    internal void Snapshot(int n,string file){
        SelectPage(n);State(n==2?"晴天":n==1?"暴風雪":"一般飄雪",false);
        root.Measure(new Size(916,622));root.Arrange(new Rect(0,0,916,622));root.UpdateLayout();
        var bitmap=new RenderTargetBitmap(1145,778,120,120,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(file))png.Save(stream);
    }
}
partial class Drift {
    static void TestWater(){
        foreach(int fps in new[]{24,60,120}){
            var scene=new Drift(1280,672){Automatic=false,OutletHeight=fps==60?48:0};
            scene.Track(new Rect(106,304,942,112));
            scene.Windows(new List<Pane>{new Pane{id=(IntPtr)29,bounds=new Rect(86,465,980,84)}});
            scene.Mature();scene.StartSun();
            var q=new Orb{x=472,y=105,r=24,loose=492};
            scene.balls.Add(q);scene.Grab(q,new Point(q.x,q.y));
            double initial=q.Mass+scene.floor.Total()+scene.edges[0].Total()+scene.rim.Total();
            double peak=0;
            for(int k=0;k<fps*20;k++){
                scene.Step(1.0/fps,-80,-80);
                double remain=scene.floor.Total()+scene.edges[0].Total()+scene.rim.Total();
                if(scene.balls.Contains(q))remain+=q.Mass;
                double moving=scene.InTransit();peak=Math.Max(peak,moving);
                if(Math.Abs(initial-remain-scene.generated)>.001||Math.Abs(scene.generated-moving-scene.west-scene.east)>.001)
                    throw new Exception("water budget "+k+" "+(initial-remain-scene.generated));
            }
            if(scene.caughtDrops<5||scene.dripCount<50||peak<15000||scene.west<initial*.15||scene.east<initial*.15||Math.Abs(scene.west+scene.east-initial)>.01||scene.InTransit()>.01)
                throw new Exception("outlet or pool "+scene.west+" "+scene.east+" "+scene.InTransit());
            Console.WriteLine("PASS runoff {0} fps, {1} drops, {2} landed on lower windows, total {3:F2} left {4:F2} right {5:F2}",
                fps,scene.dripCount,scene.caughtDrops,initial,scene.west,scene.east);
        }
        var off=new Drift(1200,680){Automatic=false};
        off.options.Set("settle",0);off.options.Set("flakes",240);off.Configure();off.StartStorm(225,300);
        for(int n=0;n<500;n++)off.Step(.02,100,10);
        if(off.floor.Total()!=0)throw new Exception("disabled accumulation");
        off.options.Set("gravity",165);off.options.Set("flow",650);off.options.Set("auto",0);
        off.Configure();off.StartSun();
        if(Math.Abs(off.world.Gravity.Y*Scale-Gravity*1.65)>.01||off.flowSpeed!=650||off.Automatic)
            throw new Exception("live change");
        var center=new Drift(1000,500);
        center.MeltOn(center.floor,500,5000);
        center.Flow(.02);
        if(center.east!=0||center.west!=0||center.InTransit()<4999)throw new Exception("premature exit");
        for(int n=0;n<300;n++)center.Flow(.02);
        if(Math.Abs(center.east-2500)>.0001||Math.Abs(center.west-2500)>.0001)throw new Exception("asymmetric");
        Console.WriteLine("PASS accumulation switch, live gravity, independent flow and two outlets");
        string temp=Path.Combine(Environment.CurrentDirectory,"settings-test11.ini");
        try{
            var t=new Tuning();
            foreach(var entry in Tuning.Options)t.Set(entry.key,entry.max);
            if(!t.Save(temp))throw new Exception("settings create");
            var round=Tuning.Read(temp);
            foreach(var entry in Tuning.Options)if(round[entry.key]!=entry.max)throw new Exception(entry.key);
            round.Reset(2);
            if(round["height"]!=120||round["flow"]!=260||!round.Save(temp))throw new Exception("page reset");
            File.AppendAllText(temp,"flow=-9999\nheight=9999\nunknown=20\ncalm=oops\n");
            round=Tuning.Read(temp);
            if(round["flow"]!=70||round["height"]!=120||round["calm"]!=90)throw new Exception("range validation");
            if(!round.Is("volume"))throw new Exception("3D setting lost");
            round.Set("volume",0);
            if(!round.Save(temp)||Tuning.Read(temp).Is("volume"))throw new Exception("2D setting lost");
            Console.WriteLine("PASS {0} settings saved, loaded, reset per page and range checked",Tuning.Options.Length);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
partial class Drift {
    static void TestMovingWindows(){
        foreach(bool remove in new[]{false,true}){
            var desk=new Drift(1100,660){Automatic=false};
            var high=new Pane{id=(IntPtr)881,bounds=new Rect(55,110,350,90)};
            var low=new Pane{id=(IntPtr)882,bounds=new Rect(15,315,460,100)};
            var both=new List<Pane>{high,low};
            desk.Windows(both);
            var bank=desk.windows[high.id];var lower=desk.windows[low.id];
            for(int i=0;i<=320;i++)bank.snow[i]=7+3*Math.Sin(i*.04);
            double start=bank.Total();
            var ball=new Orb{r=11,x=231,y=bank.y-21,bed=bank};desk.balls.Add(ball);
            double originalBallMass=ball.Mass;
            if(remove)both.RemoveAt(0);else high.bounds.Offset(560,0);
            desk.Windows(both);
            double falling=0;foreach(var f in desk.fragments)falling+=f.volume;
            if(bank.Total()>.0001||Math.Abs(falling-start)>.0001||ball.x!=231||ball.bed!=null)
                throw new Exception("window carried detached material");
            desk.Evolve(.13);
            if(desk.fragments.Count==0||ball.y<95||lower.Total()>0)throw new Exception("floating bank");
            for(int tick=0;tick<180;tick++)desk.Evolve(1.0/60);
            double final=lower.Total()+desk.floor.Total();
            foreach(var q in desk.balls)final+=q.Mass;
            foreach(var piece in desk.fragments)final+=piece.volume;
            if(desk.fragments.Count!=0||Math.Abs(final-start-originalBallMass)>.001||lower.Total()<start*.93)
                throw new Exception("falling window snow "+final+" expected "+(start+originalBallMass)+
                    " remaining "+desk.fragments.Count+" lower "+lower.Total()+" balls "+desk.balls.Count);
        }
        var sample=new Drift(950,510){Automatic=false};
        sample.Track(new Rect(120,182,420,100));
        var ridge=sample.rim;ridge.snow[96]=11;ridge.snow[270]=9;
        double mass=ridge.Total(),x0=ridge.x;
        sample.Track(new Rect(121,182,420,100));
        if(Math.Abs(ridge.snow[96]-11)>.01||ridge.x!=x0+1)throw new Exception("static friction");
        sample.Track(new Rect(280,182,420,100));
        double balance=ridge.Total();foreach(var f in sample.fragments)balance+=f.volume;
        if(sample.fragments.Count==0||ridge.Total()<=0||ridge.snow[270]>.001||Math.Abs(balance-mass)>.001)
            throw new Exception("slip on moving input");
        Console.WriteLine("PASS 2D moving, resized and removed windows, lower catch, loose ball and input friction");
    }
    static void TestContact(){
        TestMovingWindows();
        int self=System.Diagnostics.Process.GetCurrentProcess().Id;
        IntPtr desk=(IntPtr)819;
        if(!Pane.IncludeProcess(self,desk,desk)||Pane.IncludeProcess(self,(IntPtr)117,desk)||
            Pane.IncludeProcess(self,(IntPtr)117,IntPtr.Zero)||!Pane.IncludeProcess(self+1,(IntPtr)117,desk))
            throw new Exception("settings HWND whitelist");
        var top=new Drift(1280,672){Automatic=false};
        var settings=new Pane{id=desk,bounds=new Rect(182,32,916,622)};
        top.Windows(new List<Pane>{settings});
        var ledge=top.windows[desk];double midway=0;
        for(int i=0;i<1800;i++){
            top.Step(1.0/60,-200,-200);
            if(i==360)midway=ledge.Total();
        }
        if(midway<=0||ledge.Total()<=midway)throw new Exception("desk progress");
        double old=ledge.Total();
        settings.bounds.Offset(-90,128);
        top.Windows(new List<Pane>{settings});
        double falling=0;foreach(var f in top.fragments)falling+=f.volume;
        if(top.windows[desk]!=ledge||ledge.y!=160.5||ledge.Total()>.001||Math.Abs(old-falling)>.001)
            throw new Exception("panel move");
        top.Evolve(.8);
        if(ledge.Total()<old*.6)throw new Exception("panel catch");
        for(int i=0;i<48;i++)top.Step(1.0/60,230+i*4,155);
        if(top.balls.Count!=1||top.balls[0].bed!=ledge||top.balls[0].r<8)throw new Exception("panel interaction");
        settings.bounds.Offset(0,-128);top.Windows(new List<Pane>{settings});
        top.Evolve(.28);
        if(top.balls[0].bed!=null||top.balls[0].y<34)throw new Exception("top jam");
        Console.WriteLine("PASS panel HWND, progressive cover, moving ledge catch, rolling and low clearance release");
        foreach(int sign in new[]{-1,1})foreach(int scenario in new[]{0,1,2,3,4,5}){
            var field=new Drift(1000,680){Automatic=false};
            if(scenario==4)field.shatter=2.2;
            if(scenario==5)field.shatter=.45;
            double v=scenario==0?110:scenario==1?80:scenario==4?790:scenario==5?355:990;
            double start=scenario==3?64:23;
            var q=new Orb{x=sign<0?start:1000-start,y=270,r=20,v=sign*v,u=scenario==1?810:0};
            double total=q.Mass;field.balls.Add(q);
            if(scenario==3){
                field.Grab(q,new Point(q.x,q.y));
                field.Drag(new Point(q.x+sign*800,q.y),.016);
            }
            field.Evolve(.092);
            bool smash=scenario==2||scenario==3||scenario==5;
            if(field.contactsSeen==0||(field.breaks>0)!=smash)
                throw new Exception("wall "+sign+" case "+scenario+" v "+q.v+" hit "+field.contactsSeen+" broke "+field.breaks);
            if(smash){
                if(field.held!=null||field.pull!=null||field.fragments.Count==0||field.balls.Count>0)
                    throw new Exception("wall joint release");
                foreach(var f in field.fragments)if(f.v*sign>1)throw new Exception("outward shrapnel");
                field.Evolve(3);
                if(Math.Abs(field.floor.Total()-total)>.001||field.fragments.Count>0)throw new Exception("wall budget");
            }
        }
        Console.WriteLine("PASS 12 wall cases, gentle, glancing, hard, held and variable strength, mass returned");
        foreach(int side in new[]{-1,1}){
            var d=new Drift(800,440){Automatic=false};
            double x=side<0?104:696;
            var q=new Orb{x=x,y=174,r=24};
            d.balls.Add(q);d.Grab(q,new Point(x,174));
            for(int i=0;i<150;i++){
                d.Drag(new Point(x+side*Math.Min(104,i),174),1.0/60);
                d.Evolve(1.0/60);
            }
            if(d.breaks!=0||d.held!=q||d.contactsSeen<5)throw new Exception("continuous hand pressure");
            d.Release();d.Evolve(.1);
            if(d.breaks>0||Math.Abs(q.v)>20)throw new Exception("wall launch");
        }
        Console.WriteLine("PASS slow drag into each wall and steady pressure without shattering");
        for(int n=0;n<4;n++){
            serial=15;
            var d=new Drift(1280,672){Automatic=false};
            d.Track(new Rect(210,482,900,110));d.Mature();
            double dt=1.0/(n==1?30:60),travel=0,slip=0;
            double speed=n==3?780:300;
            Orb q=null;
            for(int i=0;i*dt<=Math.Min(1.55,515/speed);i++){
                double t=i*dt,x=340+speed*t;
                if(n==2&&t>.8)x=580-(t-.8)*280;
                double before=q==null?0:q.x,a=q==null?0:q.angle,r=q==null?0:q.r;
                d.Step(dt,x,476);
                if(q==null){if(d.balls.Count>0)q=d.balls[0];continue;}
                double distance=q.x-before,turn=(q.angle-a)*.5*(q.r+r);
                if(t>.07&&q.bed==d.rim){
                    travel+=Math.Abs(distance);slip+=Math.Abs(distance-turn);
                }
            }
            if(travel<280||slip>travel*.055||d.balls.Count!=1)throw new Exception("roll or stick "+n);
            Console.WriteLine("PASS rolling {0}, travel {1:F1}, relative slip {2:F2}%",n,travel,100*slip/travel);
        }
    }
    static void TestWaterPhysics(){
        var sponge=new Drift(960,515){Automatic=false};
        for(int j=0;j<=320;j++)sponge.floor.snow[j]=24;
        for(int j=112;j<=208;j++)sponge.MeltOn(sponge.floor,j*3,92);
        for(int k=0;k<16;k++)sponge.Flow(.016);
        double heldWater=0;
        for(int i=0;i<=320;i++)heldWater+=sponge.soaked[i];
        if(heldWater<sponge.generated*.72||Math.Abs(sponge.generated-sponge.InTransit()-sponge.west-sponge.east)>.0001)
            throw new Exception("porosity "+heldWater);
        Console.WriteLine("PASS pore absorption {0:F1}% after 0.256 s",100*heldWater/sponge.generated);
        foreach(int dir in new[]{-1,1}){
            var basin=new Drift(960,515){Automatic=false,OutletHeight=45};
            for(int j=106;j<=124;j++)basin.floor.snow[j]=basin.floor.snow[320-j]=38;
            for(int j=128;j<=192;j++)basin.MeltOn(basin.floor,j*3,basin.liquidUnit*10);
            for(int k=0;k<80;k++)basin.Flow(.018);
            double contained=0;
            for(int j=115;j<=205;j++)contained+=basin.pond[j];
            if(contained<basin.generated*.91)throw new Exception("leaking dam "+contained/basin.generated);
            for(int j=136;j<=184;j++)
                if(Math.Abs(basin.head[j]-basin.head[160])>1.2||basin.head[j]<7)
                    throw new Exception("water climbing banks");
            for(int j=106;j<=124;j++)basin.floor.snow[dir<0?j:320-j]=2.25;
            for(int k=0;k<320;k++)basin.Flow(.018);
            double near=dir>0?basin.east:basin.west,far=dir>0?basin.west:basin.east;
            if(near<basin.generated*.20||far>near*.10)throw new Exception("overtop "+dir+" "+near+" "+far);
            for(int j=0;j<=320;j++)basin.floor.snow[j]=0;
            for(int k=0;k<490;k++)basin.Flow(.018);
            double remaining=basin.InTransit();
            if(Math.Abs(basin.generated-basin.east-basin.west)>.0001||remaining>.0001)
                throw new Exception("barrier cleared "+remaining);
            Console.WriteLine("PASS blocked {0:F1}%, lower sill {1} spilled {2:F0}, far side {3:F0}, drained after thaw",100*contained/basin.generated,dir,near,far);
        }
        var pool=new Drift(960,515){Automatic=false};
        for(int j=0;j<NWater;j++)pool.MeltOn(pool.floor,j*3,pool.liquidUnit*9);
        var q=new Orb{x=480,y=506,r=8,u=300};
        pool.balls.Add(q);pool.Fit(q);pool.Displace();
        if(pool.excludedDepth[160]<.8||Math.Abs(pool.generated-pool.InTransit())>.001)throw new Exception("immersed volume");
        pool.Evolve(FixedDt);
        if(q.u>=300||pool.velocity[160]>=0||pool.velocity[161]<=0)throw new Exception("water displacement");
        pool.drops.Add(new WaterDrop{x=480,y=499,amount=1600,r=2.2,vy=690});
        pool.generated+=1600;pool.Flow(.02);
        if(pool.splashes<2||pool.drops.Count!=2||Math.Abs(pool.generated-pool.InTransit()-pool.east-pool.west)>.0001)
            throw new Exception("impact");
        Console.WriteLine("PASS immersion drag, displaced liquid, impact ripple, real spray budget");
        foreach(int speed in new[]{70,650}){
            var test=new Drift(1230,680){Automatic=false,OutletHeight=60,flowSpeed=speed,gravityScale=2.3};
            for(int j=0;j<NWater;j++)test.floor.snow[j]=Math.Max(0,20*Math.Cos(j*.14));
            for(int k=0;k<90;k++){
                test.MeltOn(test.floor,k*53%1230,7150);
                test.Flow(k%2==0?.08:.007);
                double remain=test.InTransit();
                if(double.IsNaN(remain)||Math.Abs(remain+test.west+test.east-test.generated)>.0001)throw new Exception("large step");
                for(int j=0;j<NWater;j++)if(test.pond[j]<-1e-8||test.soaked[j]<-1e-8||test.seep[j]<-1e-8)throw new Exception("negative volume");
            }
        }
        Console.WriteLine("PASS runoff at 70/650, high gravity, variable steps and no negative volumes");
    }
}
// Each worker owns exactly one native world. UI requests are coalesced,
// so a slower high-resolution solve never creates a growing frame queue.
sealed class Volume3 : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Frame {
        public float dt,gravity,settle,depth,spacing,cohesion,viscosity,flow,heat,melt,alpha;
        public float sun,sx,sy,storm,axis,width,wind,limit,friction,strength,throwGain,maxRadius;
        public float x,y,dragX,dragY,turn,pitch,flakes,speed,dropSize;
        public int loops,grab,merge,mode,reset,drains,gate,fast,noWater,noSun,noStorm;
        public float side,jolt;
        public int shakeKey;
        public float shakeSpeed,lowSun;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Ledge {
        public float x0,x1,y,z0,z1,baseX,span;
        public int key;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Sphere {
        public float x,y,r,vx,vy,z,vz;
        public int key;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Stats {
        public int snow,water,balls,packed,added,west,east,broken,merged,thawed,live,steps,exported,removed;
        public float time,zmin,zmax,press,energy;
    }
    const string lib="SnowVolume.dll";
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern int snow_abi();
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern int snow_flight_size();
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern int snow_enter(IntPtr p,ref Flight shot);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern int snow_take(IntPtr p,[Out] Flight[] shots,int capacity);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr snow_create(float w,float h,float depth,float spacing);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern void snow_destroy(IntPtr p);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern int snow_run(IntPtr p,ref Frame f,[In] Ledge[] strips,int count,[Out] Sphere[] balls,int capacity,out Stats stats);
    [DllImport(lib,CallingConvention=CallingConvention.Cdecl)]static extern int snow_pixels(IntPtr p,[Out] int[] pixels,int width,int height);
    static int Size(Type type){return Marshal.SizeOf(type);}
    internal static void Check(){
        if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,lib)))throw new FileNotFoundException(lib);
        int stamp=1000000*Size(typeof(Frame))+10000*Size(typeof(Ledge))+100*Size(typeof(Stats))+Size(typeof(Sphere));
        if(stamp!=snow_abi()||Size(typeof(Flight))!=snow_flight_size())throw new InvalidOperationException("SnowVolume.dll ABI");
    }
    public static Frame Settings(Tuning o){
        bool fast=o.Is("smooth3");
        return new Frame{gravity=(float)o.Scale("gravity"),settle=(float)o.Scale("settle"),
            noWater=1-o["water"],noSun=1-o["sun"],noStorm=1-o["storm"],
            depth=fast?36:o["tank"],spacing=fast?7:o["spacing"],cohesion=(float)o.Scale("stick"),viscosity=(float)o.Scale("viscosity"),
            flow=o["flow"],heat=(float)o.Scale("heat"),melt=(float)o.Scale("thaw"),alpha=(float)o.Scale("alpha"),
            wind=(float)o.Scale("wind"),limit=o["height"],friction=(float)o.Scale("friction"),strength=(float)o.Scale("strength"),
            throwGain=(float)o.Scale("throw"),maxRadius=o["maxRadius"],x=-999,y=-999,flakes=o["flakes"],
            speed=(float)o.Scale("fall"),dropSize=(float)o.Scale("drops"),loops=fast?2:o["loops"],merge=o["merge"],drains=1,fast=fast?1:0};
    }
    readonly float w,h;
    readonly int width,height;
    readonly object sync=new object();
    readonly AutoResetEvent signal=new AutoResetEvent(false);
    readonly Thread worker;
    const int MaxStroke=5;
    readonly List<Frame> motion=new List<Frame>(MaxStroke-1);
    bool stopped,waiting,ready;
    Frame input;
    Ledge[] pending;
    int[] buffer,display;
    int produced;
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    long rateStart;
    public int FrameRate {get;private set;}
    public readonly bool Reduced;
    Sphere[] bodies=new Sphere[0];
    Stats info;
    public string Error {get;private set;}
    public Stats Last {get;private set;}
    public Sphere[] Balls {get;private set;}
    public WriteableBitmap Image {get;private set;}
    readonly SnowLink link;
    readonly Queue<Flight> incoming=new Queue<Flight>();
    internal Action<Volume3> OnFrame;
    internal void Enter(Flight shot){
        lock(sync){if(!stopped&&incoming.Count<32)incoming.Enqueue(shot);}
    }
    public Volume3(double logicalWidth,double logicalHeight,int pixelsX,int pixelsY,SnowLink connection=null,bool reduced=false){
        link=connection;
        Reduced=reduced;
        w=(float)logicalWidth;h=(float)logicalHeight;
        width=reduced?(int)Math.Ceiling(pixelsX*.8):pixelsX;
        height=reduced?(int)Math.Ceiling(pixelsY*.8):pixelsY;
        Balls=new Sphere[0];
        Image=new WriteableBitmap(width,height,96,96,PixelFormats.Pbgra32,null);
        buffer=new int[width*height];display=new int[width*height];
        worker=new Thread(Run){IsBackground=true,Name="Snowfall 3D",Priority=ThreadPriority.BelowNormal};
        worker.Start();
    }
    internal bool WaitStopped(int milliseconds){return worker.Join(milliseconds);}
    void Run(){
        IntPtr scene=IntPtr.Zero;
        try{
            Check();
            var pixels=new int[width*height];var faces=new Sphere[128];
            var samples=new Frame[MaxStroke];
            var arrivals=new Flight[32];var exits=new Flight[16];
            float oldSpacing=0,oldDepth=0;
            for(;;){
                signal.WaitOne();
                Frame f;Ledge[] strips;int segments,received=0;
                lock(sync){
                    if(stopped)break;
                    if(!waiting)continue;
                    f=input;strips=pending;waiting=false;
                    motion.CopyTo(samples);segments=motion.Count;
                    motion.Clear();samples[segments++]=f;
                    while(incoming.Count>0)arrivals[received++]=incoming.Dequeue();
                }
                if(scene==IntPtr.Zero||f.spacing!=oldSpacing||f.depth!=oldDepth||(f.reset&1)!=0){
                    if(scene!=IntPtr.Zero){snow_destroy(scene);scene=IntPtr.Zero;}
                    scene=snow_create(w,h,f.depth,f.spacing);
                    if(scene==IntPtr.Zero)throw new InvalidOperationException("volume size");
                    oldSpacing=f.spacing;oldDepth=f.depth;
                }
                for(int j=0;j<received;j++)
                    if(snow_enter(scene,ref arrivals[j])!=1)throw new InvalidOperationException("incoming sphere");
                // Preserve transitions but don't spend an entire slow frame
                // simulating a backlog of stale pointer samples.
                float budget=f.fast!=0&&segments>1?.03f:.06f;
                float elapsed=0;for(int i=0;i<segments;i++)elapsed+=samples[i].dt;
                float ratio=elapsed>budget?budget/elapsed:1;
                Stats stats=new Stats();int count=0;
                for(int i=0;i<segments;i++){
                    lock(sync){if(stopped)return;}
                    int route=link==null?0:link.ExitRoute;
                    samples[i].gate=Math.Sign(route);
                    samples[i].dt*=ratio;
                    count=snow_run(scene,ref samples[i],strips,strips.Length,faces,faces.Length,out stats);
                    if(count<0||stats.live+stats.west+stats.east+stats.exported+stats.removed!=stats.added||float.IsNaN(stats.energy))
                        throw new InvalidOperationException("volume state");
                    if(route!=0){
                        int sent=snow_take(scene,exits,exits.Length);
                        if(sent<0)throw new InvalidOperationException("outbound sphere");
                        for(int j=0;j<sent;j++)if(!link.Depart(exits[j],route)){
                            var rebound=exits[j];rebound.vx*=-.07f;
                            snow_enter(scene,ref rebound);
                        }
                    }
                }
                lock(sync){if(stopped)break;}
                if(snow_pixels(scene,pixels,width,height)!=1)throw new InvalidOperationException("volume image");
                var snapshot=count==0?EmptyBodies:new Sphere[count];Array.Copy(faces,snapshot,count);
                lock(sync){
                    if(stopped)break;
                    var swap=buffer;buffer=pixels;pixels=swap;
                    bodies=snapshot;info=stats;ready=true;
                }
                var notify=OnFrame;
                if(notify!=null)notify(this);
            }
        }catch(Exception e){lock(sync){Error=e.Message;stopped=true;}}
        finally{if(scene!=IntPtr.Zero)snow_destroy(scene);signal.Dispose();}
    }
    static readonly Sphere[] EmptyBodies=new Sphere[0];
    static void CarryFling(ref Frame current,Frame older){
        if(current.shakeKey==0){current.shakeKey=older.shakeKey;current.shakeSpeed=older.shakeSpeed;}
    }
    public bool Update(Frame f,Ledge[] strips){
        lock(sync){
            if(stopped)return false;
            if(waiting){
                if(input.spacing!=f.spacing||input.depth!=f.depth||input.mode!=f.mode||(f.reset&1)!=0)motion.Clear();
                else if(f.mode!=1&&(input.reset&3)==0&&(input.x!=f.x||input.y!=f.y||input.grab!=f.grab||
                                    input.dragX!=f.dragX||input.dragY!=f.dragY)){
                    if(motion.Count>=MaxStroke-1){
                        if(motion[1].jolt!=0&&input.jolt==0)input.jolt=motion[1].jolt;
                        CarryFling(ref input,motion[1]);
                        motion.RemoveAt(1);
                    }
                    motion.Add(input);
                }else{
                    if(f.jolt==0)f.jolt=input.jolt;
                    CarryFling(ref f,input);
                    f.dt=Math.Min(f.fast!=0?.03f:.06f,f.dt+input.dt);
                }
                if((f.reset&1)==0)f.reset|=input.reset;
            }
            input=f;pending=strips;waiting=true;signal.Set();
        }
        return Receive();
    }
    public bool Receive(){
        lock(sync){
            if(!ready)return false;
            ready=false;Last=info;Balls=bodies;
            var swap=display;display=buffer;buffer=swap;
        }
        // The UI alone owns this third buffer. Never hold the queue lock
        // across a WPF upload, which may wait for the compositor.
        Image.WritePixels(new Int32Rect(0,0,width,height),display,width*4,0);
        produced++;long now=clock.ElapsedMilliseconds;
        if(now-rateStart>=1000){FrameRate=(int)Math.Round(1000.0*produced/(now-rateStart));produced=0;rateStart=now;}
        return true;
    }
    public void Dispose(){
        lock(sync){if(stopped)return;stopped=true;signal.Set();}
    }
    internal static void Verify(){
        Check();
        var o=new Tuning();
        var quick=Settings(o);
        if(quick.fast!=1||quick.spacing!=7||quick.depth!=36||quick.loops!=2)throw new Exception("smooth defaults");
        o.Set("smooth3",0);var f=Settings(o);
        if(f.fast!=0||f.spacing!=5||f.depth!=54||f.loops!=3)throw new Exception("quality restoration");
        var rails=new[]{new Ledge{x0=56,x1=362,y=205,z1=f.depth,baseX=56,span=306,key=31}};
        var flares=new Sphere[48];Stats info=new Stats();
        IntPtr cache=snow_create(416,280,f.depth,f.spacing);
        if(cache==IntPtr.Zero)throw new Exception("volume creation");
        try{
            f.dt=.04f;
            for(int i=0;i<135;i++)if(snow_run(cache,ref f,rails,1,flares,48,out info)<0)throw new Exception("solver");
            var raster=new int[416*280];int over=0,under=0;
            if(snow_pixels(cache,raster,416,280)==0)throw new Exception("render");
            for(int i=0;i<raster.Length;i++)if(raster[i]!=0){
                if(i/416>=180&&i/416<=207)over++;else if(i/416>=250)under++;
            }
            if(info.live<100||over<100||under<100||info.zmax-info.zmin<f.depth*.65)throw new Exception("spatial readback");
            Console.WriteLine("PASS 3D native ABI, {0} grains, depth span {1:F1}, rendered ledge and ground {2}/{3}",info.live,info.zmax-info.zmin,over,under);
        }finally{snow_destroy(cache);}
        using(var worker=new Volume3(416,280,416,280)){
            int k=0;while(k++<800&&worker.Last.steps<4){
                worker.Update(f,rails);Thread.Sleep(4);
                if(worker.Error!=null)throw new Exception(worker.Error);
            }
            if(worker.Last.steps<4)throw new Exception("background solver");
        }
        Console.WriteLine("PASS independent worker and WPF frame transfer");
    }
}
partial class Drift {
    Volume3 fluid;
    bool enableDesktop;
    int spatialKey;
    readonly Dictionary<Shelf,int> ids3=new Dictionary<Shelf,int>();
    readonly List<Shelf> old3=new List<Shelf>();
    readonly List<Volume3.Ledge> strips3=new List<Volume3.Ledge>();
    readonly HashSet<Shelf> used3=new HashSet<Shelf>();
    float drag3X,drag3Y;
    int lastLeft,lastRight;
    double tailLeft,tailRight,lastTick;
    double WeatherInterval(){
        // Run weather on simulation time even if dense fluid frames take
        // longer to compute than a desktop refresh.
        double now=fluid.Last.time;
        double dt=Math.Max(0,now-lastTick);lastTick=now;return dt;
    }
    public bool InVolume {get{return fluid!=null;}}
    public string VolumeLabel {
        get{
            if(fluid==null)return volumeError?"3D 模組載入失敗，使用二維模式":"二維模式";
            var s=fluid.Last;return string.Format("{0}   {1} FPS   雪 {2:N0}   水 {3:N0}   球 {4}",
                fluid.Reduced?"流暢":"自訂",fluid.FrameRate,s.snow,s.water,s.balls);
        }
    }
    bool volumeError;
    // Advance an isolated desktop through the real frame queue. No pointer
    // events are sent to the operating system by this test.
    static void TestVolumeFrame(Drift desk,double x,double y){
        desk.Step(.04,x,y);
        var timeout=System.Diagnostics.Stopwatch.StartNew();
        while(!desk.fluid.Receive()){
            if(desk.fluid.Error!=null||timeout.ElapsedMilliseconds>4000)
                throw new Exception("3D desktop frame: "+desk.fluid.Error);
            Thread.Sleep(1);
        }
    }
    static void VerifyDesktop(){
        VerifyDesktop(false);VerifyDesktop(true);
    }
    static void VerifyDesktop(bool fast){
        var config=new Tuning();
        config.Set("smooth3",fast?1:0);
        if(config.Is("volume"))throw new Exception("unexpected 3D default");
        config.Set("volume",1);
        var desk=new Drift(640,404,config){Automatic=false};
        try{
            desk.Track(new Rect(90,270,460,93));
            desk.Windows(new List<Pane>{new Pane{id=(IntPtr)18,bounds=new Rect(75,126,485,100)}});
            for(int i=0;i<120;i++)TestVolumeFrame(desk,-100,-100);
            if(desk.fluid==null||desk.fluid.Reduced!=fast||desk.fluid.Last.live<150||desk.fluid.Last.zmax-desk.fluid.Last.zmin<(fast?23:29))
                throw new Exception("desktop particles");
            for(int i=0;i<25;i++)TestVolumeFrame(desk,130+10*i,122);
            if(desk.fluid.Balls.Length!=1||desk.fluid.Balls[0].x<320||desk.fluid.Balls[0].y>126)
                throw new Exception("3D desktop swipe");
            var q=desk.fluid.Balls[0];var center=new Point(q.x,q.y);
            var hit=desk.Hit(center);
            if(hit==null||hit.spatial!=q.key)throw new Exception("3D hit test");
            desk.Grab(hit,center);
            for(int i=0;i<14;i++){
                var p=new Point(q.x-9*i,q.y);desk.Drag(p,.04);TestVolumeFrame(desk,p.X,p.Y);
            }
            var reversed=desk.fluid.Balls[0];
            desk.Release();TestVolumeFrame(desk,-100,-100);
            if(reversed.x>q.x-80||reversed.vx>=-60||desk.fluid.Balls[0].x>=reversed.x)
                throw new Exception("3D desktop drag and release");
            Console.WriteLine("PASS 3D desktop swipe, hit, reverse and coast, x={0:F1} -> {1:F1} -> {2:F1}",
                              q.x,reversed.x,desk.fluid.Balls[0].x);
            var previous=desk.fluid;
            config.Set("volume",0);desk.Configure();desk.Step(.04,42,40);
            if(desk.InVolume||!previous.WaitStopped(4000))throw new Exception("2D toggle");
            config.Set("volume",1);desk.Configure();desk.Step(.04,42,40);
            if(!desk.InVolume||desk.fluid==previous)throw new Exception("3D toggle");
            previous=desk.fluid;config.Set("volume",0);desk.Configure();
            if(!previous.WaitStopped(4000))throw new Exception("3D restart shutdown");
            Console.WriteLine("PASS desktop input, window and floor feed, 3D/2D switch, restart and worker shutdown");
        }finally{desk.CloseVolume();}
    }
    public void CloseVolume(){
        if(fluid==null)return;
        held=null;fluid.OnFrame=null;fluid.Dispose();fluid=null;ids3.Clear();lastLeft=lastRight=0;
        tailLeft=tailRight=lastTick=0;
    }
    void SelectSolver(){
        if(!enableDesktop)return;
        if(!options.Is("volume")){CloseVolume();volumeError=false;return;}
        if(fluid!=null&&fluid.Reduced!=options.Is("smooth3"))CloseVolume();
        if(fluid!=null||volumeError)return;
        if(held!=null)Release();
        fluid=new Volume3(w,h,(int)Math.Ceiling(w),(int)Math.Ceiling(h),link,options.Is("smooth3"));
        fluid.OnFrame=PresentWhenReady;
    }
    void Strip3(Shelf surface,float depth){
        used3.Add(surface);int key;
        if(!ids3.TryGetValue(surface,out key))ids3.Add(surface,key=++spatialKey);
        var line=new Volume3.Ledge{baseX=(float)surface.x,span=(float)surface.w,
            y=(float)surface.y,z0=0,z1=depth,key=key};
        if(surface.pieces==null){
            line.x0=line.baseX;line.x1=line.x0+line.span;strips3.Add(line);
        }else foreach(var strip in surface.pieces){
            line.x0=(float)strip.Left;line.x1=(float)strip.Right;
            if(line.x1>line.x0)strips3.Add(line);
        }
    }
    Orb Hit3(Point p){
        if(fluid==null)return null;
        Orb top=null;double z=double.NegativeInfinity;
        foreach(var q in fluid.Balls){
            if(q.z>z&&(q.x-p.X)*(q.x-p.X)+(q.y-p.Y)*(q.y-p.Y)<(q.r+2)*(q.r+2)){
                top=new Orb{spatial=q.key,x=q.x,y=q.y,r=q.r,v=q.vx,u=q.vy};z=q.z;
            }
        }
        return top;
    }
    // An uploaded WriteableBitmap already held by WPF updates in place.
    // Prompt presentation avoids an extra timer tick after every solve.
    volatile bool presentLive;
    int presentQueued;
    void PresentWhenReady(Volume3 from){
        if(!presentLive||Dispatcher.HasShutdownStarted||Interlocked.Exchange(ref presentQueued,1)!=0)return;
        Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate{
            Interlocked.Exchange(ref presentQueued,0);
            if(fluid==from&&IsVisible&&from.Receive())RefreshGrab();
        }));
    }
    void RefreshGrab(){
        if(held==null)return;
        foreach(var q in fluid.Balls)if(q.key==held.spatial){
            held.x=q.x;held.y=q.y;held.r=q.r;return;
        }
        held=null;
    }
    void VolumeStep(double dt,double mx,double my){
        if(fluid.Error!=null){CloseVolume();volumeError=true;return;}
        Volume3.Frame f=Volume3.Settings(options);
        motion.Apply(ref f);motion.jolt=0;
        f.dt=(float)dt;f.x=(float)mx;f.y=(float)my;f.sun=(float)sun;f.sx=(float)SunX;f.sy=(float)SunY;
        f.lowSun=sun>0?(float)solar.grazing:0;
        if(sunAge<dayLength)f.settle=0;
        f.storm=(float)gust;f.axis=(float)Axis(h);f.width=(float)stormRadius;
        f.grab=held==null?0:held.spatial;f.dragX=drag3X;f.dragY=drag3Y;
        strips3.Clear();used3.Clear();old3.Clear();
        foreach(var s in edges)Strip3(s,f.depth);
        if(visible)Strip3(rim,f.depth);
        if(flung!=null){
            if(ids3.TryGetValue(flung,out f.shakeKey))f.shakeSpeed=(float)flungSpeed;
            flung=null;
        }
        foreach(var s in ids3.Keys)if(!used3.Contains(s))old3.Add(s);
        foreach(var s in old3)ids3.Remove(s);
        if(fluid.Update(f,strips3.ToArray()))RefreshGrab();
        var m=fluid.Last;
        tailLeft=Math.Max(0,tailLeft-dt);tailRight=Math.Max(0,tailRight-dt);
        if(allowWater&&m.west>lastLeft)tailLeft=.2;
        if(allowWater&&m.east>lastRight)tailRight=.2;
        lastLeft=m.west;lastRight=m.east;
    }
    void Render3(DrawingContext context){
        context.DrawImage(fluid.Image,new Rect(0,0,w,h));
        if(panelMask!=null)context.Pop();
        if(OutletHeight<=0)return;
        context.Pop();
        if(!allowWater)return;
        for(int i=0;i<2;i++){
            double t=i==0?tailLeft:tailRight;
            if(t<=0)continue;
            context.PushOpacity(t*5*options.Scale("alpha"));
            context.DrawRectangle(liquidInk,null,new Rect(i==0?0:w-3,h,3,OutletHeight));context.Pop();
        }
    }
}

sealed class VolumeLab : Window {
    static Brush ColorOf(string code){var b=(Brush)new BrushConverter().ConvertFromInvariantString(code);b.Freeze();return b;}
    readonly C.TextBlock title=new C.TextBlock{FontSize=19,FontWeight=FontWeights.SemiBold,Foreground=ColorOf("#EDFAFF"),VerticalAlignment=VerticalAlignment.Center};
    readonly C.TextBlock status=new C.TextBlock{FontSize=13,Foreground=ColorOf("#A4C2DA"),VerticalAlignment=VerticalAlignment.Center};
    readonly DispatcherTimer tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(28)};
    readonly Volume3 sim;
    readonly Tuning tuning;
    readonly C.Image stage=new C.Image{Stretch=Stretch.Uniform,Cursor=System.Windows.Input.Cursors.SizeAll};
    readonly C.DockPanel root=new C.DockPanel();
    readonly C.StackPanel actions=new C.StackPanel{Orientation=C.Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    C.Button Button(string caption,Action action){
        var b=new C.Button{Content=caption,Padding=new Thickness(12,6,12,6),Background=ColorOf("#183945"),
            Foreground=ColorOf("#ADF6F2"),BorderThickness=new Thickness(0),Margin=new Thickness(7,0,0,0),FontSize=13,
            Cursor=System.Windows.Input.Cursors.Hand,FontFamily=FontFamily};
        AutomationProperties.SetName(b,caption);
        b.Click+=delegate{action();};actions.Children.Add(b);return b;
    }
    double yaw=-.32,pitch=.58;
    bool paused,manual,heat,dirty=true;
    int instruction=0;
    Point last;
    const double PracticePitch=.22;
    bool practice;
    readonly Action switchScene;
    int practiceGrab;
    Point hand=new Point(-999,-999);
    Vector offset;
    // The practice camera faces the X axis without yaw. Undo the uniform
    // letterbox and the native projection onto the centre of the snow bed.
    static Point PracticePoint(Point p,double width,double height){
        double scale=.92*Math.Min(width,height*1008/567)/372;
        if(scale<=0)return new Point(-999,-999);
        double x=186+(p.X-width*.5)/scale;
        double y=198*.74+(p.Y-height*.5)/(scale*Math.Cos(PracticePitch));
        return new Point(x,y>198&&y<208?198:y);
    }
    void PickPractice(){
        double nearest=double.NegativeInfinity;
        foreach(var q in sim.Balls){
            var position=new Point(q.x,q.y+(q.z-27)*Math.Tan(PracticePitch));
            if(q.z<=nearest||(position-hand).Length>q.r+2)continue;
            practiceGrab=q.key;nearest=q.z;offset=new Point(q.x,q.y)-hand;
        }
    }
    void PracticeInput(ref Volume3.Frame frame){
        frame.depth=54;frame.mode=2;frame.turn=0;frame.pitch=(float)PracticePitch;
        if(paused)return;
        frame.x=(float)hand.X;frame.y=(float)hand.Y;
        frame.grab=practiceGrab;
        frame.dragX=(float)Math.Max(0,Math.Min(372,hand.X+offset.X));
        frame.dragY=(float)Math.Max(0,Math.Min(198,hand.Y+offset.Y));
    }
    C.Button heatButton;
    MotionFrame motion=MotionFrame.Level;
    public void Motion(MotionFrame m){
        if(paused||WindowState==WindowState.Minimized)m.jolt=0;
        else if(m.jolt==0)m.jolt=motion.jolt;
        motion=m;
    }
    int lastWeather=-1;
    void Update(){
        if(WindowState==WindowState.Minimized)return;
        int enabled=tuning["sun"]+2*tuning["water"];
        if(enabled!=lastWeather){
            lastWeather=enabled;dirty=true;
            heatButton.IsEnabled=tuning.Is("sun");
            heatButton.Opacity=heatButton.IsEnabled?1:.44;
            if(!heatButton.IsEnabled)heat=false;
        }
        var state=sim.Last;
        if(!manual){yaw=.54*Math.Sin(.55*state.time-.66);pitch=.53+.2*Math.Sin(.69*state.time-.5);}
        var frame=Volume3.Settings(tuning);
        if(tuning.Is("motion"))motion.Apply(ref frame);
        motion.jolt=0;
        frame.reset=instruction|(heat?4:0);frame.turn=(float)yaw;frame.pitch=(float)pitch;
        frame.dt=paused?0:.03f;frame.depth=116;frame.mode=1;frame.alpha=Math.Max(.35f,frame.alpha);
        if(practice)PracticeInput(ref frame);
        if(!paused||dirty||instruction!=0||sim.Last.steps<1){
            dirty=false;instruction=0;
            sim.Update(frame,new Volume3.Ledge[0]);
        }else sim.Receive();
        if(sim.Error!=null){title.Text="無法開啟三維模擬";status.Text=sim.Error;tick.Stop();return;}
        state=sim.Last;
        string phase=state.time<2.1?"撞擊與堆積":state.time<4.4?"水流分岔":state.time<9.5?"日照融雪":"兩端排水";
        if(!tuning.Is("water"))phase=state.time>=4.4&&tuning.Is("sun")?"日照融雪":"雪粒碰撞";
        if(!tuning.Is("sun")&&phase=="日照融雪")phase="雪與水";
        if(practice)phase="試滾雪球";
        if(heat)phase=tuning.Is("water")?"加熱與排水":"加熱融雪";
        title.Text=string.Format("{0}     {1:F2} s",phase,state.time);
        status.Text=string.Format("雪粒  {0:N0}      水粒  {1:N0}      球內  {2:N0}      已排出  {3:N0}",state.snow,state.water,state.packed,state.west+state.east);
        if(!practice&&state.time>14&&state.live==0&&!paused){instruction=1;heat=false;}
    }
    public VolumeLab(Tuning values){
        tuning=values;
        sim=new Volume3(372,198,1008,567,null,values.Is("smooth3"));
        Title="Snowfall  ·  3D 試驗場";Background=ColorOf("#0D1929");
        FontFamily=new FontFamily("Microsoft JhengHei UI, Microsoft JhengHei, Segoe UI");
        Width=Math.Min(1010,SystemParameters.WorkArea.Width-24);
        Height=Math.Min(700,SystemParameters.WorkArea.Height-22);MinWidth=Math.Min(765,Width);MinHeight=430;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var header=new C.DockPanel{Margin=new Thickness(22,0,22,0),Height=62};
        header.Children.Add(title);status.HorizontalAlignment=HorizontalAlignment.Right;header.Children.Add(status);
        C.DockPanel.SetDock(header,C.Dock.Top);root.Children.Add(header);
        root.Background=Background;
        var bar=new C.DockPanel{Margin=new Thickness(22,0,21,0),Height=65};
        C.DockPanel.SetDock(actions,C.Dock.Right);bar.Children.Add(actions);
        C.Button pause=null,mode=null,rotate=null;
        var hint=new C.TextBlock{Text="拖曳畫面可從不同角度觀察",FontSize=13,Foreground=ColorOf("#96B3CE"),
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        Action restart=delegate{
            heat=false;instruction=1;paused=false;practiceGrab=0;hand=new Point(-999,-999);
            pause.Content="暫停";AutomationProperties.SetName(pause,"暫停");
        };
        switchScene=delegate{
            practice=!practice;restart();
            mode.Content=practice?"回到水槽":"試滾雪球";
            AutomationProperties.SetName(mode,(string)mode.Content);
            hint.Text=practice?"滑過雪面滾球，按住左鍵可拾起或拋出":"拖曳畫面可從不同角度觀察";
            rotate.Visibility=practice?Visibility.Collapsed:Visibility.Visible;
            stage.Cursor=practice?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.SizeAll;
        };
        mode=Button("試滾雪球",switchScene);
        pause=Button("暫停",delegate{paused=!paused;pause.Content=paused?"繼續":"暫停";AutomationProperties.SetName(pause,(string)pause.Content);});
        Button("投雪球",delegate{instruction|=2;dirty=true;});
        heatButton=Button("加速融雪",delegate{heat=true;dirty=true;});
        rotate=Button("自動視角",delegate{manual=false;dirty=true;});
        Button("重新開始",restart);
        bar.Children.Add(hint);
        C.DockPanel.SetDock(bar,C.Dock.Bottom);root.Children.Add(bar);stage.Source=sim.Image;
        stage.MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
            if(practice){
                if(paused)return;
                hand=PracticePoint(e.GetPosition(stage),stage.ActualWidth,stage.ActualHeight);
                if(stage.CaptureMouse())PickPractice();
                return;
            }
            manual=true;last=e.GetPosition(stage);stage.CaptureMouse();
        };
        stage.MouseMove+=delegate(object sender,System.Windows.Input.MouseEventArgs e){
            if(practice){hand=PracticePoint(e.GetPosition(stage),stage.ActualWidth,stage.ActualHeight);return;}
            if(!stage.IsMouseCaptured)return;
            var point=e.GetPosition(stage);yaw+=(point.X-last.X)*.008;
            pitch=Math.Max(.19,Math.Min(1.34,pitch+(point.Y-last.Y)*.006));
            last=point;dirty=true;
        };
        stage.MouseLeave+=delegate{if(!stage.IsMouseCaptured)hand=new Point(-999,-999);};
        stage.LostMouseCapture+=delegate{practiceGrab=0;hand=new Point(-999,-999);};
        stage.MouseLeftButtonUp+=delegate{stage.ReleaseMouseCapture();};
        root.Children.Add(stage);Content=root;tick.Tick+=delegate{Update();};
        Loaded+=delegate{tick.Start();};Closed+=delegate{tick.Stop();sim.Dispose();};
    }
    void Photograph(string file){
        root.Measure(new Size(980,610));root.Arrange(new Rect(0,0,980,610));root.UpdateLayout();
        var image=new RenderTargetBitmap(980,610,96,96,PixelFormats.Pbgra32);
        image.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var stream=File.Create(file))png.Save(stream);
    }
    internal static void Verify(){
        var lab=new VolumeLab(new Tuning());
        try{
            for(int i=0;i<800&&lab.sim.Last.steps<3;i++){
                lab.Update();Thread.Sleep(8);
            }
            if(lab.sim.Error!=null||lab.sim.Last.live<3000)throw new Exception("3D inspection window");
            lab.paused=true;lab.manual=true;lab.pitch=.7;lab.yaw=.39;lab.dirty=true;lab.Update();
            lab.Photograph("lab13.png");
            Console.WriteLine("PASS 3D inspection window, counts and WPF render");
            lab.switchScene();
            for(int i=0;i<800;i++){
                lab.Update();Thread.Sleep(6);
                if(lab.sim.Last.water==0&&lab.sim.Last.steps>=20)break;
            }
            if(lab.sim.Last.water!=0||lab.sim.Last.snow<500||lab.sim.Balls.Length!=1)
                throw new Exception("practice scene");
            var ball=lab.sim.Balls[0];
            lab.hand=PracticePoint(new Point(504+(ball.x-186)*.92*1008/372,
                283.5+(ball.y-198*.74)*Math.Cos(PracticePitch)*.92*1008/372),1008,567);
            lab.PickPractice();
            if(lab.practiceGrab!=ball.key)throw new Exception("practice projection");
            lab.practiceGrab=0;lab.Photograph("practice.png");
            lab.switchScene();
            if(lab.practice||lab.instruction!=1)throw new Exception("tank restart");
            Console.WriteLine("PASS 3D practice scene, projected pickup and return to tank");
        }finally{lab.Close();}
        if(!lab.sim.WaitStopped(4000))throw new Exception("3D lab worker shutdown");
        Console.WriteLine("PASS 3D lab worker shutdown");
    }
}
