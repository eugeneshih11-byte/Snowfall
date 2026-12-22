using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Media;
using System.Windows.Automation;
using C=System.Windows.Controls;

sealed partial class WeatherDesk {
    readonly SnowLink link;
    C.Button reset,localPicker,startLink,copyLink,trial,leftRole,rightRole,applyPeer;
    C.TextBox codeField,peerField;
    C.TextBlock instructions,notice,counts,codeLabel;
    readonly C.TextBlock lastShot=Text("",13,"#85E7D9",true);
    C.Border shotCard;
    C.DockPanel peerRow;
    readonly C.TextBlock linkStatus=Text("●   未連線",13,"#A1B9D1",true);
    C.StackPanel linkPanel;
    LinkAddress local;
    int role=1;
    bool wasPaired,linkPaused,editingPeer,extractedAddress;
    const string RightInstructions="右機選「本機在右邊」，貼上左機的完整配對碼，再按「加入配對」。";
    DateTime lastTrial=DateTime.MinValue;

    static C.Button RoleButton(string label,string subtitle){
        var b=Button(label);b.Height=65;b.HorizontalContentAlignment=HorizontalAlignment.Left;
        var face=Row();
        face.Children.Add(NavSymbol("M1 2 H19 V14 H1 Z M10 14 V18 M6 18 H14", "#88E9DF",23));
        var words=new C.StackPanel{Margin=new Thickness(12,0,0,0)};
        words.Children.Add(Text(label,14,"#EBF7FF",true));
        var small=Text(subtitle,11,"#ABBDD3",false);small.Margin=new Thickness(0,2,0,0);
        words.Children.Add(small);face.Children.Add(words);b.Content=face;return b;
    }
    static C.TextBox LinkInput(string name,int max){
        var box=new C.TextBox{FontFamily=new FontFamily("Consolas"),FontSize=13,
            BorderBrush=Ink("#314C65"),BorderThickness=new Thickness(1),Background=Ink("#0B1624"),
            Foreground=Ink("#D7F8F4"),CaretBrush=Ink("#7CE3DB"),MaxLength=max,Padding=new Thickness(9,0,9,0),
            Height=36,VerticalContentAlignment=VerticalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            IsUndoEnabled=false,AllowDrop=false};
        AutomationProperties.SetName(box,name);return box;
    }
    static void LabelButton(C.Button button,string caption){
        button.Content=caption;AutomationProperties.SetName(button,caption);
    }
    C.DockPanel Field(string name,UIElement field,C.Button extra,out C.TextBlock label){
        var row=new C.DockPanel{Margin=new Thickness(0,0,0,11)};
        label=Text(name,13,"#B2C8DC",true);label.Width=90;DockIn(row,label,C.Dock.Left);
        if(extra!=null){
            extra.Margin=new Thickness(9,0,0,0);extra.Height=36;DockIn(row,extra,C.Dock.Right);
        }
        row.Children.Add(field);linkPanel.Children.Add(row);return row;
    }
    void ChooseNetwork(){
        if(link==null||link.Running)return;
        var menu=new C.ContextMenu();
        foreach(var item in SnowLink.Addresses()){
            var addr=item;
            var entry=new C.MenuItem{Header=addr.ToString()};
            entry.Click+=delegate{local=addr;NetworkCaption();};
            menu.Items.Add(entry);
        }
        if(menu.Items.Count==0){local=null;NetworkCaption();Alert("目前沒有可用的區網位址，請先連上 Wi-Fi 或有線網路。");return;}
        menu.PlacementTarget=localPicker;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen=true;
    }
    void NetworkCaption(){
        string label=local==null?"未找到區網，按此重新搜尋":local.ToString();
        var bar=new C.DockPanel();var arrow=Text("⌄",15,"#86D6DC",true);
        DockIn(bar,arrow,C.Dock.Right);
        bar.Children.Add(Text(label,13,"#DFEDFA",false));localPicker.Content=bar;
        NameControl(localPicker,"本機網路",label);
    }
    void BuildLink(){
        linkPanel=new C.StackPanel{Margin=new Thickness(0,16,0,0)};
        var cards=new C.Grid();
        cards.ColumnDefinitions.Add(new C.ColumnDefinition());
        cards.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new GridLength(40)});
        cards.ColumnDefinitions.Add(new C.ColumnDefinition());
        leftRole=RoleButton("本機在左邊","往右丟出  ·  建立配對");
        rightRole=RoleButton("本機在右邊","往左丟回  ·  加入配對");
        leftRole.Click+=delegate{SetRole(1);};rightRole.Click+=delegate{SetRole(-1);};
        var arrows=NavSymbol("M1 7 H19 L15 3 M19 13 H1 L5 17","#83D5D4",21);
        C.Grid.SetColumn(arrows,1);C.Grid.SetColumn(rightRole,2);
        cards.Children.Add(leftRole);cards.Children.Add(arrows);cards.Children.Add(rightRole);linkPanel.Children.Add(cards);
        instructions=Text("",12,"#A7BFD5",false);instructions.TextWrapping=TextWrapping.Wrap;
        instructions.Margin=new Thickness(0,12,0,16);linkPanel.Children.Add(instructions);
        localPicker=Button("本機網路");localPicker.Height=36;
        localPicker.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        localPicker.Click+=delegate{ChooseNetwork();};
        C.TextBlock networkLabel,peerLabel;
        Field("本機網路",localPicker,null,out networkLabel);
        codeField=LinkInput("配對碼",80);copyLink=Button("複製");
        codeField.GotKeyboardFocus+=delegate{if(codeField.IsReadOnly)codeField.SelectAll();};
        copyLink.Click+=delegate{
            if(link==null||link.Invitation==null)return;
            try{Clipboard.SetText(link.Invitation);Info("已複製配對碼，請只交給另一台電腦。");}
            catch(System.Runtime.InteropServices.ExternalException){codeField.SelectAll();Alert("無法複製，可直接選取配對碼。");}
        };
        Field("左機配對碼",codeField,copyLink,out codeLabel);
        peerField=LinkInput("右機 IP，可選填",96);
        peerField.ToolTip="可留空。若一直等待，可填右機的 IPv4。貼上整組資料時只會取用斜線前的 IP。";
        peerField.GotKeyboardFocus+=delegate{peerField.SelectAll();};
        peerField.TextChanged+=delegate(object sender,C.TextChangedEventArgs args){
            if(editingPeer)return;
            extractedAddress=false;
            if(peerField.Text.IndexOf('/')<0)return;
            // Keep the slash during manual entry so later characters never
            // attach to the end of the IP. Process pastes immediately.
            foreach(var change in args.Changes)if(change.AddedLength>1){
                try{ExtractPeerIP();}catch(ArgumentException ex){Alert(ex.Message);}
                break;
            }
        };
        applyPeer=Button("指定右機");applyPeer.Click+=delegate{RunLinkAction(true);};
        peerRow=Field("右機 IP（選填）",peerField,applyPeer,out peerLabel);
        peerLabel.FontSize=12;
        var strip=new C.DockPanel{Margin=new Thickness(0,6,0,8)};
        startLink=Button("建立配對");startLink.Height=38;startLink.MinWidth=108;
        startLink.Click+=delegate{RunLinkAction(false);};
        trial=Button("試丟一球");trial.Height=38;trial.Margin=new Thickness(10,0,0,0);
        trial.Click+=delegate{
            if(link==null||link.Route==0||DateTime.UtcNow<lastTrial.AddMilliseconds(650))return;
            lastTrial=DateTime.UtcNow;action("trial");
        };
        DockIn(strip,trial,C.Dock.Right);DockIn(strip,startLink,C.Dock.Right);
        counts=Text("",12,"#A6EDE3",false);strip.Children.Add(counts);linkPanel.Children.Add(strip);
        notice=Text("",12,"#99B2CB",false);notice.TextWrapping=TextWrapping.Wrap;
        notice.Margin=new Thickness(0,3,0,0);linkPanel.Children.Add(notice);
        shotCard=new C.Border{CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10,14,10),
            Margin=new Thickness(0,16,0,0),Background=Ink("#112F3C"),Child=lastShot};
        linkPanel.Children.Add(shotCard);
        // Reproducible documentation image with a reserved example address.
        if(link==null||link.Running&&IPAddress.IsLoopback(link.BoundAddress)){
            local=new LinkAddress{IP=IPAddress.Parse("192.0.2.12"),Label="Wi-Fi  ·  範例"};
            if(link!=null)role=link.Side;
        }
        else{
            var list=SnowLink.Addresses();
            if(list.Count>0)local=list[0];
            if(link.Running){
                role=link.Side;
                foreach(var n in list)if(n.IP.Equals(link.BoundAddress))local=n;
            }
        }
        NetworkCaption();SetRole(role);
    }
    void ShowLink(){
        if(linkPanel==null)BuildLink();
        rows.Children.Add(linkPanel);
        RefreshLink(linkPaused);
    }
    void SetRole(int s){
        if(link!=null&&link.Running&&s!=link.Side){
            if(link.Paired)return;
            link.Dispose();
        }
        role=s;
        codeField.Clear();peerField.Clear();
        LinkForm();
    }
    void LinkForm(){
        bool running=link!=null&&link.Running,paired=running&&link.Paired,left=role==1;
        wasPaired=paired;
        leftRole.Background=Ink(left?"#18505A":"#192B41");rightRole.Background=Ink(left?"#192B41":"#18505A");
        leftRole.IsEnabled=!running||(!paired&&!left);
        rightRole.IsEnabled=!running||(!paired&&left);
        localPicker.IsEnabled=!running;
        localPicker.Opacity=running?.74:1;
        instructions.Text=paired?(left?"從右邊丟出去，對方會從左邊接到球。":"從左邊丟回去，對方會從右邊接到球。"):
            running&&left?RightInstructions:
            running?"等待左機回應。若選錯位置，可直接點上方另一邊重新配對。":
            left?"兩台連上同一個區網。建立配對後，把完整配對碼交給右邊的電腦。":
                 "左機先建立配對。在下方貼上或輸入整組配對碼，包含 IP 與斜線。";
        codeField.IsReadOnly=left||running;
        codeLabel.Text=paired?"對方 IP":"左機配對碼";
        if(paired)codeField.Text=link.Peer;
        else if(running)codeField.Text=link.Invitation;
        else if(left)codeField.Text="按「建立配對」取得連線資訊";
        copyLink.Visibility=left&&running&&!paired?Visibility.Visible:Visibility.Collapsed;
        peerRow.Visibility=left&&running&&!paired?Visibility.Visible:Visibility.Collapsed;
        LabelButton(startLink,running?"中斷連線":left?"建立配對":"加入配對");
        startLink.Background=Ink(running?"#482F3C":"#66DBD3");startLink.Foreground=Ink(running?"#FFD4D7":"#0B2734");
        Info(paired?"可先試丟一球。按住飛來的雪球，往回甩再放手就能回傳。":
             running?(left?"右機 IP 可留空。若兩台都建立了配對，請在右機改選「本機在右邊」。":"若一直等不到回應，請把上方本機 IP 填到左機的「右機 IP」。"):
             "只在配對期間使用 UDP 48762。關閉面板會保留連線，結束程式後配對碼失效。");
        RefreshLink(linkPaused);
    }
    void Alert(string msg){notice.Foreground=Ink("#FFBD9A");notice.Text=msg;}
    void Info(string msg){notice.Foreground=Ink("#A9C3D9");notice.Text=msg;}
    void ExtractPeerIP(){
        if(peerField.Text.IndexOf('/')<0)return;
        IPAddress address=SnowLink.PeerAddress(peerField.Text);
        editingPeer=true;
        try{
            peerField.Text=address.ToString();peerField.CaretIndex=peerField.Text.Length;
            extractedAddress=true;
            Info("已取出右機 IP，配對碼維持不變。兩台只需共用左機的配對碼。");
        }finally{editingPeer=false;}
    }
    void RunLinkAction(bool aim){
        if(link==null)return;
        try{
            if(aim){
                ExtractPeerIP();
                link.AimAt(peerField.Text);
                Info(extractedAddress?"已指定右機。兩台共用左機配對碼，請勿在右機另建配對。":
                    "已指定右機，請確認右機輸入的是這台的完整配對碼。");return;
            }
            if(link.Running){link.Dispose();SetRole(role);return;}
            if(local==null){Alert("請先選擇本機網路。");return;}
            if(role==1)link.Create(local.IP,"");else link.Join(local.IP,codeField.Text);
            LinkForm();
        }catch(ArgumentException ex){Alert(ex.Message);}
        catch(SocketException ex){
            Alert(ex.SocketErrorCode==SocketError.AddressAlreadyInUse?
                  "UDP 48762 已被占用，請先結束重複執行的程式。":"無法使用選取的網路，請重新選擇本機 IP。");
        }
    }
    public void RefreshLink(bool paused){
        linkPaused=paused;
        if(page!=5||linkPanel==null)return;
        bool running=link!=null&&link.Running,paired=running&&link.Paired;
        if(wasPaired!=paired){LinkForm();return;}
        bool armed=paired&&link.Route!=0&&!paused;
        linkStatus.Text=!running?"●   未連線":!paired?(paused?"●   等待配對 · 雪景暫停":"●   等待配對"):paused?"●   本機已暫停":
            !link.PeerPlaying?"●   對方已暫停":"●   已連線";
        linkStatus.Foreground=Ink(armed?"#79E3CE":running?"#FFD69B":"#94B2CC");
        string numbers=running?String.Format("已送出 {0}    已接收 {1}",link.Sent,link.Received):"";
        if(running&&link.Unconfirmed>0)numbers+="    未確認 "+link.Unconfirmed;
        counts.Text=numbers;
        shotCard.Visibility=paired?Visibility.Visible:Visibility.Collapsed;
        if(paired){
            var f=link.LastFlight;
            lastShot.Text=paused?"配對成功。請按左下角「繼續雪景」恢復收發。":
                !link.PeerPlaying?"請在另一台按「繼續雪景」恢復收發。":
                f.r==0?"試丟後可核對兩端的球徑和速度。":
                String.Format("{0}   {1}     直徑 {2:0.0} px     速度 {3:0.0} px/s     自轉 {4:0.0} rad/s",
                    link.LastInbound?"最近接收":"最近送出",f.vx>0?"→":"←",2*f.r,
                    Math.Sqrt(f.vx*f.vx+f.vy*f.vy+f.vz*f.vz),f.spin);
        }
        trial.IsEnabled=armed&&DateTime.UtcNow>=lastTrial.AddMilliseconds(650);trial.Opacity=trial.IsEnabled?1:.48;
        if(running&&link.Error!=null)Alert(link.Error);
    }
    internal void VerifyLinkLayout(){
        if(linkPanel==null||role!=1||!codeField.IsReadOnly||trial.IsEnabled||reset.Visibility!=Visibility.Collapsed)
            throw new Exception("default position");
        SetRole(-1);
        if(codeField.IsReadOnly||peerRow.Visibility!=Visibility.Collapsed||trial.IsEnabled)
            throw new Exception("right join controls");
        Snapshot(5,"join14.png");SelectPage(0);SelectPage(5);
        if(role!=-1||codeField.IsReadOnly)throw new Exception("join page focus");
        Console.WriteLine("PASS control center left/right forms, disabled trial before pairing and navigation");
    }
    internal void VerifyPairedPanel(){
        Snapshot(5,"paired14.png");
        if(!trial.IsEnabled||!wasPaired||copyLink.IsVisible||codeField.Text!=link.Peer||
           lastShot.Text.IndexOf("17.2",StringComparison.Ordinal)<0&&lastShot.Text.IndexOf("17,2",StringComparison.Ordinal)<0)
            throw new Exception("paired control center");
        RefreshLink(true);
        if(trial.IsEnabled||!lastShot.Text.Contains("繼續雪景"))throw new Exception("paused pairing hint");
    }
    internal void VerifyWaitingPanel(){
        SelectPage(5);
        string initial=link.Invitation;
        string address="10.23.45.67";
        string invitation=address+"/"+SnowLink.FormatKey(SnowLink.NewKey());
        foreach(var value in new[]{address,invitation,invitation.Substring(0,20),
                                   invitation.Substring(0,20)+address,"  "+invitation+"  "}){
            peerField.Clear();peerField.Text=value;
            if(SnowLink.PeerAddress(value).ToString()!=address||peerField.Text!=address||
               link.Invitation!=initial||!link.Running||link.Paired||!rightRole.IsEnabled)
                throw new Exception("optional IP field");
        }
        foreach(var bad in new[]{"","right/ABC","203.0.113.50/ABC","10.2.3.999","127.0.0.1"}){
            bool refused=false;
            try{SnowLink.PeerAddress(bad);}catch(ArgumentException){refused=true;}
            if(!refused)throw new Exception("invalid peer address");
        }
        peerField.Clear();
        foreach(char c in invitation)peerField.AppendText(c.ToString());
        if(peerField.Text!=invitation)throw new Exception("manual peer entry");
        ExtractPeerIP();
        if(peerField.Text!=address||!extractedAddress)throw new Exception("manual IP extraction");
        // Never put a real invitation into a documentation snapshot.
        codeField.Text="192.0.2.12/XXXX-XXXX-XXXX-XXXX-XXXX";
        peerField.Text="192.0.2.13";
        RefreshLink(true);
        if(!linkStatus.Text.Contains("雪景暫停"))throw new Exception("waiting paused hint");
        RefreshLink(false);Snapshot(5,"waiting14.png");
        SetRole(-1);
        if(link.Running||role!=-1||codeField.IsReadOnly||codeField.Text.Length!=0||peerField.Text.Length!=0)
            throw new Exception("role change while waiting");
        Console.WriteLine("PASS optional peer IP, full and truncated invitations, invalid address rejection, paused hint and role change");
    }
}
