using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

class DesktopOverlay : Window
{
    readonly SnowLink network = new SnowLink();
    double linkRefresh;

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int n);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr h, int n, int value);

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);

    readonly DispatcherTimer timer = new DispatcherTimer();
    readonly WinForms.NotifyIcon tray = new WinForms.NotifyIcon();
    readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
    readonly TaskPreview taskPreview = new TaskPreview();
    double scan;
    IntPtr movingWindow;

    void PositionSnow()
    {
        var moving =
            settings.Is("shakeWindow") && drift.Held == null ? WindowFlick.Dragged() : IntPtr.Zero;
        if (moving != movingWindow || watch.Elapsed.TotalSeconds >= scan)
        {
            movingWindow = moving;
            var panes = Pane.Read(this, panel);
            var tip = taskPreview.Current;
            if (tip != null && !panes.Exists(p => p.preview))
            {
                var box = new Rect(
                    PointFromScreen(tip.bounds.TopLeft),
                    PointFromScreen(tip.bounds.BottomRight)
                );
                panes.Insert(
                    0,
                    new Pane
                    {
                        id = tip.id,
                        preview = true,
                        bounds = box,
                    }
                );
            }
            drift.Windows(panes, moving, watch.Elapsed.TotalSeconds);
            scan = watch.Elapsed.TotalSeconds + (moving == IntPtr.Zero ? .064 : .014);
        }
    }

    Drift drift;
    double previous;
    Rect area;
    bool paused;
    byte lastWeather;
    readonly DesktopPacing pacing = new DesktopPacing();
    double reclaimAt = double.PositiveInfinity;

    internal static bool MayExitStandby(bool pc, bool phone, double pendingSave) =>
        !pc && !phone && double.IsPositiveInfinity(pendingSave);

    internal static void ReclaimIdleFrames()
    {
        // One collection per sustained pause, after WPF has retired the old
        // frame and the solver has relinquished its large pixel arrays.
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System
            .Runtime
            .GCLargeObjectHeapCompactionMode
            .CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
    }

    readonly Window grip = new Window
    {
        Title = "Snowball",
        AllowsTransparency = true,
        WindowStyle = WindowStyle.None,
        ResizeMode = ResizeMode.NoResize,
        ShowInTaskbar = false,
        ShowActivated = false,
        Focusable = false,
        Topmost = true,
        Background = Brushes.Transparent,
        Cursor = System.Windows.Input.Cursors.Hand,
    };
    double stamp;

    Point Pointer()
    {
        var p = WinForms.Cursor.Position;
        return PointFromScreen(new Point(p.X, p.Y));
    }

    void SetupGrip()
    {
        grip.Content = new System.Windows.Shapes.Ellipse
        {
            Fill = new SolidColorBrush(Color.FromArgb(8, 255, 255, 255)),
        };
        grip.SourceInitialized += delegate
        {
            var hwnd = new WindowInteropHelper(grip).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000080);
            HwndSource
                .FromHwnd(hwnd)
                .AddHook(
                    delegate(IntPtr h, int msg, IntPtr a, IntPtr b, ref bool handled)
                    {
                        if (msg == 33)
                        {
                            handled = true;
                            return new IntPtr(3);
                        }
                        return IntPtr.Zero;
                    }
                );
        };
        grip.MouseLeftButtonDown += delegate
        {
            Point p = Pointer();
            var q = drift?.Hit(p);
            if (q != null && grip.CaptureMouse())
            {
                drift.Grab(q, p);
                stamp = watch.Elapsed.TotalSeconds;
            }
        };
        grip.MouseMove += delegate
        {
            Sample();
        };
        grip.MouseLeftButtonUp += delegate
        {
            Sample();
            drift?.Release();
            grip.ReleaseMouseCapture();
            grip.Hide();
        };
        grip.LostMouseCapture += delegate
        {
            drift?.Release();
        };
    }

    void Sample()
    {
        double now = watch.Elapsed.TotalSeconds;
        if (drift?.Held != null && now - stamp >= .004)
        {
            drift.Drag(Pointer(), now - stamp);
            stamp = now;
        }
    }

    void Aim(Point p)
    {
        if (drift.Held != null)
        {
            Sample();
            return;
        }
        // The last bit can melt while the button is still down.
        if (grip.IsMouseCaptured)
        {
            grip.ReleaseMouseCapture();
            grip.Hide();
            return;
        }
        var q = drift.Hit(p);
        if (q == null || !play.Checked)
        {
            if (grip.IsVisible)
                grip.Hide();
            return;
        }
        grip.Width = grip.Height = q.r * 2;
        grip.Left = Left + q.x - q.r;
        grip.Top = Top + q.y - q.r;
        if (!grip.IsVisible)
            grip.Show();
    }

    readonly WinForms.ToolStripMenuItem play = new WinForms.ToolStripMenuItem("左鍵撿起雪球")
    {
        Checked = true,
        CheckOnClick = true,
    };
    readonly Tuning settings = Tuning.Read(Tuning.Location);
    readonly MotionInput motionInput = new MotionInput();
    WinForms.ToolStripMenuItem motionMenu;
    WinForms.ToolStripItem shakeMenu;
    WeatherDesk panel;
    VolumeLab lab;
    WinForms.ToolStripMenuItem pauseMenu,
        previewMenu,
        autoMenu,
        strongMenu,
        lightMenu,
        volumeMenu;
    WinForms.ToolStripItem sunnyNow,
        aimNow;
    readonly Dictionary<string, WinForms.ToolStripMenuItem> weatherMenus =
        new Dictionary<string, WinForms.ToolStripMenuItem>();
    double saveAt = double.PositiveInfinity;
    Rect clipped = Rect.Empty;

    void PublishSettings()
    {
        play.Checked = settings.Is("pickup");
        previewMenu.Checked = settings.Is("preview");
        taskPreview.Pause(paused || !previewMenu.Checked);
        autoMenu.Checked = settings.Is("auto");
        strongMenu.Checked = settings.Is("strong");
        foreach (var pair in weatherMenus)
            pair.Value.Checked = settings.Is(pair.Key);
        sunnyNow.Enabled = settings.Is("sun");
        aimNow.Enabled = strongMenu.Enabled = settings.Is("storm");
        lightMenu.Checked = settings["flakes"] == 32;
        volumeMenu.Checked = settings.Is("volume");
        motionMenu.Checked = settings.Is("motion");
        shakeMenu.Enabled = motionMenu.Checked && !paused;
        motionInput.Enable(shakeMenu.Enabled, settings.Scale("sensitivity"));
        if (!volumeMenu.Checked && lab != null)
            lab.Close();
        if (panel != null)
        {
            panel.SyncMode();
            panel.State(drift?.WeatherName ?? "", paused);
        }
        pauseMenu.Text = paused ? UiLanguage.Text("繼續飄雪") : UiLanguage.Text("暫停飄雪");
        if (!play.Checked)
        {
            drift?.Release();
            grip.Hide();
        }
    }

    void Changed()
    {
        bool switching = !paused && settings.Is("volume") != drift.InVolume;
        if (switching)
        {
            drift?.Release();
            if (grip.IsMouseCaptured)
                grip.ReleaseMouseCapture();
            grip.Hide();
        }
        drift?.Configure();
        PublishSettings();
        saveAt = watch.Elapsed.TotalSeconds + .32;
        if (panel != null)
            panel.SaveStatus(UiLanguage.Text("已套用，正在儲存…"));
        if (switching)
            SaveNow();
    }

    void SaveNow()
    {
        if (double.IsPositiveInfinity(saveAt))
            return;
        bool ok = settings.Save(Tuning.Location);
        saveAt = ok ? double.PositiveInfinity : watch.Elapsed.TotalSeconds + 10;
        if (panel != null)
            panel.SaveStatus(
                ok ? UiLanguage.Text("設定已儲存") : UiLanguage.Text("無法儲存，稍後重試")
            );
    }

    void MenuChange(string key, int value)
    {
        settings.Set(key, value);
        Changed();
        if (panel != null)
            panel.RefreshPage();
    }

    void OpenDesk(int[] restore = null, bool pairing = false)
    {
        if (panel == null)
        {
            panel = new WeatherDesk(settings, Changed, Command, network, motionInput);
            if (pairing)
                panel.SelectPage(5);
            if (restore != null)
            {
                panel.ShowActivated = false;
                panel.SelectPage(restore[0]);
                Point p = PointFromScreen(new Point(restore[2], restore[3]));
                Point q = PointFromScreen(
                    new Point(restore[2] + restore[4], restore[3] + restore[5])
                );
                panel.WindowStartupLocation = WindowStartupLocation.Manual;
                panel.Left = Left + p.X;
                panel.Top = Top + p.Y;
                panel.Width = q.X - p.X;
                panel.Height = q.Y - p.Y;
            }
            panel.Closed += delegate
            {
                SaveNow();
                panel = null;
                if (paused)
                    reclaimAt = watch.Elapsed.TotalSeconds + 1;
            };
            panel.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                tray.Icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions()
            );
            panel.State(drift?.WeatherName ?? "", paused);
            panel.Show();
        }
        else
        {
            if (pairing)
                panel.SelectPage(5);
            if (panel.WindowState == WindowState.Minimized)
                panel.WindowState = WindowState.Normal;
            panel.Activate();
        }
    }

    void OverlayRendering(RenderMode mode)
    {
        var source = PresentationSource.FromVisual(this) as HwndSource;
        if (source?.CompositionTarget != null)
            source.CompositionTarget.RenderMode = mode;
    }

    void UpdateLanguage()
    {
        foreach (WinForms.ToolStripItem item in tray.ContextMenuStrip.Items)
            item.Text = UiLanguage.Text(item.Tag as string);
        pauseMenu.Text = UiLanguage.Text(paused ? "繼續飄雪" : "暫停飄雪");
        tray.Text = PauseShortcut.TrayText;
        lab?.RefreshLanguage();
    }

    void Command(string command)
    {
        if (command == "language" && panel != null)
        {
            var old = panel;
            settings.Set("english", UiLanguage.English ? 0 : 1);
            UiLanguage.English = settings.Is("english");
            saveAt = 0;
            old.Close();
            UpdateLanguage();
            OpenDesk();
            panel.Left = old.Left;
            panel.Top = old.Top;
            panel.Width = old.Width;
            panel.Height = old.Height;
            panel.RestoreNavigation(old);
            SaveNow();
            return;
        }
        if (
            (command == "放晴" && !settings.Is("sun"))
            || ((command == "暴風雪" || command == "aim") && !settings.Is("storm"))
        )
            return;
        if (command == "shortcut")
        {
            tray.Text = PauseShortcut.TrayText;
            return;
        }
        if (command == "trial" || command == "phoneTrial")
        {
            if (!paused)
                drift.LaunchTrial(command == "phoneTrial" ? network.Phone.Route : network.Route);
            return;
        }
        if (command == "lab")
        {
            if (paused || !settings.Is("volume") || !drift.InVolume)
                return;
            if (lab == null)
            {
                lab = new VolumeLab(settings);
                lab.Icon = panel.Icon;
                lab.Closed += delegate
                {
                    lab = null;
                };
                lab.Show();
            }
            else
            {
                if (lab.WindowState == WindowState.Minimized)
                    lab.WindowState = WindowState.Normal;
                lab.Activate();
            }
            return;
        }
        if (command == "pause")
        {
            paused = !paused;
            if (paused)
            {
                lastWeather = drift.MobileWeather;
                lab?.Close();
                drift.Hibernate(true);
            }
            else
            {
                OverlayRendering(RenderMode.Default);
                ResizeArea();
                scan = 0;
                movingWindow = IntPtr.Zero;
                pacing.Reset();
            }
            network.Phone.Tick(!paused, drift?.MobileWeather ?? lastWeather);
            network.Pump(!paused);
            timer.Interval = TimeSpan.FromMilliseconds(paused ? 100 : 16);
            PublishSettings();
            previous = watch.Elapsed.TotalSeconds;
            if (paused)
            {
                drift?.Release();
                if (grip.IsMouseCaptured)
                    grip.ReleaseMouseCapture();
                grip.Hide();
                drift.CloseVolume();
                Content = null;
                drift = null;
                SaveNow();
                Width = Height = 1;
                OverlayRendering(RenderMode.SoftwareOnly);
                UpdateLayout();
                Hide();
                reclaimAt = watch.Elapsed.TotalSeconds + 1;
            }
            else
            {
                reclaimAt = double.PositiveInfinity;
                Show();
            }
        }
        else
        {
            if (paused)
                Command("pause");
            if (command == "放晴")
                drift.StartSun();
            if (command == "飄雪")
                drift.StopWeather();
            if (command == "暴風雪")
                drift.StormHere();
            if (command == "aim")
                drift.TargetStorm();
        }
        if (panel != null)
            panel.State(drift?.WeatherName ?? "", paused);
    }

    void ProtectPanel()
    {
        Rect bounds = Rect.Empty;
        if (
            panel != null
            && panel.IsVisible
            && panel.WindowState != WindowState.Minimized
            && panel.IsActive
        )
        {
            var top = PointFromScreen(panel.PointToScreen(new Point()));
            bounds = new Rect(
                new Point(top.X, top.Y + 2),
                new Size(panel.ActualWidth, panel.ActualHeight - 2)
            );
        }
        if (clipped == bounds)
            return;
        clipped = bounds;
        drift.PanelMask = bounds.IsEmpty
            ? null
            : new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(0, 0, Width, Height)),
                new RectangleGeometry(bounds)
            );
    }

    void ResizeArea()
    {
        if (grip.IsVisible)
            grip.Hide();
        if (paused)
            return;
        drift?.CloseVolume();
        area = SystemParameters.WorkArea;
        Left = area.Left;
        Top = area.Top;
        Width = area.Width;
        double extra = Math.Max(0, SystemParameters.PrimaryScreenHeight - area.Bottom);
        Height = area.Height + extra;
        clipped = Rect.Empty;
        Content = drift = new Drift(Width, area.Height, settings, network) { OutletHeight = extra };
    }

    public DesktopOverlay(
        EventWaitHandle stop,
        EventWaitHandle toggleRequest,
        EventWaitHandle open,
        bool showPanel,
        int[] restore,
        EventWaitHandle connect,
        bool showLink
    )
    {
        UiLanguage.English = settings.Is("english");
        Title = "Snowfall";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        Focusable = false;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeArea();
        network.OnRemoteReorder = delegate(int seat)
        {
            settings.Set("seat", seat == 1 ? 1 : 2);
            saveAt = watch.Elapsed.TotalSeconds + .32;
        };
        SourceInitialized += delegate
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x080800A0);
            if ((GetWindowLong(hwnd, -20) & 0x080800A0) != 0x080800A0)
                throw new Exception("overlay style");
        };
        using (var bmp = new Drawing.Bitmap(32, 32))
        using (var graphics = Drawing.Graphics.FromImage(bmp))
        using (var pen = new Drawing.Pen(Drawing.Color.White, 2.4f))
        {
            graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.FillEllipse(Drawing.Brushes.SteelBlue, 0, 0, 32, 32);
            graphics.TranslateTransform(16, 16);
            for (int i = 0; i < 6; i++)
            {
                graphics.DrawLine(pen, 0, 0, 0, 13);
                graphics.DrawLines(
                    pen,
                    new[]
                    {
                        new Drawing.Point(-4, 7),
                        new Drawing.Point(0, 10),
                        new Drawing.Point(4, 7),
                    }
                );
                graphics.RotateTransform(60);
            }
            var handle = bmp.GetHicon();
            tray.Icon = (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone();
            DestroyIcon(handle);
        }
        SetupGrip();
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(
            "開啟雪景設定",
            null,
            delegate
            {
                OpenDesk();
            }
        );
        menu.Items.Add(
            "裝置連線",
            null,
            delegate
            {
                OpenDesk(null, true);
            }
        );
        volumeMenu = new WinForms.ToolStripMenuItem("3D 模擬") { CheckOnClick = true };
        volumeMenu.Click += delegate
        {
            MenuChange("volume", volumeMenu.Checked ? 1 : 0);
        };
        menu.Items.Add(volumeMenu);
        motionMenu = new WinForms.ToolStripMenuItem("重力控制") { CheckOnClick = true };
        motionMenu.Click += delegate
        {
            MenuChange("motion", motionMenu.Checked ? 1 : 0);
        };
        menu.Items.Add(motionMenu);
        shakeMenu = menu.Items.Add(
            "搖一下",
            null,
            delegate
            {
                motionInput.Shake();
            }
        );
        menu.Items.Add(new WinForms.ToolStripSeparator());
        previewMenu = new WinForms.ToolStripMenuItem("辨識工作列預覽邊緣") { CheckOnClick = true };
        previewMenu.Click += delegate
        {
            MenuChange("preview", previewMenu.Checked ? 1 : 0);
        };
        play.Click += delegate
        {
            MenuChange("pickup", play.Checked ? 1 : 0);
        };
        menu.Items.Add(play);
        menu.Items.Add(previewMenu);
        pauseMenu = new WinForms.ToolStripMenuItem("暫停飄雪");
        menu.Items.Add(pauseMenu);
        pauseMenu.Click += delegate
        {
            Command("pause");
        };
        tray.DoubleClick += delegate
        {
            OpenDesk();
        };
        lightMenu = new WinForms.ToolStripMenuItem("稀疏") { CheckOnClick = true };
        lightMenu.Click += delegate
        {
            MenuChange("flakes", lightMenu.Checked ? 32 : 84);
        };
        menu.Items.Add(lightMenu);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        foreach (string key in new[] { "sun", "water", "storm" })
        {
            var item = new WinForms.ToolStripMenuItem(
                key == "sun" ? "太陽"
                : key == "water" ? "融水"
                : "暴風雪"
            )
            {
                CheckOnClick = true,
            };
            weatherMenus.Add(key, item);
            menu.Items.Add(item);
            item.Click += delegate
            {
                MenuChange(key, item.Checked ? 1 : 0);
            };
        }
        autoMenu = new WinForms.ToolStripMenuItem("自動輪替天氣") { CheckOnClick = true };
        autoMenu.Click += delegate
        {
            MenuChange("auto", autoMenu.Checked ? 1 : 0);
        };
        menu.Items.Add(autoMenu);
        sunnyNow = menu.Items.Add(
            "立即放晴",
            null,
            delegate
            {
                Command("放晴");
            }
        );
        aimNow = menu.Items.Add(
            "在游標附近降暴雪（3 秒後）",
            null,
            delegate
            {
                Command("aim");
            }
        );
        strongMenu = new WinForms.ToolStripMenuItem("強烈暴風雪") { CheckOnClick = true };
        strongMenu.Click += delegate
        {
            MenuChange("strong", strongMenu.Checked ? 1 : 0);
        };
        menu.Items.Add(strongMenu);
        PublishSettings();
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(
            "重新鋪雪",
            null,
            delegate
            {
                ResizeArea();
            }
        );
        menu.Items.Add(
            "結束飄雪",
            null,
            delegate
            {
                Close();
            }
        );
        foreach (WinForms.ToolStripItem entry in menu.Items)
            entry.Tag = entry.Text;
        tray.ContextMenuStrip = menu;
        UpdateLanguage();
        tray.Visible = true;
        Closed += delegate
        {
            taskPreview.Stop();
            timer.Stop();
            motionInput.Enable(false, 1);
            drift?.CloseVolume();
            network.Phone.Dispose();
            network.Dispose();
            SaveNow();
            if (panel != null)
                panel.Close();
            if (lab != null)
                lab.Close();
            grip.Close();
            tray.Visible = false;
            tray.Icon.Dispose();
            tray.Dispose();
            menu.Dispose();
        };
        if (restore != null)
        {
            ContentRendered += delegate
            {
                if (restore == null)
                    return;
                var initial = restore;
                restore = null;
                if (initial[0] >= 0)
                    OpenDesk(initial);
                if (initial[1] == 1 && !paused)
                    Command("pause");
            };
        }
        else if (showPanel)
            Loaded += delegate
            {
                OpenDesk(null, showLink);
            };
        timer.Interval = TimeSpan.FromMilliseconds(16);
        timer.Tick += delegate
        {
            if (stop.WaitOne(0))
            {
                Close();
                return;
            }
            if (toggleRequest.WaitOne(0))
                Command("pause");
            if (open.WaitOne(0))
                OpenDesk();
            if (connect.WaitOne(0))
                OpenDesk(null, true);
            bool linked = network.Running || network.Phone.Running;
            if (linked)
            {
                network.Phone.Tick(!paused, drift?.MobileWeather ?? lastWeather);
                network.Pump(!paused);
            }
            if (
                panel != null
                && panel.IsVisible
                && panel.WindowState != WindowState.Minimized
                && watch.Elapsed.TotalSeconds >= linkRefresh
            )
            {
                panel.RefreshLink(paused);
                linkRefresh = watch.Elapsed.TotalSeconds + .18;
            }
            if (watch.Elapsed.TotalSeconds >= saveAt)
                SaveNow();
            if (paused)
            {
                if (
                    !linked
                    && double.IsPositiveInfinity(reclaimAt)
                    && double.IsPositiveInfinity(saveAt)
                )
                    reclaimAt = watch.Elapsed.TotalSeconds + 1;
                if (watch.Elapsed.TotalSeconds >= reclaimAt)
                {
                    reclaimAt = double.PositiveInfinity;
                    // Explorer can cold-start us from the shortcut without a resident host.
                    if (MayExitStandby(network.Running, network.Phone.Running, saveAt))
                    {
                        Close();
                        return;
                    }
                    ReclaimIdleFrames();
                }
                // Service the tray, shortcuts and existing peers without running the render clock.
                var idle = TimeSpan.FromMilliseconds(linked ? 100 : 300);
                if (timer.Interval != idle)
                    timer.Interval = idle;
                return;
            }
            if (panel != null && panel.ShowVolumeStats)
                panel.VolumeStatus(drift.VolumeLabel);
            if (area != SystemParameters.WorkArea)
                ResizeArea();
            PositionSnow();
            var p = WinForms.Cursor.Position;
            var m = PointFromScreen(new Point(p.X, p.Y));
            ProtectPanel();
            if (settings.Is("motion"))
            {
                var tilt = motionInput.ReadFrame();
                drift.Motion(tilt);
                if (lab != null)
                    lab.Motion(tilt);
                if (panel != null)
                    panel.MotionStatus();
            }
            if (drift.Held == null && clipped.Contains(m))
                m = new Point(-1000, -1000);
            double now = watch.Elapsed.TotalSeconds;
            if (drift.InVolume && drift.Held != null)
                Sample();
            var solver = drift.VolumeView.Solver;
            bool smooth = solver != null && solver.Reduced;
            bool interactive =
                smooth
                && pacing.Interacting(
                    now,
                    m,
                    drift.Held != null || movingWindow != IntPtr.Zero,
                    drift
                );
            if (smooth)
            {
                solver.DesktopManaged = true;
                solver.PaceBackground = !interactive;
            }
            drift.Step(Math.Max(.001, Math.Min(.08, now - previous)), m.X, m.Y);
            previous = now;
            Aim(m);
            network.Flush();
            if (panel != null)
            {
                panel.State(drift.WeatherName, false);
                panel.SunPosition(drift.DayProgress);
            }
            var interval = TimeSpan.FromMilliseconds(
                smooth && !interactive ? 40
                : drift.Active || movingWindow != IntPtr.Zero ? 15
                : 31
            );
            if (timer.Interval != interval)
                timer.Interval = interval;
        };
        new Thread(taskPreview.Run) { IsBackground = true }.Start();
        timer.Start();
    }

    [STAThread]
    public static void Main(string[] args)
    {
        SetProcessDPIAware();
        using (
            var connect = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                @"Local\Snowfall.Pair.14"
            )
        )
        using (
            var open = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                @"Local\Snowfall.Settings.3D"
            )
        )
        using (
            var toggleRequest = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                @"Local\Snowfall.Pause.3D"
            )
        )
        using (
            var stop = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                @"Local\Snowfall.Stop.3D"
            )
        )
        {
            if (args.Length > 0 && args[0] == "stop")
            {
                stop.Set();
                return;
            }
            bool toggle = args.Length > 0 && args[0] == "toggle";
            bool showLink = args.Length > 0 && args[0] == "control";
            bool showPanel = !toggle && (args.Length == 0 || args[0] == "settings" || showLink);
            bool first;
            using (var mutex = new Mutex(true, @"Local\Snowfall.Instance.3D", out first))
            {
                if (!first)
                {
                    if (toggle)
                        toggleRequest.Set();
                    else if (showLink)
                        connect.Set();
                    else if (showPanel)
                        open.Set();
                    return;
                }
                stop.Reset();
                open.Reset();
                connect.Reset();
                // A maintenance restart preserves a paused desktop and any
                // open settings page without changing future launch defaults.
                int[] restore = null;
                if (args.Length == 7 && args[0] == "restore")
                {
                    int[] values = new int[6];
                    bool ok = true;
                    for (int j = 0; j < 6; j++)
                        ok &= int.TryParse(args[j + 1], out values[j]);
                    if (
                        ok
                        && values[0] >= -1
                        && values[0] <= 6
                        && (values[1] == 0 || values[1] == 1)
                        && values[4] > 0
                        && values[4] < 32768
                        && values[5] > 0
                        && values[5] < 32768
                    )
                        restore = values;
                }
                new Application().Run(
                    new DesktopOverlay(
                        stop,
                        toggleRequest,
                        open,
                        showPanel,
                        restore,
                        connect,
                        showLink
                    )
                );
            }
        }
    }
}
