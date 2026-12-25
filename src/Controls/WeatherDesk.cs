using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Controls = System.Windows.Controls;

// Fixed templates only. The preferences file contains bounded integers, never XAML.
sealed partial class WeatherDesk : Window
{
    const string ResourcesMarkup =
        @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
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

    static Brush Ink(string s)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
        b.Freeze();
        return b;
    }

    sealed class Landscape : FrameworkElement
    {
        public bool sunny,
            storm;

        static void Polygon(DrawingContext g, string fill, string path)
        {
            g.DrawGeometry(Ink(fill), null, Geometry.Parse(path));
        }

        protected override void OnRender(DrawingContext g)
        {
            g.PushTransform(new ScaleTransform(ActualWidth / 200, ActualHeight / 134));
            g.PushClip(new RectangleGeometry(new Rect(0, 0, 200, 134), 12, 12));
            var sky = new LinearGradientBrush(
                ((SolidColorBrush)Ink(sunny ? "#37547D" : "#1E355F")).Color,
                ((SolidColorBrush)Ink(sunny ? "#FFD69A" : "#75A6C9")).Color,
                90
            );
            g.DrawRectangle(sky, null, new Rect(0, 0, 200, 134));
            var ball = new Point(153, 34);
            g.DrawEllipse(
                new RadialGradientBrush(
                    sunny ? Color.FromArgb(194, 255, 201, 108) : Color.FromArgb(97, 164, 226, 255),
                    Colors.Transparent
                ),
                null,
                ball,
                46,
                46
            );
            g.DrawEllipse(Ink(sunny ? "#FFF2BD" : "#DEFAFF"), null, ball, 13, 13);
            Polygon(
                g,
                "#7298BC",
                "M0,85 L31,64 46,72 79,48 96,59 111,55 141,75 172,49 200,67 200,128 0,127 Z"
            );
            Polygon(
                g,
                "#CBECFA",
                "M43,75 L79,48 96,59 111,55 126,65 111,61 105,66 93,64 79,56 71,64 68,61 Z"
            );
            Polygon(g, "#38638C", "M0,93 L29,71 57,83 110,38 152,81 176,62 200,74 200,128 0,128 Z");
            Polygon(
                g,
                "#DFF4FC",
                "M57,83 L110,38 144,73 129,64 133,74 115,60 110,65 104,51 90,70 91,63 78,77 77,72 Z"
            );
            Polygon(
                g,
                "#608AB0",
                "M90,70 L104,51 110,65 115,60 133,74 108,66 111,72 105,69 103,61 Z"
            );
            Polygon(g, "#1B4263", "M0,78 L47,89 96,98 150,79 200,82 200,134 0,134 Z");
            Polygon(g, "#91C6DC", "M0,104 Q36,97 83,102 T200,101 L200,134 0,134 Z");
            Polygon(g, "#497DA4", "M0,111 Q70,104 111,108 T200,101 L200,134 0,134 Z");
            Polygon(
                g,
                "#B9E4F1",
                "M0,132 Q49,119 78,120 C165,120 151,113 103,112 Q83,108 157,105 Q119,109 137,110 C170,117 148,121 117,123 L93,134 Z"
            );
            for (int i = 0; i < 28; i++)
            {
                double x = (i * 47) % 200,
                    y = 113 - Math.Abs(x - 93) * .17 + 3 * Math.Cos(i),
                    s = (.27 + .6 * (i % 7) / 6) * Math.Abs(x - 96) / 62;
                if (s < .16)
                    continue;
                g.PushTransform(new TranslateTransform(x, y));
                g.PushTransform(new ScaleTransform(s, s));
                Polygon(
                    g,
                    i % 3 == 0 ? "#16344D" : "#102F49",
                    "M0,-27 L5,-15 3,-16 7,-8 4,-10 9,0 -9,0 -4,-10 -7,-8 -3,-16 -5,-15 Z"
                );
                Polygon(g, "#A8D6E7", "M0,-27 L2,-21 -1,-22 -4,-17 Z");
                g.Pop();
                g.Pop();
            }
            if (!sunny)
                for (int i = 0; i < (storm ? 48 : 23); i++)
                {
                    double x = 3 + ((i * 121.7) % 193),
                        y = 7 + ((i * 27.4) % 104);
                    if (x < 105 && y < 50)
                        continue;
                    if (storm)
                        g.DrawLine(
                            new Pen(Ink("#A6D9F6FF"), 1),
                            new Point(x, y),
                            new Point(x + 4, y - 3)
                        );
                    else
                        g.DrawEllipse(
                            Ink("#CDF0FCFF"),
                            null,
                            new Point(x, y),
                            .55 + i % 3 * .36,
                            .55 + i % 3 * .36
                        );
                }
            g.Pop();
            g.Pop();
        }
    }

    internal readonly Tuning model;
    readonly Action changed;
    readonly Action<string> action;
    readonly string[] titles =
    {
        UiLanguage.Text("飄雪與積雪"),
        UiLanguage.Text("暴風雪"),
        UiLanguage.Text("太陽與融水"),
        UiLanguage.Text("雪球物理"),
        UiLanguage.Text("三維模擬"),
        UiLanguage.Text("裝置連線"),
    };
    static readonly string[] icons =
    {
        "M10 1 V19 M2 5 L18 15 M2 15 L18 5 M7 3 L10 6 13 3 M7 17 L10 14 13 17 M2 9 L6 8 5 4 M15 16 L14 12 18 11 M2 11 L6 12 5 16 M15 4 L14 8 18 9",
        "M2 7 H10 A3 3 0 1 0 7 4 M1 11 H16 A2.5 2.5 0 1 0 14 7 M4 15 H11 A2 2 0 1 1 9 17",
        "M10 2 C8 6 3.5 9 3.5 13 A6.5 6.5 0 0 0 16.5 13 C16.5 9 12 6 10 2 Z M7 13 Q7 15 9 16",
        "M12 18 A6.2 6.2 0 1 0 12 5.6 A6.2 6.2 0 1 0 12 18 M9 11 Q9.5 9 11.5 9 M1 3 H8 M1 7 H4 M1 11 H2",
        "M10 1 L18 5.4 18 14.6 10 19 2 14.6 2 5.4 Z M2 5.4 L10 10 18 5.4 M10 10 V19",
        "M1 6 H8 V14 H1 Z M12 6 H19 V14 H12 Z M3 17 H6 M14 17 H17 M4 3 H16 L14 1 M16 3 L14 5",
        "M6 1 H14 Q16 1 16 3 V17 Q16 19 14 19 H6 Q4 19 4 17 V3 Q4 1 6 1 M8 4 H12 M9 16 H11",
    };
    readonly Controls.Button[] nav;
    readonly Controls.CheckBox modeSwitch = new Controls.CheckBox
    {
        VerticalAlignment = VerticalAlignment.Center,
    };
    Controls.CheckBox pageSwitch;
    public bool ShowVolumeStats
    {
        get { return page == 4 && WindowState != WindowState.Minimized; }
    }
    Controls.Button laboratory;
    readonly Controls.TextBlock particleCount = Text("3D", 11, "#84BFCA", false);
    readonly Controls.TextBlock current = Text(UiLanguage.Text("一般飄雪"), 17, "#F4FBFF", true);
    readonly Controls.TextBlock save = Text(
        UiLanguage.Text("設定會自動儲存"),
        12,
        "#91ABC2",
        false
    );
    readonly Controls.TextBlock heading = Text("", 22, "#F1F7FC", true);
    readonly Controls.StackPanel rows = new Controls.StackPanel();
    readonly Landscape land = new Landscape();
    readonly Controls.ScrollViewer scroller = new Controls.ScrollViewer();
    readonly Controls.Button pause = Button(UiLanguage.Text("暫停雪景"));
    readonly Controls.DockPanel root = new Controls.DockPanel();
    int page = -1;

    static Controls.TextBlock Text(string t, double size, string color, bool bold)
    {
        return new Controls.TextBlock
        {
            Text = t,
            FontSize = size,
            Foreground = Ink(color),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
    }

    static Controls.Button Button(string title)
    {
        var button = new Controls.Button
        {
            Content = title,
            Height = 34,
            FontSize = 13,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(button, title);
        return button;
    }

    static FrameworkElement NavSymbol(string data, string ink, double size)
    {
        var drawing = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Stroke = Ink(ink),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var cell = new Controls.Grid { Width = 22, Height = 22 };
        cell.Children.Add(drawing);
        return new Controls.Viewbox
        {
            Width = size,
            Height = size,
            Child = cell,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    static void DockIn(Controls.DockPanel parent, UIElement e, Controls.Dock side)
    {
        Controls.DockPanel.SetDock(e, side);
        parent.Children.Add(e);
    }

    static Controls.StackPanel Row()
    {
        return new Controls.StackPanel
        {
            Orientation = Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    static Controls.Border Line()
    {
        return new Controls.Border { Height = 1, Background = Ink("#23364B") };
    }

    static void NameControl(FrameworkElement control, string name, string note)
    {
        AutomationProperties.SetName(control, name);
        AutomationProperties.SetHelpText(control, note);
        control.ToolTip = note;
    }

    public WeatherDesk(
        Tuning settings,
        Action onChange,
        Action<string> onAction,
        SnowLink network = null,
        MotionInput input = null
    )
    {
        nav = new Controls.Button[titles.Length];
        model = settings;
        changed = onChange;
        action = onAction;
        tiltInput = input ?? new MotionInput();
        link = network;
        Title = UiLanguage.Text("Snowfall 控制中心");
        Background = Ink("#101C2C");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Microsoft JhengHei UI, Microsoft JhengHei, Segoe UI");
        FontSize = 14;
        UseLayoutRounding = true;
        var bounds = SystemParameters.WorkArea;
        Width = Math.Min(916, bounds.Width - 22);
        Height = Math.Min(622, bounds.Height - 20);
        MinWidth = Math.Min(760, Width);
        MinHeight = Math.Min(522, Height);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        System.Windows.Shell.WindowChrome.SetWindowChrome(
            this,
            new System.Windows.Shell.WindowChrome
            {
                CaptionHeight = 46,
                GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(5),
                CornerRadius = new CornerRadius(9),
                UseAeroCaptionButtons = false,
            }
        );
        root.Resources = (ResourceDictionary)
            System.Windows.Markup.XamlReader.Parse(ResourcesMarkup);
        root.Background = Background;
        root.SnapsToDevicePixels = true;
        root.SetValue(Controls.TextBlock.FontFamilyProperty, FontFamily);
        Content = root;
        var bar = new Controls.DockPanel { Background = Ink("#0C1726"), Height = 48 };
        var brand = Row();
        brand.Margin = new Thickness(19, 0, 0, 0);
        brand.Children.Add(NavSymbol(icons[0], "#78E0DF", 24));
        var word = Text("Snowfall", 18, "#F1FBFF", true);
        word.FontFamily = new FontFamily("Segoe UI");
        word.Margin = new Thickness(9, 0, 13, 1);
        brand.Children.Add(word);
        brand.Children.Add(Text(UiLanguage.Text("控制中心"), 13, "#93ACC4", false));
        var build = Text("v" + Boot.DisplayVersion, 11, "#82C9D1", true);
        build.ToolTip = UiLanguage.Text("3D 粒子模擬 100 Hz · 2D Aether.Physics2D 180 Hz");
        brand.Children.Add(
            new Controls.Border
            {
                Background = Ink("#15313E"),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2, 7, 3),
                Margin = new Thickness(11, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = build,
            }
        );
        var caps = Row();
        caps.Margin = new Thickness(0, 0, 7, 0);
        var language = Button(UiLanguage.English ? "繁中" : "English");
        language.Height = 28;
        language.Padding = new Thickness(10, 0, 10, 0);
        language.Margin = new Thickness(0, 0, 10, 0);
        language.ToolTip = "English / 繁體中文";
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(language, true);
        language.Click += delegate
        {
            action("language");
        };
        caps.Children.Add(language);
        var mode = Row();
        mode.Margin = new Thickness(6, 0, 19, 0);
        var modeTitle = Text(UiLanguage.Text("3D 模擬"), 13, "#D6E6F5", true);
        modeTitle.Margin = new Thickness(0, 0, 10, 0);
        mode.Children.Add(modeTitle);
        mode.Children.Add(modeSwitch);
        NameControl(
            modeSwitch,
            UiLanguage.Text("3D 模擬總開關"),
            UiLanguage.Text("關閉可切回 2D，繼續飄雪、滾球和融雪")
        );
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(modeSwitch, true);
        modeSwitch.Click += delegate
        {
            SetMode(modeSwitch.IsChecked == true);
        };
        caps.Children.Add(mode);
        caps.Children.Add(
            new Controls.Border
            {
                Width = 1,
                Height = 19,
                Margin = new Thickness(0, 0, 8, 0),
                Background = Ink("#2B415A"),
            }
        );
        foreach (string key in new[] { UiLanguage.Text("最小化"), UiLanguage.Text("關閉設定") })
        {
            bool minimize = key == UiLanguage.Text("最小化");
            var b = Button(key);
            b.Padding = new Thickness(0);
            b.Width = 43;
            b.Background = Brushes.Transparent;
            b.ToolTip = key;
            b.Content = NavSymbol(
                minimize ? "M4,10 H16" : "M4,4 L16,16 M4,16 L16,4",
                "#BBD1E3",
                18
            );
            b.Click += delegate
            {
                if (minimize)
                    WindowState = WindowState.Minimized;
                else
                    Close();
            };
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            caps.Children.Add(b);
        }
        DockIn(bar, caps, Controls.Dock.Right);
        bar.Children.Add(brand);
        DockIn(root, bar, Controls.Dock.Top);
        DockIn(root, Line(), Controls.Dock.Top);
        var side = new Controls.DockPanel
        {
            Width = 226,
            Background = Ink("#0D1827"),
            LastChildFill = false,
        };
        DockIn(root, side, Controls.Dock.Left);
        var hero = new Controls.Grid
        {
            Height = Height < 590 ? 95 : 125,
            Margin = new Thickness(15, 17, 15, 16),
        };
        hero.Children.Add(land);
        var title = new Controls.StackPanel
        {
            Margin = new Thickness(14, 12, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        title.Children.Add(Text(UiLanguage.Text("目前天氣"), 11, "#CEE4F4", false));
        current.Margin = new Thickness(0, 4, 0, 0);
        title.Children.Add(current);
        hero.Children.Add(title);
        DockIn(side, hero, Controls.Dock.Top);
        var bottom = new Controls.StackPanel { Margin = new Thickness(16, 6, 16, 20) };
        pause.Height = 35;
        pause.ToolTip = UiLanguage.Text(
            "暫停會清空雪景。未開啟連線服務時程式會退出，用快捷鍵或桌面捷徑重新開始。"
        );
        pause.Click += delegate
        {
            action("pause");
        };
        bottom.Children.Add(pause);
        bottom.Children.Add(ShortcutButton());
        DockIn(side, bottom, Controls.Dock.Bottom);
        for (int i = 0; i < nav.Length; i++)
        {
            int p = i;
            var btn = nav[i] = Button(titles[i]);
            btn.Height = Height < 590 ? 28 : 36;
            btn.FontSize = 14;
            btn.Margin = new Thickness(14, 2, 14, 2);
            btn.HorizontalContentAlignment = HorizontalAlignment.Left;
            btn.Click += delegate
            {
                SelectPage(p);
            };
            DockIn(side, btn, Controls.Dock.Top);
        }
        DockIn(
            root,
            new Controls.Border { Width = 1, Background = Ink("#203145") },
            Controls.Dock.Left
        );
        var area = new Controls.DockPanel { Margin = new Thickness(29, 0, 29, 0) };
        root.Children.Add(area);
        var cap = new Controls.DockPanel { Height = 73, LastChildFill = true };
        reset = Button(UiLanguage.Text("還原此頁"));
        reset.Background = Ink("#1D3046");
        reset.Foreground = Ink("#BFD5E7");
        reset.Click += delegate
        {
            model.Reset(page);
            changed();
            SelectPage(page);
        };
        DockIn(cap, reset, Controls.Dock.Right);
        DockIn(cap, linkStatus, Controls.Dock.Right);
        cap.Children.Add(heading);
        DockIn(area, cap, Controls.Dock.Top);
        laboratory = Button(UiLanguage.Text("開啟 3D 試驗場"));
        laboratory.Background = Ink("#12465A");
        laboratory.Foreground = Ink("#A3F5EE");
        laboratory.Margin = new Thickness(6, 0, 10, 0);
        laboratory.Click += delegate
        {
            action("lab");
        };
        cap.Children.Remove(heading);
        DockIn(cap, laboratory, Controls.Dock.Right);
        var labels = new Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(heading);
        labels.Children.Add(particleCount);
        cap.Children.Add(labels);
        DockIn(area, Line(), Controls.Dock.Top);
        BuildWeatherStrip();
        DockIn(area, weatherStrip, Controls.Dock.Top);
        var footer = new Controls.DockPanel { Height = 70 };
        var group = Row();
        int z = 0;
        foreach (string label in new[] { "飄雪", "暴風雪", "放晴" })
        {
            string name = UiLanguage.Text(label);
            var b = Button(name);
            b.Height = 36;
            if (z == 1)
                stormNow = b;
            if (z == 2)
                sunNow = b;
            b.Margin = new Thickness(7, 0, 0, 0);
            var face = Row();
            face.Children.Add(
                NavSymbol(z == 2 ? sunSymbol : icons[z], z == 2 ? "#FFDA8E" : "#93DDE8", 17)
            );
            var t = Text(name, 13, z == 2 ? "#FFE0A4" : "#CEEBF4", true);
            t.Margin = new Thickness(7, 0, 0, 0);
            face.Children.Add(t);
            b.Content = face;
            if (z == 2)
                b.Background = Ink("#40352C");
            b.Click += delegate
            {
                action(label);
            };
            group.Children.Add(b);
            z++;
        }
        DockIn(footer, group, Controls.Dock.Right);
        footer.Children.Add(save);
        DockIn(area, footer, Controls.Dock.Bottom);
        DockIn(area, Line(), Controls.Dock.Bottom);
        scroller.VerticalScrollBarVisibility = Controls.ScrollBarVisibility.Auto;
        scroller.HorizontalScrollBarVisibility = Controls.ScrollBarVisibility.Disabled;
        scroller.Content = rows;
        area.Children.Add(scroller);
        PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        SelectPage(0);
    }

    void AddSetting(Tuning.Option option)
    {
        var panel = new Controls.Grid
        {
            MinHeight = page == 0 ? 58 : 56,
            Margin = new Thickness(0, 0, 0, 0),
        };
        weatherRows[option.key] = panel;
        panel.ColumnDefinitions.Add(
            new Controls.ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) }
        );
        panel.ColumnDefinitions.Add(
            new Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
        );
        panel.ColumnDefinitions.Add(new Controls.ColumnDefinition { Width = new GridLength(96) });
        var desc = new Controls.StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 6, 16, 6),
        };
        if (
            model.Is("smooth3")
            && (option.key == "spacing" || option.key == "tank" || option.key == "loops")
        )
        {
            panel.IsEnabled = false;
            panel.Opacity = .52;
        }
        desc.Children.Add(Text(option.title, 14, "#E9F2FA", true));
        var desc2 = Text(option.hint, 12, "#96ADC4", false);
        desc2.Margin = new Thickness(0, 4, 0, 0);
        desc2.TextWrapping = TextWrapping.Wrap;
        desc.Children.Add(desc2);
        panel.Children.Add(desc);
        if (option.Toggle)
        {
            Controls.Grid.SetColumnSpan(desc, 2);
            var box = new Controls.CheckBox
            {
                IsChecked = model.Is(option.key),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 3, 0),
            };
            NameControl(box, option.title, option.hint);
            if (option.key == "volume")
            {
                pageSwitch = box;
                box.Click += delegate
                {
                    SetMode(box.IsChecked == true);
                };
            }
            else
                box.Click += delegate
                {
                    model.Set(option.key, box.IsChecked == true ? 1 : 0);
                    changed();
                    if (option.key == "motion" || option.key == "auto")
                        SyncMode();
                    if (option.key == "smooth3")
                        RefreshPage();
                };
            Controls.Grid.SetColumn(box, 2);
            panel.Children.Add(box);
        }
        else
        {
            var slider = new Controls.Slider
            {
                Minimum = option.min,
                Maximum = option.key == "spacing" && !panel.IsEnabled ? 12 : option.max,
                TickFrequency = option.step,
                SmallChange = option.step,
                LargeChange = option.step * 5,
                IsMoveToPointEnabled = true,
                IsSnapToTickEnabled = true,
                Value = model[option.key],
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (!panel.IsEnabled)
                slider.Value =
                    option.key == "spacing" ? DesktopPacing.Spacing(SystemParameters.WorkArea.Width)
                    : option.key == "tank" ? 36
                    : 2;
            var amount = Text(slider.Value + option.unit, 13, "#8FE4E2", true);
            amount.FontFamily = new FontFamily("Segoe UI, Microsoft JhengHei UI");
            amount.HorizontalAlignment = HorizontalAlignment.Center;
            var display = new Controls.Border
            {
                Background = Ink("#183444"),
                CornerRadius = new CornerRadius(6),
                Child = amount,
                Height = 29,
                Width = 79,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 2, 0),
            };
            NameControl(slider, option.title, option.hint);
            slider.ValueChanged += delegate
            {
                model.Set(option.key, (int)Math.Round(slider.Value));
                amount.Text = model[option.key] + option.unit;
                if (page == 2)
                    trajectory.InvalidateVisual();
                changed();
            };
            Controls.Grid.SetColumn(slider, 1);
            panel.Children.Add(slider);
            Controls.Grid.SetColumn(display, 2);
            panel.Children.Add(display);
        }
        rows.Children.Add(panel);
    }

    internal void RestoreNavigation(WeatherDesk old)
    {
        SelectPage(old.page);
        if (page == 5 && old.deviceView != DeviceView.Overview)
        {
            OpenDevices(old.deviceView);
            if (old.deviceView == DeviceView.Code && (link == null || !link.Running))
            {
                SetRole(old.role);
                codeField.Text = old.codeField.Text;
                peerField.Text = old.peerField.Text;
            }
        }
    }

    internal void SelectPage(int n)
    {
        page = n == 6 ? 5 : n;
        heading.Text = titles[page];
        if (n >= 5)
            SaveStatus(UiLanguage.Text("配對僅本次有效"));
        else if (save.Text == UiLanguage.Text("配對僅本次有效"))
            SaveStatus(UiLanguage.Text("設定會自動儲存"));
        reset.Visibility = page >= 5 ? Visibility.Collapsed : Visibility.Visible;
        linkStatus.Visibility = page == 5 ? Visibility.Visible : Visibility.Collapsed;
        laboratory.Visibility = particleCount.Visibility =
            page == 4 ? Visibility.Visible : Visibility.Collapsed;
        for (int k = 0; k < nav.Length; k++)
        {
            bool selected = k == page;
            nav[k].Background = selected ? Ink("#183949") : Brushes.Transparent;
            var view = Row();
            view.Children.Add(NavSymbol(icons[k], selected ? "#7CE3DB" : "#8FAEC7", 20));
            var t = Text(titles[k], 14, selected ? "#9EECE8" : "#B6CADD", selected);
            t.Margin = new Thickness(13, 0, 0, 0);
            view.Children.Add(t);
            nav[k].Content = view;
        }
        rows.Children.Clear();
        weatherRows.Clear();
        pageSwitch = null;
        weatherStrip.Visibility = page <= 2 ? Visibility.Visible : Visibility.Collapsed;
        if (page == 2)
            rows.Children.Add(trajectory);
        if (page == 5)
            OpenDevices(DeviceView.Overview);
        foreach (var option in Tuning.Options)
            if (option.page == page && !weatherSwitches.ContainsKey(option.key))
            {
                if (rows.Children.Count > 0)
                    rows.Children.Add(Line());
                AddSetting(option);
                if (option.key == "motion")
                    AddMotionControls();
            }
        scroller.ScrollToTop();
        SyncMode();
    }

    void SetMode(bool active)
    {
        model.Set("volume", active ? 1 : 0);
        SyncMode();
        changed();
    }

    public void SyncMode()
    {
        SyncWeather();
        MotionStatus();
        bool active = model.Is("volume");
        modeSwitch.IsChecked = active;
        if (pageSwitch != null)
            pageSwitch.IsChecked = active;
        laboratory.IsEnabled = active && !tiltPaused;
        laboratory.Opacity = laboratory.IsEnabled ? 1 : .48;
        if (!active)
            particleCount.Text = UiLanguage.Text("目前使用 2D，開啟 3D 後即可進入試驗場");
        else if (particleCount.Text.StartsWith(UiLanguage.Text("目前使用 2D")))
            particleCount.Text = UiLanguage.Text("3D 模擬已開啟");
    }

    public void RefreshPage()
    {
        SelectPage(page);
    }

    public void VolumeStatus(string status)
    {
        if (page == 4 && model.Is("volume") && particleCount.Text != status)
            particleCount.Text = status;
    }

    public void SaveStatus(string s)
    {
        save.Text = s;
        save.Foreground = Ink(s.Contains(UiLanguage.Text("無法")) ? "#FFB385" : "#9AB7CC");
    }

    public void State(string weather, bool paused)
    {
        if (tiltPaused != paused)
        {
            tiltPaused = paused;
            laboratory.IsEnabled = model.Is("volume") && !paused;
            laboratory.Opacity = laboratory.IsEnabled ? 1 : .48;
            MotionStatus();
        }
        var label = paused ? UiLanguage.Text("已暫停") : UiLanguage.Text(weather);
        if (label != current.Text)
        {
            current.Text = label;
            land.sunny = weather == "晴天" || weather == "日出" || weather == "日落";
            land.storm = weather == "暴風雪";
            land.InvalidateVisual();
        }
        string msg = paused ? UiLanguage.Text("繼續雪景") : UiLanguage.Text("暫停雪景");
        if ((string)pause.Content != msg)
        {
            pause.Content = msg;
            AutomationProperties.SetName(pause, msg);
        }
    }
}
