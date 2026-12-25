using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;
using Controls = System.Windows.Controls;

sealed partial class WeatherDesk
{
    Controls.Button phonePlace,
        phoneStart,
        phoneTest,
        phoneNetwork,
        phoneCopy;
    Controls.TextBlock phoneState,
        phoneGuide,
        phoneNote;
    Controls.Image phoneQr;
    Controls.StackPanel phoneIdle;
    string qrSource,
        phoneError;
    LinkAddress phoneAddress;
    DateTime phoneTrial;
    readonly PhoneLink previewPhone = new PhoneLink();
    PhoneLink Phone
    {
        get { return link == null ? previewPhone : link.Phone; }
    }

    static BitmapSource MakeQr(string uri)
    {
        using (var generator = new QRCodeGenerator())
        using (var code = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M))
        {
            int n = code.ModuleMatrix.Count;
            var bits = new byte[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                bits[n * y + x] = code.ModuleMatrix[y][x] ? (byte)0 : (byte)255;
            var bitmap = BitmapSource.Create(n, n, 96, 96, PixelFormats.Gray8, null, bits, n);
            bitmap.Freeze();
            return bitmap;
        }
    }

    static Controls.TextBlock PhoneText(string text, int size, string color, bool bold = false)
    {
        var label = Text(text, size, color, bold);
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.None;
        label.LineHeight = Math.Ceiling(size * 1.55);
        return label;
    }

    void PickPhoneNetwork()
    {
        var menu = new Controls.ContextMenu
        {
            PlacementTarget = phoneNetwork,
            Placement = PlacementMode.Bottom,
        };
        var choices = SnowLink.Addresses();
        foreach (var item in choices)
        {
            var address = item;
            var option = new Controls.MenuItem
            {
                Header = address.ToString(),
                IsChecked = phoneAddress != null && address.IP.Equals(phoneAddress.IP),
            };
            option.Click += delegate
            {
                phoneAddress = address;
                phoneError = null;
                RefreshPhone(linkPaused);
            };
            menu.Items.Add(option);
        }
        if (choices.Count == 0)
            menu.Items.Add(
                new Controls.MenuItem
                {
                    Header = UiLanguage.Text("找不到網路，請先連上藍牙 PAN 或 Wi-Fi"),
                    IsEnabled = false,
                }
            );
        menu.IsOpen = true;
    }

    void ShowPhone()
    {
        var phone = Phone;
        if (phone.Running)
            phoneAddress = phone.Local;
        else
        {
            var choices = SnowLink.Addresses();
            var selected = choices.Find(a => phoneAddress != null && a.IP.Equals(phoneAddress.IP));
            phoneAddress =
                selected
                ?? choices.Find(a =>
                    a.Label.Contains("藍牙")
                    || a.Label.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0
                );
            if (phoneAddress == null && choices.Count > 0)
                phoneAddress = choices[0];
        }
        qrSource = null;
        phoneError = null;
        var head = new Controls.DockPanel { Margin = new Thickness(0, 14, 0, 12) };
        phonePlace = Button(UiLanguage.Text("交換位置"));
        phonePlace.MinWidth = 116;
        phonePlace.ToolTip = UiLanguage.Text("點一下，交換手機與電腦的位置");
        phonePlace.Click += delegate
        {
            phone.Place(-phone.Side);
            RefreshPhone(linkPaused);
        };
        DockIn(head, phonePlace, Controls.Dock.Right);
        phoneState = PhoneText("", 14, "#A2E5E0", true);
        head.Children.Add(phoneState);
        rows.Children.Add(head);
        var card = new Controls.DockPanel { Margin = new Thickness(15) };
        rows.Children.Add(
            new Controls.Border
            {
                Background = Ink("#172B40"),
                CornerRadius = new CornerRadius(12),
                Child = card,
            }
        );
        phoneIdle = new Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
        phoneIdle.Children.Add(
            NavSymbol(
                "M6 1 H14 Q16 1 16 3 V17 Q16 19 14 19 H6 Q4 19 4 17 V3 Q4 1 6 1 M10 6 V13 M7 8 L13 11 M7 11 L13 8 M9 16 H11",
                "#83E7E2",
                65
            )
        );
        var caption = PhoneText(UiLanguage.Text("開啟後用相機掃碼"), 12, "#B7D6E9", true);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.Margin = new Thickness(0, 12, 0, 0);
        phoneIdle.Children.Add(caption);
        phoneQr = new Controls.Image
        {
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetName(phoneQr, UiLanguage.Text("本次手機連線 QR 碼"));
        RenderOptions.SetBitmapScalingMode(phoneQr, BitmapScalingMode.NearestNeighbor);
        var stamp = new Controls.Grid();
        stamp.Children.Add(phoneIdle);
        stamp.Children.Add(phoneQr);
        DockIn(
            card,
            new Controls.Border
            {
                Width = 166,
                Height = 166,
                Margin = new Thickness(0, 0, 20, 0),
                CornerRadius = new CornerRadius(8),
                Background = Ink("#0C1C2F"),
                Child = stamp,
                VerticalAlignment = VerticalAlignment.Center,
            },
            Controls.Dock.Left
        );
        var stack = new Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
        card.Children.Add(stack);
        stack.Children.Add(PhoneText(UiLanguage.Text("本機網路"), 12, "#BBD4E7", true));
        phoneNetwork = Button(UiLanguage.Text("選擇網路"));
        phoneNetwork.Margin = new Thickness(0, 4, 0, 8);
        phoneNetwork.Background = Ink("#0F2034");
        phoneNetwork.Click += delegate
        {
            PickPhoneNetwork();
        };
        stack.Children.Add(phoneNetwork);
        phoneGuide = PhoneText("", 12, "#B9D5EA");
        phoneGuide.MinHeight = 42;
        stack.Children.Add(phoneGuide);
        var commands = Row();
        commands.Margin = new Thickness(0, 9, 0, 0);
        stack.Children.Add(commands);
        phoneStart = Button(UiLanguage.Text("開啟連線"));
        phoneStart.MinWidth = 90;
        commands.Children.Add(phoneStart);
        phoneStart.Click += delegate
        {
            phoneError = null;
            try
            {
                if (phone.Running)
                    phone.Dispose();
                else
                    phone.Start(phoneAddress);
            }
            catch (System.Net.Sockets.SocketException)
            {
                phoneError = UiLanguage.Text("無法使用連接埠 48763，請確認網路仍已連線。");
            }
            catch (ArgumentException ex)
            {
                phoneError = ex.Message;
            }
            RefreshPhone(linkPaused);
        };
        phoneCopy = Button(UiLanguage.Text("複製網址"));
        phoneTest = Button(UiLanguage.Text("試丟一球"));
        foreach (var btn in new[] { phoneCopy, phoneTest })
        {
            btn.Margin = new Thickness(7, 0, 0, 0);
            commands.Children.Add(btn);
        }
        phoneCopy.Click += delegate
        {
            try
            {
                if (phone.Url != null)
                {
                    Clipboard.SetText(phone.Url);
                    phoneError = UiLanguage.Text("已複製本次連線網址。");
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                phoneError = UiLanguage.Text("暫時無法複製，請再試一次。");
            }
            RefreshPhone(linkPaused);
        };
        phoneTest.Click += delegate
        {
            if (phone.Route == 0 || DateTime.UtcNow < phoneTrial)
                return;
            phoneTrial = DateTime.UtcNow.AddMilliseconds(600);
            action("phoneTrial");
            RefreshPhone(linkPaused);
        };
        phoneNote = PhoneText("", 12, "#A6CCDD");
        phoneNote.Margin = new Thickness(0, 12, 0, 8);
        rows.Children.Add(phoneNote);
        rows.Children.Add(Line());
        var hint = PhoneText(
            UiLanguage.Text(
                "藍牙連線  ·  手機開啟藍牙網路共享或個人熱點，在 Windows 的藍牙裝置中加入手機的 PAN，接著選取上方的藍牙網路。也可以讓兩台連上同一個 Wi-Fi。"
            ),
            12,
            "#98B4CD"
        );
        hint.Margin = new Thickness(0, 10, 0, 0);
        rows.Children.Add(hint);
        RefreshPhone(linkPaused);
    }

    void RefreshPhone(bool paused)
    {
        var phone = Phone;
        bool on = phone.Running,
            paired = phone.Connected,
            active = phone.Route != 0 && !paused;
        bool right = phone.Side > 0;
        string label =
            paired
                ? (
                    paused
                        ? UiLanguage.Text("手機已連線  ·  桌面暫停")
                        : (
                            phone.MotionChannel
                                ? UiLanguage.Text("重力連線  ·  送出 ")
                                : UiLanguage.Text("已連線  ·  送出 ")
                        )
                            + phone.Sent
                            + UiLanguage.Text("  收到 ")
                            + phone.Received
                )
            : on ? UiLanguage.Text("等待手機掃碼")
            : UiLanguage.Text("Android 與 iPhone");
        phoneState.Text = label;
        LabelButton(
            phonePlace,
            right ? UiLanguage.Text("手機在右邊  ⇄") : UiLanguage.Text("⇄  手機在左邊")
        );
        phonePlace.Background = Ink("#174958");
        phoneNetwork.IsEnabled = !on;
        string network =
            phoneAddress == null ? UiLanguage.Text("選擇本機網路") : phoneAddress.ToString();
        LabelButton(phoneNetwork, network + (on ? "" : "     ▾"));
        phoneGuide.Text =
            paired
                ? (
                    paused ? UiLanguage.Text("按左下角「繼續雪景」即可互丟。")
                    : right
                        ? UiLanguage.Text(
                            "電腦往右丟，手機往左丟回。手指沿著底部積雪滑動就能滾球。"
                        )
                    : UiLanguage.Text("電腦往左丟，手機往右丟回。手指沿著底部積雪滑動就能滾球。")
                )
            : on ? UiLanguage.Text("用手機相機掃左邊的 QR 碼。開啟後讓頁面留在前景，就能互丟雪球。")
            : UiLanguage.Text("選好網路後按「開啟連線」，手機掃碼就能進入雪景。一次連一支手機。");
        LabelButton(phoneStart, on ? UiLanguage.Text("中斷連線") : UiLanguage.Text("開啟連線"));
        phoneStart.Background = Ink(on ? "#533447" : "#176962");
        phoneStart.IsEnabled = on || phoneAddress != null;
        phoneTest.IsEnabled = active && DateTime.UtcNow >= phoneTrial;
        phoneCopy.IsEnabled = on;
        phoneTest.Opacity = phoneTest.IsEnabled ? 1 : .44;
        phoneCopy.Opacity = on ? 1 : .44;
        phoneIdle.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        phoneQr.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (qrSource != phone.Url)
        {
            qrSource = phone.Url;
            phoneQr.Source = on ? MakeQr(qrSource) : null;
        }
        phoneNote.Text =
            phone.MotionError
            ?? phoneError
            ?? phone.Message
            ?? (
                paired
                    ? UiLanguage.Text(
                        "手機點「重力」開啟免登入 HTTPS 雪景。允許動作存取後，左右傾斜可滾球。"
                    )
                : on
                    ? UiLanguage.Text(
                        "僅在信任的網路使用。若無法連線，請檢查所選 IP 和 Windows 防火牆。"
                    )
                : UiLanguage.Text(
                    "用瀏覽器開啟雪景，免安裝。連線網址僅限本次使用，閒置 10 分鐘後關閉。"
                )
            );
    }
}
