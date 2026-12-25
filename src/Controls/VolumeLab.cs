using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using Controls = System.Windows.Controls;

sealed partial class VolumeLab : Window
{
    static Brush ColorOf(string code)
    {
        var b = (Brush)new BrushConverter().ConvertFromInvariantString(code);
        b.Freeze();
        return b;
    }

    readonly Controls.TextBlock title = new Controls.TextBlock
    {
        FontSize = 19,
        FontWeight = FontWeights.SemiBold,
        Foreground = ColorOf("#EDFAFF"),
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly Controls.TextBlock status = new Controls.TextBlock
    {
        FontSize = 13,
        Foreground = ColorOf("#A4C2DA"),
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly DispatcherTimer tick = new DispatcherTimer
    {
        Interval = TimeSpan.FromMilliseconds(28),
    };
    readonly Volume3 sim;
    readonly Tuning tuning;
    readonly Controls.Image stage = new Controls.Image
    {
        Stretch = Stretch.Uniform,
        Cursor = System.Windows.Input.Cursors.SizeAll,
    };
    readonly Controls.DockPanel root = new Controls.DockPanel();
    readonly Controls.StackPanel actions = new Controls.StackPanel
    {
        Orientation = Controls.Orientation.Horizontal,
        VerticalAlignment = VerticalAlignment.Center,
    };

    internal Action RefreshLanguage;

    Controls.Button Button(string caption, Action action)
    {
        var b = new Controls.Button
        {
            Content = caption,
            Padding = new Thickness(12, 6, 12, 6),
            Background = ColorOf("#183945"),
            Foreground = ColorOf("#ADF6F2"),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(7, 0, 0, 0),
            FontSize = 13,
            Cursor = System.Windows.Input.Cursors.Hand,
            FontFamily = FontFamily,
        };
        AutomationProperties.SetName(b, caption);
        b.Click += delegate
        {
            action();
        };
        actions.Children.Add(b);
        return b;
    }

    double yaw = -.32,
        pitch = .58;
    bool paused,
        manual,
        heat,
        dirty = true;
    int instruction = 0;
    Point last;
    const double PracticePitch = .22;
    bool practice;
    readonly Action switchScene;
    int practiceGrab;
    Point hand = new Point(-999, -999);
    Vector offset;

    // The practice camera faces the X axis without yaw. Undo the uniform
    // letterbox and the native projection onto the centre of the snow bed.
    static Point PracticePoint(Point p, double width, double height)
    {
        double scale = .92 * Math.Min(width, height * 1008 / 567) / 372;
        if (scale <= 0)
            return new Point(-999, -999);
        double x = 186 + (p.X - width * .5) / scale;
        double y = 198 * .74 + (p.Y - height * .5) / (scale * Math.Cos(PracticePitch));
        return new Point(x, y > 198 && y < 208 ? 198 : y);
    }

    void PickPractice()
    {
        double nearest = double.NegativeInfinity;
        foreach (var q in sim.Balls)
        {
            var position = new Point(q.x, q.y + (q.z - 27) * Math.Tan(PracticePitch));
            if (q.z <= nearest || (position - hand).Length > q.r + 2)
                continue;
            practiceGrab = q.key;
            nearest = q.z;
            offset = new Point(q.x, q.y) - hand;
        }
    }

    void PracticeInput(ref Volume3.Frame frame)
    {
        frame.depth = 54;
        frame.mode = 2;
        frame.turn = 0;
        frame.pitch = (float)PracticePitch;
        if (paused)
            return;
        frame.x = (float)hand.X;
        frame.y = (float)hand.Y;
        frame.grab = practiceGrab;
        frame.dragX = (float)Math.Max(0, Math.Min(372, hand.X + offset.X));
        frame.dragY = (float)Math.Max(0, Math.Min(198, hand.Y + offset.Y));
    }

    Controls.Button heatButton;
    MotionFrame motion = MotionFrame.Level;

    public void Motion(MotionFrame m)
    {
        if (paused || WindowState == WindowState.Minimized)
            m.jolt = 0;
        else if (m.jolt == 0)
            m.jolt = motion.jolt;
        motion = m;
    }

    int lastWeather = -1;

    internal bool CanReclaim => sim.BuffersReleased || sim.Error != null;
    bool desktopSuspended;

    internal void SuspendDesktop(bool suspend)
    {
        desktopSuspended = suspend;
        sim.Suspend(suspend);
        stage.Source = sim.Image;
        dirty = true;
        if (suspend)
        {
            tick.Stop();
            stage.ReleaseMouseCapture();
            practiceGrab = 0;
            motion = MotionFrame.Level;
            status.Text = UiLanguage.Text("雪景已暫停");
        }
        else if (IsLoaded && WindowState != WindowState.Minimized)
            tick.Start();
        actions.IsEnabled = stage.IsEnabled = !suspend;
    }

    void Update()
    {
        if (desktopSuspended || WindowState == WindowState.Minimized)
            return;
        int enabled = tuning["sun"] + 2 * tuning["water"];
        if (enabled != lastWeather)
        {
            lastWeather = enabled;
            dirty = true;
            heatButton.IsEnabled = tuning.Is("sun");
            heatButton.Opacity = heatButton.IsEnabled ? 1 : .44;
            if (!heatButton.IsEnabled)
                heat = false;
        }
        var state = sim.Last;
        if (!manual)
        {
            yaw = .54 * Math.Sin(.55 * state.time - .66);
            pitch = .53 + .2 * Math.Sin(.69 * state.time - .5);
        }
        var frame = Volume3.Settings(tuning);
        if (tuning.Is("motion"))
            motion.Apply(ref frame);
        motion.jolt = 0;
        frame.reset = instruction | (heat ? 4 : 0);
        frame.turn = (float)yaw;
        frame.pitch = (float)pitch;
        frame.dt = paused ? 0 : .03f;
        frame.depth = 116;
        frame.mode = 1;
        frame.alpha = Math.Max(.35f, frame.alpha);
        if (practice)
            PracticeInput(ref frame);
        if (!paused || dirty || instruction != 0 || sim.Last.steps < 1)
        {
            dirty = false;
            instruction = 0;
            sim.Update(frame, new Volume3.Ledge[0]);
        }
        else
            sim.Receive();
        if (sim.Error != null)
        {
            title.Text = UiLanguage.Text("無法開啟三維模擬");
            status.Text = sim.Error;
            tick.Stop();
            return;
        }
        state = sim.Last;
        string phase =
            state.time < 2.1 ? UiLanguage.Text("撞擊與堆積")
            : state.time < 4.4 ? UiLanguage.Text("水流分岔")
            : state.time < 9.5 ? UiLanguage.Text("日照融雪")
            : UiLanguage.Text("兩端排水");
        if (!tuning.Is("water"))
            phase =
                state.time >= 4.4 && tuning.Is("sun")
                    ? UiLanguage.Text("日照融雪")
                    : UiLanguage.Text("雪粒碰撞");
        if (!tuning.Is("sun") && phase == UiLanguage.Text("日照融雪"))
            phase = UiLanguage.Text("雪與水");
        if (practice)
            phase = UiLanguage.Text("試滾雪球");
        if (heat)
            phase = tuning.Is("water")
                ? UiLanguage.Text("加熱與排水")
                : UiLanguage.Text("加熱融雪");
        title.Text = string.Format("{0}     {1:F2} s", phase, state.time);
        status.Text = string.Format(
            UiLanguage.Text("雪粒  {0:N0}      水粒  {1:N0}      球內  {2:N0}      已排出  {3:N0}"),
            state.snow,
            state.water,
            state.packed,
            state.west + state.east
        );
        if (!practice && state.time > 14 && state.live == 0 && !paused)
        {
            instruction = 1;
            heat = false;
        }
    }

    public VolumeLab(Tuning values)
    {
        tuning = values;
        sim = new Volume3(372, 198, 1008, 567, null, values.Is("smooth3"));
        Title = UiLanguage.Text("Snowfall  ·  3D 試驗場");
        Background = ColorOf("#0D1929");
        FontFamily = new FontFamily("Microsoft JhengHei UI, Microsoft JhengHei, Segoe UI");
        Width = Math.Min(1010, SystemParameters.WorkArea.Width - 24);
        Height = Math.Min(700, SystemParameters.WorkArea.Height - 22);
        MinWidth = Math.Min(765, Width);
        MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var header = new Controls.DockPanel { Margin = new Thickness(22, 0, 22, 0), Height = 62 };
        header.Children.Add(title);
        status.HorizontalAlignment = HorizontalAlignment.Right;
        header.Children.Add(status);
        Controls.DockPanel.SetDock(header, Controls.Dock.Top);
        root.Children.Add(header);
        root.Background = Background;
        var bar = new Controls.DockPanel { Margin = new Thickness(22, 0, 21, 0), Height = 65 };
        Controls.DockPanel.SetDock(actions, Controls.Dock.Right);
        bar.Children.Add(actions);
        Controls.Button pause = null,
            mode = null,
            rotate = null;
        var hint = new Controls.TextBlock
        {
            Text = UiLanguage.Text("拖曳畫面可從不同角度觀察"),
            FontSize = 13,
            Foreground = ColorOf("#96B3CE"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Action restart = delegate
        {
            heat = false;
            instruction = 1;
            paused = false;
            practiceGrab = 0;
            hand = new Point(-999, -999);
            pause.Content = UiLanguage.Text("暫停");
            AutomationProperties.SetName(pause, UiLanguage.Text("暫停"));
        };
        switchScene = delegate
        {
            practice = !practice;
            restart();
            mode.Content = practice ? UiLanguage.Text("回到水槽") : UiLanguage.Text("試滾雪球");
            AutomationProperties.SetName(mode, (string)mode.Content);
            hint.Text = practice
                ? UiLanguage.Text("滑過雪面滾球，按住左鍵可拾起或拋出")
                : UiLanguage.Text("拖曳畫面可從不同角度觀察");
            rotate.Visibility = practice ? Visibility.Collapsed : Visibility.Visible;
            stage.Cursor = practice
                ? System.Windows.Input.Cursors.Hand
                : System.Windows.Input.Cursors.SizeAll;
        };
        mode = Button(UiLanguage.Text("試滾雪球"), switchScene);
        pause = Button(
            UiLanguage.Text("暫停"),
            delegate
            {
                paused = !paused;
                pause.Content = paused ? UiLanguage.Text("繼續") : UiLanguage.Text("暫停");
                AutomationProperties.SetName(pause, (string)pause.Content);
            }
        );
        Button(
            UiLanguage.Text("投雪球"),
            delegate
            {
                instruction |= 2;
                dirty = true;
            }
        );
        heatButton = Button(
            UiLanguage.Text("加速融雪"),
            delegate
            {
                heat = true;
                dirty = true;
            }
        );
        rotate = Button(
            UiLanguage.Text("自動視角"),
            delegate
            {
                manual = false;
                dirty = true;
            }
        );
        Button(UiLanguage.Text("重新開始"), restart);
        RefreshLanguage = delegate
        {
            Title = UiLanguage.Text("Snowfall  ·  3D 試驗場");
            string[] captions =
            {
                practice ? "回到水槽" : "試滾雪球",
                paused ? "繼續" : "暫停",
                "投雪球",
                "加速融雪",
                "自動視角",
                "重新開始",
            };
            for (int i = 0; i < captions.Length; i++)
            {
                var button = (Controls.Button)actions.Children[i];
                button.Content = UiLanguage.Text(captions[i]);
                AutomationProperties.SetName(button, (string)button.Content);
            }
            hint.Text = UiLanguage.Text(
                practice ? "滑過雪面滾球，按住左鍵可拾起或拋出" : "拖曳畫面可從不同角度觀察"
            );
        };
        bar.Children.Add(hint);
        Controls.DockPanel.SetDock(bar, Controls.Dock.Bottom);
        root.Children.Add(bar);
        stage.Source = sim.Image;
        stage.MouseLeftButtonDown += delegate(
            object sender,
            System.Windows.Input.MouseButtonEventArgs e
        )
        {
            if (practice)
            {
                if (paused)
                    return;
                hand = PracticePoint(e.GetPosition(stage), stage.ActualWidth, stage.ActualHeight);
                if (stage.CaptureMouse())
                    PickPractice();
                return;
            }
            manual = true;
            last = e.GetPosition(stage);
            stage.CaptureMouse();
        };
        stage.MouseMove += delegate(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (practice)
            {
                hand = PracticePoint(e.GetPosition(stage), stage.ActualWidth, stage.ActualHeight);
                return;
            }
            if (!stage.IsMouseCaptured)
                return;
            var point = e.GetPosition(stage);
            yaw += (point.X - last.X) * .008;
            pitch = Math.Max(.19, Math.Min(1.34, pitch + (point.Y - last.Y) * .006));
            last = point;
            dirty = true;
        };
        stage.MouseLeave += delegate
        {
            if (!stage.IsMouseCaptured)
                hand = new Point(-999, -999);
        };
        stage.LostMouseCapture += delegate
        {
            practiceGrab = 0;
            hand = new Point(-999, -999);
        };
        stage.MouseLeftButtonUp += delegate
        {
            stage.ReleaseMouseCapture();
        };
        root.Children.Add(stage);
        Content = root;
        tick.Tick += delegate
        {
            Update();
        };
        Loaded += delegate
        {
            if (!desktopSuspended)
                tick.Start();
        };
        StateChanged += delegate
        {
            if (desktopSuspended || WindowState == WindowState.Minimized)
                tick.Stop();
            else if (IsLoaded)
                tick.Start();
        };
        Closed += delegate
        {
            tick.Stop();
            sim.Dispose();
        };
    }
}
