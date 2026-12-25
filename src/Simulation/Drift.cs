using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using static SnowPhysics;

// WPF composition root. The desktop samples the pointer once and presents
// either the planar scene or the latest volume frame on the same set of ledges.
internal sealed class Drift : FrameworkElement, ISurfaceMotion
{
    readonly double w;
    readonly double h;
    internal double SceneHeight => h;
    readonly ISnowballTransport link;
    internal readonly Tuning Settings;
    internal readonly SurfaceSet Surfaces;
    internal readonly Meltwater Water;
    internal readonly WeatherCycle Sky;
    internal readonly Precipitation Snowfall;
    internal readonly SceneRenderer Renderer;
    internal readonly PlanarScene Plane;
    internal readonly VolumeScene VolumeView;
    MotionFrame motion = MotionFrame.Level;
    public Geometry PanelMask { get; set; }

    public Drift(
        double width,
        double height,
        Tuning values = null,
        ISnowballTransport connection = null
    )
    {
        link = connection;
        w = width;
        h = height;
        Settings = values ?? new Tuning();
        // These two streams are shared deliberately. Changing the order of their
        // draws changes how snow settles and where fragments land after an impact.
        var random = new Random(125);
        var wind = new Random(726);
        var balls = new List<Snowball>();
        Surfaces = new SurfaceSet(
            w,
            h,
            Settings,
            this,
            FlingWindow,
            shelf => Plane.RemoveOn(shelf)
        );
        Water = new Meltwater(
            w,
            h,
            Settings,
            Surfaces.Floor,
            Surfaces.Edges,
            balls,
            Surfaces.Shown,
            () => Surfaces.Visible ? Surfaces.Rim : null,
            () => motion
        );
        Snowfall = new Precipitation(w, h, Settings, Surfaces, random, wind);
        Sky = new WeatherCycle(w, h, Settings, Water, wind, Snowfall.ClearStorm);
        Plane = new PlanarScene(w, h, Settings, link, Surfaces, balls, Sky, Water, random);
        Renderer = new SceneRenderer(w, h, Surfaces, Sky, Snowfall, Water, Plane);
        VolumeView = new VolumeScene(w, h, this, Settings, values != null, link, Surfaces, Sky);
        Configure();
    }

    public void Configure()
    {
        if (!Settings.Is("motion"))
            motion = MotionFrame.Level;
        Plane.Configure(Settings, motion);
        Water.Configure(Plane.GravityScale, Settings["flow"], Settings.Is("water"));
        Sky.Configure();
        Surfaces.Configure(Water);
        VolumeView.Configure(Plane.Gesture.Release);
    }

    public bool InVolume => VolumeView.InVolume;
    public string VolumeLabel => VolumeView.VolumeLabel;

    public void CloseVolume() => VolumeView.CloseVolume();

    public bool Active => InVolume || Sky.Gust > .01 || Sky.Thawing || Plane.Active;
    internal string WeatherName => Sky.WeatherName;
    internal byte MobileWeather => Sky.MobileWeather;
    public double DayProgress => Sky.DayProgress;

    public void StartSun() => Sky.StartSun();

    public void StopWeather() => Sky.StopWeather();

    internal void StormHere() => Sky.StormHere();

    public void TargetStorm() => Sky.TargetStorm();

    public double OutletHeight
    {
        get => Water.OutletHeight;
        set => Water.OutletHeight = value;
    }
    ISnowballPointer Pointer => InVolume ? (ISnowballPointer)VolumeView : Plane.Gesture;
    public Snowball Held => Pointer.Held;

    public Snowball Hit(Point p) => Pointer.Hit(p);

    public void Grab(Snowball q, Point p) => Pointer.Grab(q, p);

    public void Drag(Point p, double dt) => Pointer.Drag(p, dt);

    public void Release() => Pointer.Release();

    double ISurfaceMotion.Time => Sky.Phase;
    double ISurfaceMotion.Gravity => Gravity * Plane.GravityScale;
    IReadOnlyList<Snowball> ISurfaceMotion.Balls => Plane.Balls;

    void ISurfaceMotion.ReleaseSweep(Snowball q) => Plane.Gesture.ReleaseSweep(q);

    void ISurfaceMotion.Shed(double x, double y, double amount, double speed) =>
        Plane.Debris.Shed(x, y, amount, speed);

    public void Windows(List<Pane> panes, IntPtr drag = default(IntPtr), double sample = 0) =>
        Surfaces.Windows(panes, drag, sample);

    internal void TrackSurface(IntPtr owner, Rect bounds) => Surfaces.TrackSurface(owner, bounds);

    void FlingWindow(SnowSurface shelf, double speed)
    {
        if (InVolume)
            VolumeView.FlingWindow(shelf, speed);
        else
            Plane.FlingWindow(shelf, speed);
    }

    internal void Motion(MotionFrame frame)
    {
        motion = Settings.Is("motion") ? frame : MotionFrame.Level;
        Plane.SetGravity(motion);
        if (!InVolume && motion.jolt != 0)
            Plane.Shake(motion.jolt);
    }

    internal void Enter(Flight shot)
    {
        if (InVolume)
            VolumeView.Enter(shot);
        else
            Plane.Enter(shot);
    }

    internal void LaunchTrial(int route)
    {
        if (route == 0 || link == null || link.Exits.For(route) != route)
            return;
        Enter(
            new Flight
            {
                y = (float)Math.Max(.32, (h - 108) / h),
                r = 15,
                vx = 690 * Math.Sign(route),
                vy = -230,
                spin = 9 * Math.Sign(route),
                z = .5f,
                inset = (float)Math.Min(170, w * .2),
            }
        );
    }

    internal void AdvanceWeather(double dt, double mx, double my)
    {
        Sky.Advance(dt, mx, my);
        Snowfall.AdvanceStorm(Sky, dt, InVolume);
    }

    public void Step(double dt, double mx, double my)
    {
        if (link != null)
        {
            Flight shot;
            for (int i = 0; i < 4 && link.Take(out shot); i++)
                Enter(shot);
        }
        Sky.AdvanceClock(dt);
        AdvanceWeather(InVolume ? VolumeView.WeatherInterval() : dt, mx, my);
        Renderer.Sweep(dt);
        Snowfall.Advance(Sky, dt, motion, InVolume);
        if (InVolume)
            VolumeView.Step(dt, mx, my, ref motion);
        else
            Plane.Step(dt, mx, my);
        InvalidateVisual();
    }

    internal bool CanReclaim =>
        VolumeView.Solver == null
        || VolumeView.Solver.BuffersReleased
        || VolumeView.Solver.Error != null;
    bool sleeping;

    internal void Hibernate(bool value)
    {
        sleeping = value;
        VolumeView.Solver?.Suspend(value);
        InvalidateVisual();
        // Replace WPF's retained drawing while the overlay is still visible.
        if (value)
            UpdateLayout();
    }

    protected override void OnRender(DrawingContext g)
    {
        if (!sleeping)
            Renderer.Draw(g, PanelMask, VolumeView);
    }
}
