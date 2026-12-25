using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class WeatherDesk
{
    internal static void VerifyEnglish()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
        var settings = new Tuning();
        settings.Set("english", 1);
        try
        {
            if (!settings.Save(path) || !Tuning.Read(path).Is("english"))
                throw new Exception("language preference");
            UiLanguage.English = true;
            using (var connection = new SnowLink())
            {
                var desk = new WeatherDesk(
                    settings,
                    delegate { },
                    delegate(string s) { },
                    connection
                );
                for (int i = 0; i < 6; i++)
                    desk.Snapshot(i, "English" + i + ".png");
                if (
                    desk.heading.Text != "Devices"
                    || desk.current.Text != "Light snow"
                    || (string)desk.pause.Content != "Pause snow"
                )
                    throw new Exception("English control panel");
                desk.OpenDevices(DeviceView.Add);
                desk.Snapshot(-1, "EnglishAdd.png");
                desk.OpenDevices(DeviceView.Code);
                desk.Snapshot(-1, "EnglishCode.png");
                desk.OpenDevices(DeviceView.Scan);
                desk.Snapshot(-1, "EnglishScan.png");
                UiLanguage.English = false;
                var second = new WeatherDesk(
                    settings,
                    delegate { },
                    delegate(string s) { },
                    connection
                );
                second.RestoreNavigation(desk);
                if (
                    second.deviceView != DeviceView.Scan
                    || second.heading.Text != "掃碼連線"
                    || connection.Running
                    || connection.Phone.Running
                )
                    throw new Exception("restore language");
                second.Close();
                desk.Close();
            }
        }
        finally
        {
            UiLanguage.English = false;
            File.Delete(path);
        }
        Console.WriteLine(
            "PASS language preference, English panels, Chinese restore and device navigation"
        );
    }

    internal void VerifySwitch()
    {
        if (model.Is("volume") || modeSwitch.IsChecked != false || laboratory.IsEnabled)
            throw new Exception("2D default");
        SetMode(true);
        SelectPage(4);
        if (pageSwitch.IsChecked != true || !laboratory.IsEnabled || !model.Is("volume"))
            throw new Exception("3D header");
        SetMode(false);
        if (pageSwitch.IsChecked != false || modeSwitch.IsChecked != false || laboratory.IsEnabled)
            throw new Exception("3D page");
        model.Set("volume", 1);
        SyncMode();
        if (modeSwitch.IsChecked != true || pageSwitch.IsChecked != true)
            throw new Exception("3D tray");
        model.Reset(4);
        SelectPage(4);
        if (model.Is("volume") || modeSwitch.IsChecked != false || laboratory.IsEnabled)
            throw new Exception("3D reset");
        Console.WriteLine("PASS 2D default, synced 3D controls, lab availability and reset");
    }

    internal void Snapshot(int n, string file)
    {
        if (n >= 0)
            SelectPage(n);
        State(
            n == 2 ? "晴天"
                : n == 1 ? "暴風雪"
                : "一般飄雪",
            false
        );
        root.Measure(new Size(916, 622));
        root.Arrange(new Rect(0, 0, 916, 622));
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(1145, 778, 120, 120, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(file))
            png.Save(stream);
    }

    internal void VerifyLinkLayout()
    {
        if (
            nav.Length != 6
            || heading.Text != "裝置連線"
            || deviceView != DeviceView.Overview
            || linkPanel != null
            || phoneQr != null
        )
            throw new Exception("device overview leaked setup");
        OpenDevices(DeviceView.Add);
        Snapshot(-1, "device-add.png");
        if (linkPanel != null || phoneQr != null)
            throw new Exception("eager pairing controls");
        OpenDevices(DeviceView.Scan);
        if (phoneQr == null || linkPanel != null || Phone.Running)
            throw new Exception("scan setup");
        OpenDevices(DeviceView.Overview);
        OpenDevices(DeviceView.Code);
        if (rows.Children.Contains(phoneState) || Phone.Running)
            throw new Exception("inactive scan form");
        Console.WriteLine(
            "PASS single device hub, pairing controls on demand, no automatic listener"
        );
        if (
            linkPanel == null
            || role != 1
            || !codeField.IsReadOnly
            || trial.IsEnabled
            || reset.Visibility != Visibility.Collapsed
        )
            throw new Exception("default position");
        ArrangeScreens(-1, false);
        if (codeField.IsReadOnly || peerRow.Visibility != Visibility.Collapsed || trial.IsEnabled)
            throw new Exception("right join controls");
        Snapshot(-1, "join14.png");
        SelectPage(0);
        SelectPage(5);
        OpenDevices(DeviceView.Code);
        if (role != -1 || codeField.IsReadOnly || model["seat"] != 2 || shownSeat != -1)
            throw new Exception("join page focus");
        ArrangeScreens(screens.Seat, true);
        if (role != 1 || model["seat"] != 0 || shownSeat != 1)
            throw new Exception("follow local arrangement");
        Console.WriteLine(
            "PASS control center left/right forms, disabled trial before pairing and navigation"
        );
    }

    internal void VerifyPairedPanel()
    {
        Snapshot(5, "device-live.png");
        if (
            codeDevice.Visibility != Visibility.Visible
            || scanDevice.Visibility != Visibility.Collapsed
        )
            throw new Exception("active device list");
        OpenDevices(DeviceView.Code);
        Snapshot(-1, "paired14.png");
        if (
            !trial.IsEnabled
            || !wasPaired
            || copyLink.IsVisible
            || codeField.Text != link.Peer
            || lastShot.Text.IndexOf("17.2", StringComparison.Ordinal) < 0
                && lastShot.Text.IndexOf("17,2", StringComparison.Ordinal) < 0
        )
            throw new Exception("paired control center");
        string original = link.Invitation;
        ArrangeScreens(-1, false);
        if (
            !link.Paired
            || shownSeat != -1
            || link.Invitation != original
            || link.Seat != -1
            || model["seat"] != 2
        )
            throw new Exception("live card rearrangement");
        ArrangeScreens(1, false);
        if (!link.Paired || shownSeat != 1 || link.Invitation != original || link.Seat != 1)
            throw new Exception("live restore order");
        RefreshLink(true);
        if (trial.IsEnabled || !lastShot.Text.Contains("繼續雪景"))
            throw new Exception("paused pairing hint");
    }

    internal void VerifyWaitingPanel()
    {
        SelectPage(5);
        OpenDevices(DeviceView.Code);
        string initial = link.Invitation;
        string address = "10.23.45.67";
        string invitation = address + "/" + SnowLink.FormatKey(SnowLink.NewKey());
        foreach (
            var value in new[]
            {
                address,
                invitation,
                invitation.Substring(0, 20),
                invitation.Substring(0, 20) + address,
                "  " + invitation + "  ",
            }
        )
        {
            peerField.Clear();
            peerField.Text = value;
            if (
                SnowLink.PeerAddress(value).ToString() != address
                || peerField.Text != address
                || link.Invitation != initial
                || !link.Running
                || link.Paired
                || !rightRole.IsEnabled
            )
                throw new Exception("optional IP field");
        }
        foreach (
            var bad in new[] { "", "right/ABC", "203.0.113.50/ABC", "10.2.3.999", "127.0.0.1" }
        )
        {
            bool refused = false;
            try
            {
                SnowLink.PeerAddress(bad);
            }
            catch (ArgumentException)
            {
                refused = true;
            }
            if (!refused)
                throw new Exception("invalid peer address");
        }
        peerField.Clear();
        foreach (char c in invitation)
            peerField.AppendText(c.ToString());
        if (peerField.Text != invitation)
            throw new Exception("manual peer entry");
        ExtractPeerIP();
        if (peerField.Text != address || !extractedAddress)
            throw new Exception("manual IP extraction");
        // Never put a real invitation into a documentation snapshot.
        codeField.Text = "192.0.2.12/XXXX-XXXX-XXXX-XXXX-XXXX";
        peerField.Text = "192.0.2.13";
        RefreshLink(true);
        if (!linkStatus.Text.Contains("雪景暫停"))
            throw new Exception("waiting paused hint");
        RefreshLink(false);
        Snapshot(-1, "waiting14.png");
        SetRole(-1);
        if (
            link.Running
            || role != -1
            || codeField.IsReadOnly
            || codeField.Text.Length != 0
            || peerField.Text.Length != 0
        )
            throw new Exception("role change while waiting");
        Console.WriteLine(
            "PASS optional peer IP, full and truncated invitations, invalid address rejection, paused hint and role change"
        );
    }

    internal void VerifyTiltControls()
    {
        SelectPage(3);
        if (model.Is("motion") || manualTilt.IsEnabled)
            throw new Exception("motion default");
        var old = tiltInput;
        tiltInput = new MotionInput(false);
        model.Set("motion", 1);
        tiltInput.Enable(true, 1);
        SyncMode();
        if (!manualTilt.IsEnabled || !weatherRows["sensitivity"].IsEnabled)
            throw new Exception("manual controls disabled");
        tiltSlider.Value = 18;
        if (tiltInput.ReadFrame().side < .3)
            throw new Exception("tilt slider");
        Snapshot(3, "tilt16.png");
        tiltInput.Enable(false, 1);
        tiltInput = old;
        model.Reset(3);
        SelectPage(3);
        Console.WriteLine("PASS motion opt-in, manual fallback, slider and reset");
    }

    internal void VerifyWeatherControls()
    {
        SelectPage(2);
        foreach (string key in new[] { "sun", "water", "storm" })
            model.Set(key, 0);
        SyncMode();
        if (
            stormNow.IsEnabled
            || sunNow.IsEnabled
            || weatherRows["rise"].IsEnabled
            || weatherRows["alpha"].IsEnabled
            || weatherSwitches["water"].IsChecked != false
        )
            throw new Exception("disabled controls");
        model.Set("water", 1);
        SyncMode();
        if (!weatherRows["alpha"].IsEnabled || weatherRows["heat"].IsEnabled)
            throw new Exception("independent controls");
        SelectPage(1);
        if (weatherRows["powder"].IsEnabled || weatherRows["auto"].IsEnabled)
            throw new Exception("no automatic events");
        model.Set("sun", 1);
        SyncMode();
        if (!sunNow.IsEnabled || !weatherRows["auto"].IsEnabled || stormNow.IsEnabled)
            throw new Exception("sun only");
        model.Reset(-1);
        SelectPage(0);
        if (!stormNow.IsEnabled || !sunNow.IsEnabled || weatherSwitches["storm"].IsChecked != true)
            throw new Exception("restore weather");
        Console.WriteLine(
            "PASS control panel weather toggles, manual buttons and dependent sliders"
        );
    }
}
