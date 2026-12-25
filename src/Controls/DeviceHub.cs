using System;
using System.Windows;
using System.Windows.Media;
using Controls = System.Windows.Controls;

// Navigation is independent of the two transport lifetimes. Returning to
// the overview never stops a listener or creates a second pairing session.
sealed partial class WeatherDesk
{
    enum DeviceView
    {
        Overview,
        Add,
        Code,
        Scan,
    }

    DeviceView deviceView;
    Controls.TextBlock leftDevice,
        rightDevice,
        deviceHint;
    Controls.Button codeDevice,
        scanDevice,
        addDevice;
    string deviceSummary;

    void OpenDevices(DeviceView view)
    {
        deviceView = view;
        rows.Children.Clear();
        scroller.ScrollToTop();
        linkStatus.Visibility = view == DeviceView.Code ? Visibility.Visible : Visibility.Collapsed;
        heading.Text =
            view == DeviceView.Code ? UiLanguage.Text("配對碼連線")
            : view == DeviceView.Scan ? UiLanguage.Text("掃碼連線")
            : UiLanguage.Text("裝置連線");
        if (view != DeviceView.Overview)
        {
            var back = Button(UiLanguage.Text("←  所有裝置"));
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 10, 0, 0);
            back.Click += delegate
            {
                OpenDevices(DeviceView.Overview);
            };
            rows.Children.Add(back);
            if (view == DeviceView.Code)
            {
                ShowLink();
                return;
            }
            if (view == DeviceView.Scan)
            {
                ShowPhone();
                return;
            }
            var choose = Text(UiLanguage.Text("選擇連線方式"), 17, "#F1F7FF", true);
            choose.Margin = new Thickness(0, 23, 0, 14);
            rows.Children.Add(choose);
            rows.Children.Add(
                Method(
                    UiLanguage.Text("掃描 QR 碼"),
                    UiLanguage.Text("用手機相機掃碼，透過瀏覽器連線"),
                    6,
                    DeviceView.Scan
                )
            );
            rows.Children.Add(
                Method(
                    UiLanguage.Text("使用配對碼"),
                    UiLanguage.Text("兩台 Windows 電腦建立或加入配對"),
                    5,
                    DeviceView.Code
                )
            );
            return;
        }
        var bar = new Controls.DockPanel { Margin = new Thickness(0, 16, 0, 14) };
        addDevice = Button(UiLanguage.Text("＋  新增裝置"));
        addDevice.Background = Ink("#71E1D8");
        addDevice.Foreground = Ink("#0C2732");
        addDevice.Click += delegate
        {
            OpenDevices(DeviceView.Add);
        };
        DockIn(bar, addDevice, Controls.Dock.Right);
        bar.Children.Add(Text(UiLanguage.Text("雪球傳送方向"), 15, "#DBEEFA", true));
        rows.Children.Add(bar);
        var layout = new Controls.Primitives.UniformGrid { Columns = 3, Rows = 1 };
        layout.Children.Add(Endpoint(UiLanguage.Text("←  左側"), false, out leftDevice));
        Controls.TextBlock center;
        layout.Children.Add(Endpoint(UiLanguage.Text("本機"), true, out center));
        center.Text = UiLanguage.Text("你的桌面");
        layout.Children.Add(Endpoint(UiLanguage.Text("右側  →"), false, out rightDevice));
        rows.Children.Add(layout);
        deviceHint = PhoneText("", 13, "#ADC7DB");
        deviceHint.Margin = new Thickness(0, 13, 0, 19);
        rows.Children.Add(deviceHint);
        rows.Children.Add(Line());
        codeDevice = Method("", "", 5, DeviceView.Code);
        scanDevice = Method("", "", 6, DeviceView.Scan);
        rows.Children.Add(codeDevice);
        rows.Children.Add(scanDevice);
        deviceSummary = null;
        RefreshDevices();
    }

    Controls.Border Endpoint(string title, bool here, out Controls.TextBlock target)
    {
        var box = new Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
        box.Children.Add(
            NavSymbol(
                here
                    ? "M1 2 H19 V14 H1 Z M10 14 V18 M6 18 H14"
                    : "M2 2 H18 V18 H2 Z M5 10 H15 M10 5 V15",
                here ? "#7EEFE1" : "#82B1CA",
                25
            )
        );
        var caption = Text(title, 14, here ? "#A6FFF0" : "#D5EAF6", true);
        caption.Margin = new Thickness(0, 8, 0, 4);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        box.Children.Add(caption);
        target = Text("", 12, "#B6CDDF", false);
        target.HorizontalAlignment = HorizontalAlignment.Center;
        box.Children.Add(target);
        return new Controls.Border
        {
            Background = Ink(here ? "#16444D" : "#182C41"),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(3, 0, 3, 0),
            Height = 123,
            Child = box,
        };
    }

    Controls.Button Method(string title, string description, int icon, DeviceView view)
    {
        var button = Button(title);
        button.Height = 66;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Margin = new Thickness(0, 9, 0, 0);
        if (title.Length > 0)
            MethodCaption(button, title, description, icon);
        button.Click += delegate
        {
            OpenDevices(view);
        };
        return button;
    }

    void MethodCaption(Controls.Button button, string title, string description, int icon)
    {
        var row = new Controls.DockPanel();
        DockIn(row, NavSymbol(icons[icon], "#85E7D9", 24), Controls.Dock.Left);
        DockIn(row, Text("›", 23, "#A6D6EB", false), Controls.Dock.Right);
        var words = new Controls.StackPanel { Margin = new Thickness(15, 0, 8, 0) };
        words.Children.Add(Text(title, 14, "#F2F9FF", true));
        var sub = Text(description, 12, "#B7CBDF", false);
        sub.Margin = new Thickness(0, 4, 0, 0);
        words.Children.Add(sub);
        row.Children.Add(words);
        button.Content = row;
        NameControl(button, title, description);
    }

    void RefreshDevices()
    {
        bool pc = link != null && link.Running,
            mobile = Phone.Running;
        bool paired = pc && link.Paired,
            connected = mobile && Phone.Connected;
        int a = paired ? link.Seat : 0,
            b = connected ? Phone.Side : 0;
        string summary = string.Join(
            "/",
            pc,
            mobile,
            a,
            b,
            linkPaused,
            link?.Route,
            Phone.Route,
            link?.Sent,
            link?.Received,
            Phone.Sent,
            Phone.Received
        );
        if (summary == deviceSummary)
            return;
        deviceSummary = summary;
        leftDevice.Text = EdgeLabel(-1, a, b);
        rightDevice.Text = EdgeLabel(1, a, b);
        deviceHint.Text =
            linkPaused ? UiLanguage.Text("雪景已暫停。繼續雪景後即可互丟。")
            : a != 0 && a == b
                ? UiLanguage.Text("兩台裝置在同一側，手機優先接球。選取下方裝置可交換位置。")
            : a != 0 && b != 0 ? UiLanguage.Text("兩側都已連線。雪球能穿過本機，飛到另一側的裝置。")
            : a != 0 || b != 0
                ? UiLanguage.Text("朝已連線的方向丟出雪球。選取下方裝置可調整方向或試丟。")
            : pc || mobile ? UiLanguage.Text("選取下方裝置繼續配對。")
            : UiLanguage.Text("按「新增裝置」，和同一個區域網路上的裝置互丟雪球。");
        codeDevice.Visibility = pc ? Visibility.Visible : Visibility.Collapsed;
        scanDevice.Visibility = mobile ? Visibility.Visible : Visibility.Collapsed;
        if (pc)
            MethodCaption(
                codeDevice,
                UiLanguage.Text("電腦"),
                !paired
                    ? UiLanguage.Text("等待配對")
                    : (
                        link.Route == 0 ? UiLanguage.Text("暫停傳送")
                        : a == b ? UiLanguage.Text("同側由手機接球")
                        : a < 0 ? UiLanguage.Text("左側")
                        : UiLanguage.Text("右側")
                    )
                        + UiLanguage.Text("   ·   已送出 ")
                        + link.Sent
                        + UiLanguage.Text("   已接收 ")
                        + link.Received,
                5
            );
        if (mobile)
            MethodCaption(
                scanDevice,
                UiLanguage.Text("手機"),
                !connected
                    ? UiLanguage.Text("等待掃碼")
                    : (
                        Phone.Route == 0 ? UiLanguage.Text("暫停傳送")
                        : b < 0 ? UiLanguage.Text("左側")
                        : UiLanguage.Text("右側")
                    )
                        + UiLanguage.Text("   ·   已送出 ")
                        + Phone.Sent
                        + UiLanguage.Text("   已接收 ")
                        + Phone.Received,
                6
            );
    }

    string EdgeLabel(int side, int pc, int mobile)
    {
        if (mobile == side)
            return Phone.Route == 0 ? UiLanguage.Text("手機 · 暫停") : UiLanguage.Text("手機");
        if (pc == side)
            return link.Route == 0 ? UiLanguage.Text("電腦 · 暫停") : UiLanguage.Text("電腦");
        return UiLanguage.Text("尚未連線");
    }
}
