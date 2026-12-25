using System;
using System.Windows;
using System.Windows.Media;
using Controls = System.Windows.Controls;

// The desktop is a local horizon. The dial in the control panel and the
// two simulation modes share this projection of a compressed solar day.
internal struct SolarPath
{
    public Point position;
    public double heat,
        low,
        visibility,
        grazing;

    static double Ramp(double x)
    {
        x = Math.Max(0, Math.Min(1, x));
        return x * x * (3 - 2 * x);
    }

    public static SolarPath At(
        Tuning options,
        double width,
        double height,
        double radius,
        double fraction
    )
    {
        double t = Math.Max(0, Math.Min(1, fraction));
        double lift = t == 1 ? 0 : Math.Sin(Math.PI * t);
        // Project a semicircle with a small linear term so rising and
        // setting bodies still have some horizontal motion near the horizon.
        double progress = .28 * t + .36 * (1 - Math.Cos(Math.PI * t));
        double x =
            width * (options.Scale("rise") * (1 - progress) + options.Scale("set") * progress);
        double above =
            lift * (Math.Min(height - radius - 2, height * options.Scale("noon")) + radius)
            - radius;
        double altitude = Math.Max(0, above / height);
        return new SolarPath
        {
            position = new Point(x, height - above),
            // Direct light reaches the nearby snow as the first sliver
            // clears the horizon. Broad daylight takes longer to develop.
            visibility = Ramp(lift / .063),
            grazing = Ramp(lift / .031) * (1 - Ramp(altitude / .43)),
            low = 1 - Ramp(altitude / .64),
            heat = Ramp(lift / .25) * (.78 + .22 * lift),
        };
    }
}

// Cached optical layers keep the animation lightweight. The edge of the
// photosphere is darker than its centre, with a warmer lower limb in haze.
internal sealed class SolarLight
{
    readonly Brush corona,
        disc,
        air,
        horizon,
        veil;
    public readonly Brush snow;
    public readonly Pen reflection;
    static readonly SolarLight[] tones = new SolarLight[49];

    static Color Blend(Color a, Color b, double t)
    {
        return Color.FromArgb(
            (byte)(a.A + (b.A - a.A) * t),
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t)
        );
    }

    static Brush Radial(Color baseColor, params double[] stops)
    {
        var b = new RadialGradientBrush();
        for (int i = 0; i < stops.Length; i += 2)
        {
            Color c = baseColor;
            c.A = (byte)stops[i + 1];
            b.GradientStops.Add(new GradientStop(c, stops[i]));
        }
        b.Freeze();
        return b;
    }

    SolarLight(double low)
    {
        Color centre = Blend(Color.FromRgb(255, 255, 252), Color.FromRgb(255, 244, 184), low);
        Color body = Blend(Color.FromRgb(255, 253, 224), Color.FromRgb(255, 201, 103), low);
        Color limb = Blend(Color.FromRgb(255, 226, 151), Color.FromRgb(255, 127, 51), low);
        Color scatter = Blend(Color.FromRgb(255, 237, 181), Color.FromRgb(255, 125, 56), low);
        var surface = new RadialGradientBrush
        {
            Center = new Point(.5, .5),
            GradientOrigin = new Point(.5, .5 - .16 * low),
        };
        surface.GradientStops.Add(new GradientStop(centre, 0));
        surface.GradientStops.Add(new GradientStop(Blend(centre, body, .6), .62));
        surface.GradientStops.Add(new GradientStop(body, .9));
        surface.GradientStops.Add(new GradientStop(limb, 1));
        surface.Freeze();
        disc = surface;
        air = Radial(scatter, 0, 98, .15, 54, .34, 27, .66, 8, 1, 0);
        corona = Radial(body, 0, 230, .29, 218, .33, 140, .39, 82, .51, 36, .76, 8, 1, 0);
        horizon = Radial(scatter, 0, 98, .21, 70, .54, 21, 1, 0);
        veil = new LinearGradientBrush(
            Color.FromArgb(0, 255, 122, 38),
            Color.FromArgb((byte)(120 * low), 255, 84, 30),
            90
        );
        veil.Freeze();
        snow = Radial(scatter, 0, 48 + low * 82, .35, 29 + low * 41, 1, 0);
        var ink = new SolidColorBrush(
            Blend(Color.FromArgb(216, 255, 250, 222), Color.FromArgb(235, 255, 189, 85), low)
        );
        reflection = new Pen(ink, 1.25);
        reflection.Freeze();
    }

    public static SolarLight Get(double low)
    {
        int i = (int)Math.Round(low * (tones.Length - 1));
        return tones[i] ?? (tones[i] = new SolarLight(i / (double)(tones.Length - 1)));
    }

    public void Paint(DrawingContext g, SolarPath sky, double r)
    {
        if (sky.visibility <= 0)
            return;
        Point p = sky.position;
        double low = sky.low;
        double ry = r * (1 - .072 * low * low);
        g.PushOpacity(sky.visibility);
        if (low > .005)
        {
            g.PushOpacity(low);
            g.DrawEllipse(horizon, null, new Point(p.X, p.Y + r * .55), r * 17, r * 3.9);
            g.Pop();
        }
        g.DrawEllipse(air, null, p, r * (9.4 + low * 1.8), r * 9.4);
        g.DrawEllipse(corona, null, p, r * 3.15, ry * 3.15);
        g.DrawEllipse(disc, null, p, r, ry);
        if (low > .005)
            g.DrawEllipse(veil, null, p, r, ry);
        g.Pop();
    }
}

sealed partial class WeatherDesk
{
    readonly Controls.Grid weatherStrip = new Controls.Grid { Height = 59 };
    readonly System.Collections.Generic.Dictionary<string, Controls.CheckBox> weatherSwitches =
        new System.Collections.Generic.Dictionary<string, Controls.CheckBox>();
    readonly System.Collections.Generic.Dictionary<string, Controls.Grid> weatherRows =
        new System.Collections.Generic.Dictionary<string, Controls.Grid>();
    Controls.Button stormNow,
        sunNow;
    SolarDiagram trajectory;
    const string sunSymbol =
        "M10 0 V2 M10 18 V20 M0 10 H2 M18 10 H20 M3 3 L4.5 4.5 M15.5 15.5 L17 17 M3 17 L4.5 15.5 M15.5 4.5 L17 3 M10 5 A5 5 0 1 0 10 15 A5 5 0 1 0 10 5";

    void BuildWeatherStrip()
    {
        trajectory = new SolarDiagram(model);
        int column = 0;
        foreach (string key in new[] { "sun", "water", "storm" })
        {
            var option = Array.Find(Tuning.Options, t => t.key == key);
            weatherStrip.ColumnDefinitions.Add(new Controls.ColumnDefinition());
            var strip = new Controls.DockPanel { Margin = new Thickness(11, 0, 10, 0) };
            var toggle = new Controls.CheckBox { VerticalAlignment = VerticalAlignment.Center };
            weatherSwitches.Add(key, toggle);
            NameControl(toggle, option.title, option.hint);
            toggle.Click += delegate
            {
                model.Set(option.key, toggle.IsChecked == true ? 1 : 0);
                SyncWeather();
                changed();
            };
            DockIn(strip, toggle, Controls.Dock.Right);
            var icon = NavSymbol(
                key == "sun" ? sunSymbol
                    : key == "water" ? icons[2]
                    : icons[1],
                key == "sun" ? "#FFD288" : "#87DDEC",
                17
            );
            icon.VerticalAlignment = VerticalAlignment.Center;
            DockIn(strip, icon, Controls.Dock.Left);
            var title = Text(option.title, 13, "#E0EFF9", true);
            title.Margin = new Thickness(8, 0, 0, 0);
            strip.Children.Add(title);
            var card = new Controls.Border
            {
                CornerRadius = new CornerRadius(8),
                Height = 39,
                Background = Ink("#1A3046"),
                Margin = new Thickness(column == 0 ? 0 : 4, 0, column == 2 ? 0 : 4, 0),
                Child = strip,
                ToolTip = option.hint,
            };
            Controls.Grid.SetColumn(card, column++);
            weatherStrip.Children.Add(card);
        }
    }

    static void EnabledStyle(UIElement control, bool enabled)
    {
        control.IsEnabled = enabled;
        control.Opacity = enabled ? 1 : .43;
    }

    void SyncWeather()
    {
        bool sun = model.Is("sun"),
            storm = model.Is("storm"),
            water = model.Is("water");
        foreach (var entry in weatherSwitches)
            entry.Value.IsChecked = model.Is(entry.Key);
        EnabledStyle(stormNow, storm);
        EnabledStyle(sunNow, sun);
        stormNow.ToolTip = storm
            ? UiLanguage.Text("立即刮起暴風雪")
            : UiLanguage.Text("先開啟暴風雪開關");
        sunNow.ToolTip = sun
            ? UiLanguage.Text("從日出開始放晴")
            : UiLanguage.Text("先開啟太陽開關");
        trajectory.Opacity = sun ? 1 : .42;
        foreach (var control in weatherRows)
        {
            switch (control.Key)
            {
                case "rise":
                case "set":
                case "noon":
                case "day":
                case "thaw":
                case "heat":
                    EnabledStyle(control.Value, sun);
                    break;
                case "drops":
                case "flow":
                case "depth":
                case "alpha":
                case "viscosity":
                    EnabledStyle(control.Value, water);
                    break;
                case "stormTime":
                case "wind":
                case "powder":
                case "width":
                case "strong":
                    EnabledStyle(control.Value, storm);
                    break;
                case "calm":
                    EnabledStyle(control.Value, (sun || storm) && model.Is("auto"));
                    break;
                case "auto":
                    EnabledStyle(control.Value, sun || storm);
                    break;
            }
        }
    }

    public void SunPosition(double progress)
    {
        if (page != 2 || WindowState == WindowState.Minimized)
            return;
        if (Math.Abs(progress - trajectory.marker) < .003)
            return;
        trajectory.marker = progress;
        trajectory.InvalidateVisual();
    }

    sealed class SolarDiagram : FrameworkElement
    {
        readonly Tuning source;
        public double marker = -1;

        public SolarDiagram(Tuning values)
        {
            source = values;
            Height = 112;
            Margin = new Thickness(0, 2, 3, 9);
            NameControl(
                this,
                UiLanguage.Text("日照路徑預覽"),
                UiLanguage.Text("位置以螢幕左緣為起點。調整日出與日落位置可改變方向。")
            );
        }

        void Label(DrawingContext g, string s, double x, double y, Brush tone)
        {
            var font = new Typeface(
                new FontFamily("Microsoft JhengHei UI"),
                FontStyles.Normal,
                FontWeights.SemiBold,
                FontStretches.Normal
            );
            var t = new FormattedText(
                s,
                System.Globalization.CultureInfo.GetCultureInfo("zh-TW"),
                FlowDirection.LeftToRight,
                font,
                11.5,
                tone,
                VisualTreeHelper.GetDpi(this).PixelsPerDip
            );
            g.DrawText(t, new Point(x - t.Width * .5, y));
        }

        protected override void OnRender(DrawingContext g)
        {
            double width = ActualWidth,
                height = ActualHeight,
                span = width - 42,
                baseY = height - 27;
            if (span <= 60 || baseY <= 10)
                return;
            g.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), 10, 10));
            var sky = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
            };
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(18, 37, 64), 0));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(47, 80, 112), .44));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(205, 135, 103), .79));
            g.DrawRectangle(sky, null, new Rect(0, 0, width, height));
            var horizon = Ink("#FFBD82");
            var pale = Ink("#FFF4CC");
            int delta = source["set"] - source["rise"];
            double x0 = 21 + span * source.Scale("rise"),
                x1 = 21 + span * source.Scale("set");
            var blush = new RadialGradientBrush(
                Color.FromArgb(220, 255, 214, 143),
                Color.FromArgb(0, 255, 145, 75)
            );
            foreach (double x in new[] { x0, x1 })
                g.DrawEllipse(blush, null, new Point(x, baseY), 100, 44);
            DrawRidges(g, width, baseY);
            var point = new Func<double, Point>(
                delegate(double t)
                {
                    var p = SolarPath.At(source, span, baseY - 9, 0, t).position;
                    return new Point(21 + p.X, 9 + p.Y);
                }
            );
            var track = new StreamGeometry();
            using (var c = track.Open())
            {
                c.BeginFigure(point(0), false, false);
                for (int i = 1; i <= 64; i++)
                    c.LineTo(point(i / 64.0), true, true);
            }
            var line = new Pen(pale, 1.25)
            {
                DashStyle = new DashStyle(new double[] { 3.5, 3 }, 0),
            };
            g.DrawGeometry(null, line, track);
            var fixedPoint = point(.5);
            var spot = marker >= 0 ? marker : .5;
            var sample = SolarPath.At(source, span, baseY - 9, 0, spot);
            sample.position = point(spot);
            SolarLight.Get(sample.low).Paint(g, sample, 7);
            if (Math.Abs(delta) > 25)
            {
                var arrow = point(.72);
                var dir = point(.73) - arrow;
                dir.Normalize();
                var side = new Vector(-dir.Y, dir.X);
                g.DrawLine(new Pen(pale, 1.6), arrow - dir * 6 - side * 3.5, arrow);
                g.DrawLine(new Pen(pale, 1.6), arrow - dir * 6 + side * 3.5, arrow);
            }
            g.DrawRectangle(Ink("#14263B"), null, new Rect(0, baseY, width, height - baseY));
            foreach (double x in new[] { x0, x1 })
                g.DrawEllipse(horizon, new Pen(Ink("#352C33"), 1), new Point(x, baseY), 3.6, 3.6);
            if (Math.Abs(x0 - x1) > 95)
            {
                Label(g, UiLanguage.Text("日出"), x0, baseY + 6, horizon);
                Label(g, UiLanguage.Text("正午"), fixedPoint.X, baseY + 6, pale);
                Label(g, UiLanguage.Text("日落"), x1, baseY + 6, horizon);
            }
            else
                Label(
                    g,
                    delta == 0 ? UiLanguage.Text("垂直升降")
                        : delta > 0 ? UiLanguage.Text("日出  →  日落")
                        : UiLanguage.Text("日落  ←  日出"),
                    Math.Max(58, Math.Min(width - 58, fixedPoint.X)),
                    baseY + 6,
                    pale
                );
            g.Pop();
        }

        static void DrawRidges(DrawingContext g, double width, double baseY)
        {
            var far = Ink("#475B76");
            var near = Ink("#253D55");
            for (int row = 0; row < 2; row++)
            {
                var ridge = new StreamGeometry();
                using (var c = ridge.Open())
                {
                    c.BeginFigure(new Point(0, baseY + 1), true, true);
                    for (int i = 0; i <= 75; i++)
                    {
                        double v = i * .083;
                        double z =
                            7
                            + 4 * Math.Sin(v * 4 + row * 2)
                            + 2.4 * Math.Sin(v * 9.5 + row)
                            + Math.Cos(v * 29 + row);
                        c.LineTo(
                            new Point(i * width / 75, baseY - z * (row == 0 ? 1.4 : .68)),
                            true,
                            false
                        );
                    }
                    c.LineTo(new Point(width, baseY + 1), true, false);
                }
                g.DrawGeometry(row == 0 ? far : near, null, ridge);
            }
        }
    }
}
