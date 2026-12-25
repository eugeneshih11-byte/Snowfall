using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Controls = System.Windows.Controls;

// Read only the two local layout entries. Never reuse or send a PowerToys
// pairing secret, device identifier, or display name over the network.
internal sealed class ScreenOrder
{
    internal int Seat;
    internal string Here,
        There;

    internal static ScreenOrder Parse(string json, string host)
    {
        var fallback = new ScreenOrder { Here = host, There = UiLanguage.Text("另一台電腦") };
        if (String.IsNullOrEmpty(json) || json.Length > 131072)
            return fallback;
        var matrix = Regex.Match(json, "\"MachineMatrixString\"\\s*:\\s*\\[([^\\]]{1,512})\\]");
        if (
            !matrix.Success
            || !Regex.IsMatch(json, "\"MatrixOneRow\"\\s*:\\s*(?:\\{\\s*\"value\"\\s*:\\s*)?true")
        )
            return fallback;
        var labels = new List<string>();
        foreach (Match m in Regex.Matches(matrix.Groups[1].Value, "\"([^\"]*)\""))
        {
            string label = m.Groups[1].Value.Trim();
            if (label.Length == 0)
                continue;
            if (!Regex.IsMatch(label, "^[\\p{L}\\p{N}_.-]{1,63}$"))
                return fallback;
            labels.Add(label);
        }
        if (
            labels.Count != 2
            || String.Equals(labels[0], labels[1], StringComparison.OrdinalIgnoreCase)
        )
            return fallback;
        for (int i = 0; i < 2; i++)
            if (String.Equals(host, labels[i], StringComparison.OrdinalIgnoreCase))
                return new ScreenOrder
                {
                    Here = labels[i],
                    There = labels[1 - i],
                    Seat = i == 0 ? 1 : -1,
                };
        return fallback;
    }

    internal static ScreenOrder Load()
    {
        string host = Environment.MachineName;
        string file = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "PowerToys",
            "MouseWithoutBorders",
            "settings.json"
        );
        try
        {
            if (File.Exists(file) && new FileInfo(file).Length <= 131072)
                return Parse(File.ReadAllText(file), host);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return Parse("", host);
    }
}

sealed partial class WeatherDesk
{
    readonly SnowLink link;
    Controls.Button reset,
        localPicker,
        startLink,
        copyLink,
        trial,
        leftRole,
        rightRole,
        applyPeer;
    Controls.TextBox codeField,
        peerField;
    Controls.TextBlock instructions,
        notice,
        counts,
        codeLabel;
    readonly Controls.TextBlock lastShot = Text("", 13, "#85E7D9", true);
    Controls.Border shotCard;
    Controls.DockPanel peerRow;
    readonly Controls.TextBlock linkStatus = Text(
        UiLanguage.Text("●   未連線"),
        13,
        "#A1B9D1",
        true
    );
    Controls.StackPanel linkPanel;
    LinkAddress local;
    int role = 1,
        shownSeat;
    ScreenOrder screens;
    Controls.Button swapScreens,
        followLayout;
    Controls.Grid devices;
    Controls.TextBlock layoutNote;
    bool demoLayout;
    bool wasPaired,
        linkPaused,
        editingPeer,
        extractedAddress,
        manualNetwork;
    static string RightInstructions =>
        UiLanguage.Text("右機選「本機在右邊」，貼上左機的完整配對碼，再按「加入配對」。");
    DateTime lastTrial = DateTime.MinValue;

    static void DeviceCaption(Controls.Button b, string label, string subtitle)
    {
        var face = Row();
        face.Children.Add(NavSymbol("M1 2 H19 V14 H1 Z M10 14 V18 M6 18 H14", "#88E9DF", 23));
        var words = new Controls.StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        words.Children.Add(Text(label, 14, "#EBF7FF", true));
        var small = Text(subtitle, 11, "#ABBDD3", false);
        small.Margin = new Thickness(0, 2, 0, 0);
        words.Children.Add(small);
        face.Children.Add(words);
        b.Content = face;
    }

    Controls.Button DeviceCard(int seat)
    {
        var b = Button(seat == 1 ? UiLanguage.Text("本機在左邊") : UiLanguage.Text("本機在右邊"));
        b.Height = 62;
        b.HorizontalContentAlignment = HorizontalAlignment.Left;
        var slide = new TranslateTransform();
        b.RenderTransform = slide;
        bool held = false;
        Point start = new Point();
        b.PreviewMouseLeftButtonDown += delegate(
            object sender,
            System.Windows.Input.MouseButtonEventArgs e
        )
        {
            if (link != null && link.Paired && !link.CanReorder)
                return;
            start = e.GetPosition(devices);
            held = b.CaptureMouse();
            e.Handled = held;
        };
        Action release = delegate
        {
            held = false;
            slide.X = 0;
            b.Opacity = 1;
            Controls.Panel.SetZIndex(b, 0);
        };
        b.LostMouseCapture += delegate
        {
            release();
        };
        b.PreviewMouseMove += delegate(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!held)
                return;
            double dx = e.GetPosition(devices).X - start.X;
            if (Math.Abs(dx) < 4 && slide.X == 0)
                return;
            slide.X = seat * Math.Max(0, Math.Min(seat * dx, devices.ActualWidth - b.ActualWidth));
            b.Opacity = .86;
            Controls.Panel.SetZIndex(b, 5);
        };
        b.PreviewMouseLeftButtonUp += delegate(
            object sender,
            System.Windows.Input.MouseButtonEventArgs e
        )
        {
            if (!held)
                return;
            Point end = e.GetPosition(devices);
            bool click = Math.Abs(end.X - start.X) < 5 && Math.Abs(end.Y - start.Y) < 5;
            bool crossed = seat * (end.X - devices.ActualWidth * .5) > 0;
            release();
            b.ReleaseMouseCapture();
            e.Handled = true;
            if (click)
                ArrangeScreens(seat, false);
            else if (crossed)
                ArrangeScreens(-shownSeat, false);
        };
        b.Click += delegate
        {
            ArrangeScreens(seat, false);
        };
        return b;
    }

    void RememberOrder(int seat, bool automatic)
    {
        int value =
            automatic ? 0
            : seat == 1 ? 1
            : 2;
        if (value == model["seat"])
            return;
        model.Set("seat", value);
        changed();
    }

    void ArrangeScreens(int seat, bool automatic)
    {
        if (seat == 0)
            return;
        bool paired = link != null && link.Paired;
        if (seat != shownSeat)
        {
            if (paired)
            {
                if (!link.SwapScreens())
                {
                    Alert(UiLanguage.Text("兩台都更新到 v15 後，就能在連線中交換位置。"));
                    return;
                }
            }
            else
            {
                SetRole(seat);
            }
        }
        RememberOrder(seat, automatic);
        UpdateCards();
    }

    void UpdateCards()
    {
        bool paired = link != null && link.Paired;
        shownSeat = paired ? link.Seat : role;
        bool movable = !paired || link.CanReorder;
        swapScreens.IsEnabled = movable;
        followLayout.Visibility = screens.Seat != 0 ? Visibility.Visible : Visibility.Collapsed;
        followLayout.IsEnabled = movable;
        layoutNote.Text =
            model["seat"] == 0 && screens.Seat == shownSeat
                ? UiLanguage.Text("依 Mouse Without Borders 排列")
                : UiLanguage.Text("拖曳電腦卡片可交換位置");
        if (paired && !movable)
            layoutNote.Text = UiLanguage.Text("對方更新至 v15 後即可交換位置");
        for (int s = 1; s >= -1; s -= 2)
        {
            var card = s == 1 ? leftRole : rightRole;
            bool here = s == shownSeat;
            string label = here ? screens.Here : screens.There;
            string position = s == 1 ? UiLanguage.Text("左") : UiLanguage.Text("右");
            string sub = here
                ? UiLanguage.Text("本機在")
                    + position
                    + UiLanguage.Text("邊  ·  ")
                    + (s == 1 ? UiLanguage.Text("往右丟 →") : UiLanguage.Text("← 往左丟"))
                : (s == 1 ? UiLanguage.Text("左機") : UiLanguage.Text("右機"))
                    + (paired ? UiLanguage.Text("  ·  已配對") : UiLanguage.Text("  ·  另一台"));
            card.Background = Ink(here ? "#18505A" : "#192B41");
            card.IsEnabled = movable;
            NameControl(
                card,
                UiLanguage.Text("本機在") + position + UiLanguage.Text("邊"),
                label + "　" + sub + UiLanguage.Text("。可拖曳交換位置。")
            );
            DeviceCaption(card, label.Length > 20 ? label.Substring(0, 18) + "…" : label, sub);
        }
        if (paired)
            instructions.Text =
                shownSeat == 1
                    ? UiLanguage.Text("從右邊丟出去，對方會從左邊接到球。")
                    : UiLanguage.Text("從左邊丟回去，對方會從右邊接到球。");
    }

    static Controls.TextBox LinkInput(string name, int max)
    {
        var box = new Controls.TextBox
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            BorderBrush = Ink("#314C65"),
            BorderThickness = new Thickness(1),
            Background = Ink("#0B1624"),
            Foreground = Ink("#D7F8F4"),
            CaretBrush = Ink("#7CE3DB"),
            MaxLength = max,
            Padding = new Thickness(9, 0, 9, 0),
            Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsUndoEnabled = false,
            AllowDrop = false,
        };
        AutomationProperties.SetName(box, name);
        return box;
    }

    static void LabelButton(Controls.Button button, string caption)
    {
        button.Content = caption;
        AutomationProperties.SetName(button, caption);
    }

    Controls.DockPanel Field(
        string name,
        UIElement field,
        Controls.Button extra,
        out Controls.TextBlock label
    )
    {
        var row = new Controls.DockPanel { Margin = new Thickness(0, 0, 0, 11) };
        label = Text(name, 13, "#B2C8DC", true);
        label.Width = 90;
        DockIn(row, label, Controls.Dock.Left);
        if (extra != null)
        {
            extra.Margin = new Thickness(9, 0, 0, 0);
            extra.Height = 36;
            DockIn(row, extra, Controls.Dock.Right);
        }
        row.Children.Add(field);
        linkPanel.Children.Add(row);
        return row;
    }

    void ChooseNetwork()
    {
        if (link == null || link.Running)
            return;
        var menu = new Controls.ContextMenu();
        foreach (var item in SnowLink.Addresses())
        {
            var addr = item;
            var entry = new Controls.MenuItem { Header = addr.ToString() };
            entry.Click += delegate
            {
                local = addr;
                manualNetwork = true;
                NetworkCaption();
            };
            menu.Items.Add(entry);
        }
        if (menu.Items.Count == 0)
        {
            local = null;
            NetworkCaption();
            Alert(UiLanguage.Text("目前沒有可用的區網位址，請先連上 Wi-Fi 或有線網路。"));
            return;
        }
        menu.PlacementTarget = localPicker;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    void NetworkCaption()
    {
        string label =
            local == null ? UiLanguage.Text("未找到區網，按此重新搜尋") : local.ToString();
        var bar = new Controls.DockPanel();
        var arrow = Text("⌄", 15, "#86D6DC", true);
        DockIn(bar, arrow, Controls.Dock.Right);
        bar.Children.Add(Text(label, 13, "#DFEDFA", false));
        localPicker.Content = bar;
        NameControl(localPicker, UiLanguage.Text("本機網路"), label);
    }

    void BuildLink()
    {
        demoLayout = link == null || link.Running && IPAddress.IsLoopback(link.BoundAddress);
        screens = demoLayout
            ? new ScreenOrder
            {
                Here = "Snowfield",
                There = "Alpine",
                Seat = 1,
            }
            : ScreenOrder.Load();
        role =
            model["seat"] == 0
                ? (screens.Seat == 0 ? 1 : screens.Seat)
                : (model["seat"] == 1 ? 1 : -1);
        linkPanel = new Controls.StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        var header = new Controls.DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        swapScreens = Button(UiLanguage.Text("交換位置"));
        swapScreens.Height = 28;
        swapScreens.Click += delegate
        {
            ArrangeScreens(-shownSeat, false);
        };
        DockIn(header, swapScreens, Controls.Dock.Right);
        followLayout = Button(UiLanguage.Text("依 PowerToys 排列"));
        followLayout.Height = 28;
        followLayout.Margin = new Thickness(0, 0, 8, 0);
        followLayout.Click += delegate
        {
            if (!demoLayout)
                screens = ScreenOrder.Load();
            if (screens.Seat == 0)
            {
                Alert(UiLanguage.Text("找不到兩台並排的電腦，可拖曳卡片手動排列。"));
                return;
            }
            ArrangeScreens(screens.Seat, true);
        };
        DockIn(header, followLayout, Controls.Dock.Right);
        layoutNote = Text("", 12, "#9FC0D5", false);
        header.Children.Add(layoutNote);
        linkPanel.Children.Add(header);
        var cards = devices = new Controls.Grid();
        cards.ColumnDefinitions.Add(new Controls.ColumnDefinition());
        cards.ColumnDefinitions.Add(new Controls.ColumnDefinition { Width = new GridLength(40) });
        cards.ColumnDefinitions.Add(new Controls.ColumnDefinition());
        leftRole = DeviceCard(1);
        rightRole = DeviceCard(-1);
        var arrows = NavSymbol("M1 7 H19 L15 3 M19 13 H1 L5 17", "#83D5D4", 21);
        Controls.Grid.SetColumn(arrows, 1);
        Controls.Grid.SetColumn(rightRole, 2);
        cards.Children.Add(leftRole);
        cards.Children.Add(arrows);
        cards.Children.Add(rightRole);
        linkPanel.Children.Add(cards);
        instructions = Text("", 12, "#A7BFD5", false);
        instructions.TextWrapping = TextWrapping.Wrap;
        instructions.Margin = new Thickness(0, 9, 0, 11);
        linkPanel.Children.Add(instructions);
        localPicker = Button(UiLanguage.Text("本機網路"));
        localPicker.Height = 36;
        localPicker.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        localPicker.Click += delegate
        {
            ChooseNetwork();
        };
        Controls.TextBlock networkLabel,
            peerLabel;
        Field(UiLanguage.Text("本機網路"), localPicker, null, out networkLabel);
        codeField = LinkInput(UiLanguage.Text("配對碼"), 80);
        copyLink = Button(UiLanguage.Text("複製"));
        codeField.GotKeyboardFocus += delegate
        {
            if (!codeField.IsReadOnly && codeField.Text.Length > 0)
                codeField.SelectAll();
        };
        codeField.GotKeyboardFocus += delegate
        {
            if (codeField.IsReadOnly)
                codeField.SelectAll();
        };
        copyLink.Click += delegate
        {
            if (link == null || link.Invitation == null)
                return;
            try
            {
                Clipboard.SetText(link.Invitation);
                Info(UiLanguage.Text("已複製配對碼，請只交給另一台電腦。"));
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                codeField.SelectAll();
                Alert(UiLanguage.Text("無法複製，可直接選取配對碼。"));
            }
        };
        Field(UiLanguage.Text("左機配對碼"), codeField, copyLink, out codeLabel);
        peerField = LinkInput(UiLanguage.Text("右機 IP，可選填"), 96);
        peerField.ToolTip = UiLanguage.Text(
            "可留空。若一直等待，可填右機的 IPv4。貼上整組資料時只會取用斜線前的 IP。"
        );
        peerField.GotKeyboardFocus += delegate
        {
            peerField.SelectAll();
        };
        peerField.TextChanged += delegate(object sender, Controls.TextChangedEventArgs args)
        {
            if (editingPeer)
                return;
            extractedAddress = false;
            if (peerField.Text.IndexOf('/') < 0)
                return;
            // Keep the slash during manual entry so later characters never
            // attach to the end of the IP. Process pastes immediately.
            foreach (var change in args.Changes)
                if (change.AddedLength > 1)
                {
                    try
                    {
                        ExtractPeerIP();
                    }
                    catch (ArgumentException ex)
                    {
                        Alert(ex.Message);
                    }
                    break;
                }
        };
        applyPeer = Button(UiLanguage.Text("指定右機"));
        applyPeer.Click += delegate
        {
            RunLinkAction(true);
        };
        peerRow = Field(UiLanguage.Text("右機 IP（選填）"), peerField, applyPeer, out peerLabel);
        peerLabel.FontSize = 12;
        var strip = new Controls.DockPanel { Margin = new Thickness(0, 6, 0, 8) };
        startLink = Button(UiLanguage.Text("建立配對"));
        startLink.Height = 38;
        startLink.MinWidth = 108;
        startLink.Click += delegate
        {
            RunLinkAction(false);
        };
        trial = Button(UiLanguage.Text("試丟一球"));
        trial.Height = 38;
        trial.Margin = new Thickness(10, 0, 0, 0);
        trial.Click += delegate
        {
            if (
                link == null
                || !link.ComputerEdgeOpen
                || DateTime.UtcNow < lastTrial.AddMilliseconds(650)
            )
                return;
            lastTrial = DateTime.UtcNow;
            action("trial");
        };
        DockIn(strip, trial, Controls.Dock.Right);
        DockIn(strip, startLink, Controls.Dock.Right);
        counts = Text("", 12, "#A6EDE3", false);
        strip.Children.Add(counts);
        linkPanel.Children.Add(strip);
        notice = Text("", 12, "#99B2CB", false);
        notice.TextWrapping = TextWrapping.Wrap;
        notice.Margin = new Thickness(0, 3, 0, 0);
        linkPanel.Children.Add(notice);
        lastShot.TextWrapping = TextWrapping.Wrap;
        shotCard = new Controls.Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 16, 0, 0),
            Background = Ink("#112F3C"),
            Child = lastShot,
        };
        linkPanel.Children.Add(shotCard);
        // Reproducible documentation image with a reserved example address.
        if (demoLayout)
        {
            local = new LinkAddress
            {
                IP = IPAddress.Parse("192.0.2.12"),
                Label = UiLanguage.Text("Wi-Fi  ·  範例"),
            };
            if (link != null)
                role = link.Side;
        }
        else
        {
            var list = SnowLink.Addresses();
            if (list.Count > 0)
                local = list[0];
            if (link.Running)
            {
                role = link.Side;
                foreach (var n in list)
                    if (n.IP.Equals(link.BoundAddress))
                        local = n;
            }
        }
        NetworkCaption();
        SetRole(role);
    }

    void ShowLink()
    {
        if (linkPanel == null)
            BuildLink();
        rows.Children.Add(linkPanel);
        RefreshLink(linkPaused);
    }

    void SetRole(int s)
    {
        if (link != null && link.Running && s != link.Side)
        {
            if (link.Paired)
                return;
            link.Dispose();
        }
        role = s;
        codeField.Clear();
        peerField.Clear();
        LinkForm();
    }

    void LinkForm()
    {
        bool running = link != null && link.Running,
            paired = running && link.Paired,
            left = role == 1;
        wasPaired = paired;
        UpdateCards();
        localPicker.IsEnabled = !running;
        localPicker.Opacity = running ? .74 : 1;
        instructions.Text =
            paired
                ? (
                    shownSeat == 1
                        ? UiLanguage.Text("從右邊丟出去，對方會從左邊接到球。")
                        : UiLanguage.Text("從左邊丟回去，對方會從右邊接到球。")
                )
            : running && left ? RightInstructions
            : running ? UiLanguage.Text("等待左機回應。若選錯位置，可直接點上方另一邊重新配對。")
            : left ? UiLanguage.Text("本機在左邊。按「建立配對」，把完整配對碼交給右機。")
            : UiLanguage.Text(
                "本機在右邊。貼上左機產生的整組配對碼（含 IP 與斜線），按「加入配對」。"
            );
        codeField.IsReadOnly = left || running;
        codeLabel.Text = paired ? UiLanguage.Text("對方 IP") : UiLanguage.Text("左機配對碼");
        if (paired)
            codeField.Text = link.Peer;
        else if (running)
            codeField.Text = link.Invitation;
        else if (left)
            codeField.Text = UiLanguage.Text("按「建立配對」取得連線資訊");
        copyLink.Visibility =
            left && running && !paired ? Visibility.Visible : Visibility.Collapsed;
        peerRow.Visibility = left && running && !paired ? Visibility.Visible : Visibility.Collapsed;
        LabelButton(
            startLink,
            running ? UiLanguage.Text("中斷連線")
                : left ? UiLanguage.Text("建立配對")
                : UiLanguage.Text("加入配對")
        );
        startLink.Background = Ink(running ? "#482F3C" : "#66DBD3");
        startLink.Foreground = Ink(running ? "#FFD4D7" : "#0B2734");
        Info(
            paired ? UiLanguage.Text("可先試丟一球。按住飛來的雪球，往回甩再放手就能回傳。")
            : running
                ? (
                    left
                        ? UiLanguage.Text(
                            "右機 IP 可留空。若兩台都建立了配對，請在右機改選「本機在右邊」。"
                        )
                        : UiLanguage.Text(
                            "若一直等不到回應，請把上方本機 IP 填到左機的「右機 IP」。"
                        )
                )
            : UiLanguage.Text(
                "配對時先用 UDP，未連上會自動嘗試 TCP（連接埠 48762）。結束程式後配對碼失效。"
            )
        );
        RefreshLink(linkPaused);
    }

    void Alert(string msg)
    {
        notice.Foreground = Ink("#FFBD9A");
        notice.Text = msg;
    }

    void Info(string msg)
    {
        notice.Foreground = Ink("#A9C3D9");
        notice.Text = msg;
    }

    void ExtractPeerIP()
    {
        if (peerField.Text.IndexOf('/') < 0)
            return;
        IPAddress address = SnowLink.PeerAddress(peerField.Text);
        editingPeer = true;
        try
        {
            peerField.Text = address.ToString();
            peerField.CaretIndex = peerField.Text.Length;
            extractedAddress = true;
            Info(UiLanguage.Text("已取出右機 IP，配對碼維持不變。兩台只需共用左機的配對碼。"));
        }
        finally
        {
            editingPeer = false;
        }
    }

    void RunLinkAction(bool aim)
    {
        if (link == null)
            return;
        try
        {
            if (aim)
            {
                ExtractPeerIP();
                link.AimAt(peerField.Text);
                if (String.IsNullOrWhiteSpace(peerField.Text))
                {
                    Info(UiLanguage.Text("已清除指定的 IP，仍使用原本的配對碼。"));
                    return;
                }
                Info(
                    extractedAddress
                        ? UiLanguage.Text("已指定右機。兩台共用左機配對碼，請勿在右機另建配對。")
                        : UiLanguage.Text("已指定右機，請確認右機輸入的是這台的完整配對碼。")
                );
                return;
            }
            if (link.Running)
            {
                int nextSeat = link.Paired ? link.Seat : role;
                bool retry = role == -1 && !link.Paired;
                string previous = retry ? codeField.Text : "";
                link.Dispose();
                SetRole(nextSeat);
                if (retry)
                {
                    codeField.Text = previous;
                    codeField.SelectAll();
                }
                return;
            }
            if (role < 0 && !manualNetwork)
            {
                local = SnowLink.ForInvitation(local, codeField.Text, SnowLink.Addresses());
                NetworkCaption();
            }
            if (local == null)
            {
                Alert(UiLanguage.Text("請先選擇本機網路。"));
                return;
            }
            if (role == 1)
                link.Create(local.IP, "");
            else
                link.Join(local.IP, codeField.Text);
            LinkForm();
        }
        catch (ArgumentException ex)
        {
            Alert(ex.Message);
        }
        catch (SocketException ex)
        {
            Alert(
                ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? UiLanguage.Text("UDP 48762 已被占用，請先結束重複執行的程式。")
                    : UiLanguage.Text("無法使用選取的網路，請重新選擇本機 IP。")
            );
        }
    }

    public void RefreshLink(bool paused)
    {
        linkPaused = paused;
        if (page != 5)
            return;
        if (deviceView == DeviceView.Overview)
        {
            RefreshDevices();
            return;
        }
        if (deviceView == DeviceView.Scan)
        {
            RefreshPhone(paused);
            return;
        }
        if (deviceView != DeviceView.Code || linkPanel == null)
            return;
        bool running = link != null && link.Running,
            paired = running && link.Paired;
        if (wasPaired != paired)
        {
            LinkForm();
            return;
        }
        if (paired && (shownSeat != link.Seat || swapScreens.IsEnabled != link.CanReorder))
            UpdateCards();
        bool armed = paired && link.ComputerEdgeOpen && !paused;
        linkStatus.Text =
            !running ? UiLanguage.Text("●   未連線")
            : !paired
                ? (
                    paused
                        ? UiLanguage.Text("●   等待配對 · 雪景暫停")
                        : UiLanguage.Text("●   等待配對")
                )
            : paused ? UiLanguage.Text("●   本機已暫停")
            : !link.PeerPlaying ? UiLanguage.Text("●   對方已暫停")
            : UiLanguage.Text("●   已連線 · ") + link.Transport;
        linkStatus.Foreground = Ink(
            armed ? "#79E3CE"
            : running ? "#FFD69B"
            : "#94B2CC"
        );
        string numbers =
            paired && link.Route != 0 && !link.ComputerEdgeOpen
                ? UiLanguage.Text("同側由手機接球，請將手機換到另一側")
            : running
                ? String.Format(
                    UiLanguage.Text("已送出 {0}    已接收 {1}"),
                    link.Sent,
                    link.Received
                )
            : "";
        if (running && link.Unconfirmed > 0)
            numbers += UiLanguage.Text("    未確認 ") + link.Unconfirmed;
        counts.Text = numbers;
        string diagnosis = running ? link.Diagnosis : null;
        shotCard.Visibility =
            paired || diagnosis != null ? Visibility.Visible : Visibility.Collapsed;
        if (diagnosis != null)
            lastShot.Text = diagnosis;
        if (paired)
        {
            var f = link.LastFlight;
            lastShot.Text =
                paused ? UiLanguage.Text("配對成功。請按左下角「繼續雪景」恢復收發。")
                : !link.PeerPlaying ? UiLanguage.Text("請在另一台按「繼續雪景」恢復收發。")
                : f.r == 0 ? UiLanguage.Text("試丟後可核對兩端的球徑和速度。")
                : String.Format(
                    UiLanguage.Text(
                        "{0}   {1}     直徑 {2:0.0} px     速度 {3:0.0} px/s     自轉 {4:0.0} rad/s"
                    ),
                    link.LastInbound ? UiLanguage.Text("最近接收") : UiLanguage.Text("最近送出"),
                    f.vx > 0 ? "→" : "←",
                    2 * f.r,
                    Math.Sqrt(f.vx * f.vx + f.vy * f.vy + f.vz * f.vz),
                    f.spin
                );
        }
        trial.IsEnabled = armed && DateTime.UtcNow >= lastTrial.AddMilliseconds(650);
        trial.Opacity = trial.IsEnabled ? 1 : .48;
        if (running && link.Error != null)
            Alert(link.Error);
    }
}
