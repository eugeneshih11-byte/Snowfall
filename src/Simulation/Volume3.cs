using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Each worker owns exactly one native world. UI requests are coalesced,
// so a slower high-resolution solve never creates a growing frame queue.
sealed partial class Volume3 : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Frame
    {
        public float dt,
            gravity,
            settle,
            depth,
            spacing,
            cohesion,
            viscosity,
            flow,
            heat,
            melt,
            alpha;
        public float sun,
            sx,
            sy,
            storm,
            axis,
            width,
            wind,
            limit,
            friction,
            strength,
            throwGain,
            maxRadius;
        public float x,
            y,
            dragX,
            dragY,
            turn,
            pitch,
            flakes,
            speed,
            dropSize;
        public int loops,
            grab,
            merge,
            mode,
            reset,
            drains,
            gate,
            fast,
            noWater,
            noSun,
            noStorm;
        public float side,
            jolt;
        public int shakeKey;
        public float shakeSpeed,
            lowSun;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Ledge
    {
        public float x0,
            x1,
            y,
            z0,
            z1,
            baseX,
            span;
        public int key;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Sphere
    {
        public float x,
            y,
            r,
            vx,
            vy,
            z,
            vz;
        public int key;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Stats
    {
        public int snow,
            water,
            balls,
            packed,
            added,
            west,
            east,
            broken,
            merged,
            thawed,
            live,
            steps,
            exported,
            removed;
        public float time,
            zmin,
            zmax,
            press,
            energy;
    }

    const string lib = "SnowVolume.dll";

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_field(string record, string member, int kind);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_enter(IntPtr p, ref Flight shot);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_rebound(IntPtr p, ref Flight shot);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_take(IntPtr p, [Out] Flight[] shots, int capacity);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr snow_create(float w, float h, float depth, float spacing);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern void snow_destroy(IntPtr p);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_run(
        IntPtr p,
        ref Frame f,
        [In] Ledge[] strips,
        int count,
        [Out] Sphere[] balls,
        int capacity,
        out Stats stats
    );

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern void snow_hibernate(IntPtr p);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_pixels(IntPtr p, [Out] int[] pixels, int width, int height);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_backend(IntPtr p);

    [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
    static extern int snow_graphics_error(IntPtr p);

    internal volatile int GraphicsBackend;
    internal volatile int GraphicsError;

    static void VerifyLayout(Type type, string nativeName)
    {
        if (snow_field(nativeName, "", 0) != Marshal.SizeOf(type))
            throw new InvalidOperationException("SnowVolume.dll layout " + nativeName);
        var fields = type.GetFields(
            System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic
        );
        foreach (var field in fields)
        {
            int kind =
                field.FieldType == typeof(float) ? 1
                : field.FieldType == typeof(int) ? 2
                : -1;
            string member = nativeName == "Ledge" && field.Name == "baseX" ? "base" : field.Name;
            if (
                snow_field(nativeName, member, kind) != Marshal.OffsetOf(type, field.Name).ToInt32()
            )
                throw new InvalidOperationException(
                    "SnowVolume.dll layout " + nativeName + "." + member
                );
        }
    }

    internal static void Check()
    {
        if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, lib)))
            throw new FileNotFoundException(lib);
        VerifyLayout(typeof(Frame), "Frame");
        VerifyLayout(typeof(Ledge), "Ledge");
        VerifyLayout(typeof(Stats), "Stats");
        VerifyLayout(typeof(Sphere), "Face");
        VerifyLayout(typeof(Flight), "Flight");
    }

    public static Frame Settings(Tuning o)
    {
        bool fast = o.Is("smooth3");
        return new Frame
        {
            gravity = (float)o.Scale("gravity"),
            settle = (float)o.Scale("settle"),
            noWater = 1 - o["water"],
            noSun = 1 - o["sun"],
            noStorm = 1 - o["storm"],
            depth = fast ? 36 : o["tank"],
            spacing = fast ? 7 : o["spacing"],
            cohesion = (float)o.Scale("stick"),
            viscosity = (float)o.Scale("viscosity"),
            flow = o["flow"],
            heat = (float)o.Scale("heat"),
            melt = (float)o.Scale("thaw"),
            alpha = (float)o.Scale("alpha"),
            wind = (float)o.Scale("wind"),
            limit = o["height"],
            friction = (float)o.Scale("friction"),
            strength = (float)o.Scale("strength"),
            throwGain = (float)o.Scale("throw"),
            maxRadius = o["maxRadius"],
            x = -999,
            y = -999,
            flakes = o["flakes"],
            speed = (float)o.Scale("fall"),
            dropSize = (float)o.Scale("drops"),
            loops = fast ? 2 : o["loops"],
            merge = o["merge"],
            drains = 1,
            fast = fast ? 1 : 0,
        };
    }

    readonly float w,
        h;
    readonly int width,
        height;
    readonly object sync = new object();
    readonly AutoResetEvent signal = new AutoResetEvent(false);
    readonly Thread worker;
    const int MaxStroke = 5;
    readonly List<Frame> motion = new List<Frame>(MaxStroke - 1);
    bool suspended;
    internal volatile bool BuffersReleased;
    bool stopped,
        waiting,
        ready;
    Frame input;
    Ledge[] pending;
    int[] buffer,
        display;
    int produced;
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    long rateStart;
    public int FrameRate { get; private set; }
    public readonly bool Reduced;
    internal volatile bool PaceBackground;
    internal volatile bool DesktopManaged;
    Sphere[] bodies = new Sphere[0];
    Stats info;
    public string Error { get; private set; }
    public Stats Last { get; private set; }
    public Sphere[] Balls { get; private set; }
    public WriteableBitmap Image { get; private set; }
    readonly ISnowballTransport link;
    readonly Queue<Flight> incoming = new Queue<Flight>();
    internal Action<Volume3> OnFrame;

    int rejected;
    internal int RejectedArrivals => Volatile.Read(ref rejected);

    internal bool Enter(Flight shot)
    {
        lock (sync)
        {
            if (stopped || incoming.Count >= Flight.BallLimit || !shot.Fits(w, h))
            {
                Interlocked.Increment(ref rejected);
                return false;
            }
            incoming.Enqueue(shot);
            Monitor.PulseAll(sync);
            return true;
        }
    }

    public Volume3(
        double logicalWidth,
        double logicalHeight,
        int pixelsX,
        int pixelsY,
        ISnowballTransport connection = null,
        bool reduced = false
    )
    {
        link = connection;
        Reduced = reduced;
        w = (float)logicalWidth;
        h = (float)logicalHeight;
        double scale = reduced ? DesktopPacing.Scale(pixelsX, pixelsY) : 1;
        width = (int)Math.Ceiling(pixelsX * scale);
        height = (int)Math.Ceiling(pixelsY * scale);
        Balls = new Sphere[0];
        AllocateImages();
        worker = new Thread(Run)
        {
            IsBackground = true,
            Name = "Snowfall 3D",
            Priority = ThreadPriority.BelowNormal,
        };
        worker.Start();
    }

    internal bool WaitStopped(int milliseconds)
    {
        return worker.Join(milliseconds);
    }

    void Run()
    {
        IntPtr scene = IntPtr.Zero;
        try
        {
            Check();
            double costMs = 0;
            var pixels = new int[width * height];
            var faces = new Sphere[128];
            var samples = new Frame[MaxStroke];
            var arrivals = new Flight[Flight.BallLimit];
            var exits = new Flight[16];
            float oldSpacing = 0,
                oldDepth = 0;
            for (; ; )
            {
                signal.WaitOne();
                Frame f;
                Ledge[] strips;
                int segments,
                    received = 0;
                lock (sync)
                {
                    if (stopped)
                        break;
                    if (suspended)
                    {
                        pixels = null;
                        if (scene != IntPtr.Zero)
                        {
                            snow_hibernate(scene);
                            GraphicsBackend = 0;
                            GraphicsError = 0;
                        }
                        BuffersReleased = true;
                        continue;
                    }
                    if (!waiting)
                        continue;
                    f = input;
                    strips = pending;
                    waiting = false;
                    motion.CopyTo(samples);
                    segments = motion.Count;
                    motion.Clear();
                    samples[segments++] = f;
                    while (incoming.Count > 0)
                        arrivals[received++] = incoming.Dequeue();
                }
                long began = clock.ElapsedMilliseconds;
                if (
                    scene == IntPtr.Zero
                    || f.spacing != oldSpacing
                    || f.depth != oldDepth
                    || (f.reset & 1) != 0
                )
                {
                    if (scene != IntPtr.Zero)
                    {
                        snow_destroy(scene);
                        scene = IntPtr.Zero;
                    }
                    scene = snow_create(w, h, f.depth, f.spacing);
                    if (scene == IntPtr.Zero)
                        throw new InvalidOperationException("volume size");
                    oldSpacing = f.spacing;
                    oldDepth = f.depth;
                }
                for (int j = 0; j < received; j++)
                {
                    // Only the worker knows how much unpacked material fits now.
                    // A refused transfer is not a solver fault.
                    int result = snow_enter(scene, ref arrivals[j]);
                    if (result < 0)
                        throw new InvalidOperationException("volume import failed");
                    if (result == 0)
                        Interlocked.Increment(ref rejected);
                }
                // Preserve transitions but don't spend an entire slow frame
                // simulating a backlog of stale pointer samples.
                float budget = f.fast != 0 && segments > 1 ? .03f : .06f;
                bool quiet =
                    PaceBackground
                    && received == 0
                    && f.grab == 0
                    && f.shakeKey == 0
                    && f.jolt == 0
                    && !HasGesture(samples, segments);
                if (quiet)
                    budget = DesktopPacing.Budget(costMs);
                else if (DesktopManaged)
                    budget = DesktopPacing.InteractiveBudget(costMs);
                float elapsed = 0;
                for (int i = 0; i < segments; i++)
                    elapsed += samples[i].dt;
                float ratio = elapsed > budget ? budget / elapsed : 1;
                Stats stats = new Stats();
                int count = 0;
                for (int i = 0; i < segments; i++)
                {
                    lock (sync)
                    {
                        if (stopped)
                            return;
                        if (suspended)
                            break;
                    }
                    var routes = link == null ? default(ExitRoutes) : link.Exits;
                    samples[i].gate = routes.Gate;
                    samples[i].dt *= ratio;
                    count = snow_run(
                        scene,
                        ref samples[i],
                        strips,
                        strips.Length,
                        faces,
                        faces.Length,
                        out stats
                    );
                    if (
                        count < 0
                        || stats.live + stats.west + stats.east + stats.exported + stats.removed
                            != stats.added
                        || float.IsNaN(stats.energy)
                    )
                        throw new InvalidOperationException("volume state");
                    if (routes.Gate != 0)
                    {
                        int sent = snow_take(scene, exits, exits.Length);
                        if (sent < 0)
                            throw new InvalidOperationException("outbound sphere");
                        for (int j = 0; j < sent; j++)
                            if (!link.Depart(exits[j], routes.For(exits[j].vx)))
                            {
                                var rebound = exits[j];
                                rebound.vx *= -.07f;
                                if (snow_rebound(scene, ref rebound) < 0)
                                    throw new InvalidOperationException("volume rebound failed");
                            }
                    }
                }
                lock (sync)
                {
                    if (stopped)
                        break;
                    if (suspended)
                        continue;
                }
                if (pixels == null)
                    pixels = new int[width * height];
                if (snow_pixels(scene, pixels, width, height) != 1)
                    throw new InvalidOperationException("volume image");
                GraphicsBackend = snow_backend(scene);
                if (GraphicsBackend == -1)
                    GraphicsError = snow_graphics_error(scene);
                else
                    GraphicsError = 0;
                var snapshot = count == 0 ? EmptyBodies : new Sphere[count];
                Array.Copy(faces, snapshot, count);
                lock (sync)
                {
                    if (stopped)
                        break;
                    if (suspended)
                        continue;
                    var swap = buffer;
                    buffer = pixels;
                    pixels = swap;
                    bodies = snapshot;
                    info = stats;
                    ready = true;
                }
                var notify = OnFrame;
                if (notify != null)
                    notify(this);
                long spent = clock.ElapsedMilliseconds - began;
                costMs = costMs * .7 + spent * .3;
                // Give other desktop applications time even when a dense
                // simulation cannot finish one fixed step in a display frame.
                int rest = quiet ? DesktopPacing.Rest(spent) : 0;
                if (rest > 0)
                    lock (sync)
                    {
                        if (
                            !stopped
                            && !suspended
                            && PaceBackground
                            && incoming.Count == 0
                            && (
                                !waiting
                                || (input.grab == 0 && input.shakeKey == 0 && input.jolt == 0)
                            )
                        )
                            Monitor.Wait(sync, rest);
                    }
            }
        }
        catch (Exception e)
        {
            lock (sync)
            {
                Error = e.Message;
                stopped = true;
                Monitor.PulseAll(sync);
            }
        }
        finally
        {
            if (scene != IntPtr.Zero)
                snow_destroy(scene);
            signal.Dispose();
        }
    }

    static readonly Sphere[] EmptyBodies = new Sphere[0];

    static bool HasGesture(Frame[] frames, int count)
    {
        for (int i = 0; i < count; i++)
            if (frames[i].grab != 0 || frames[i].shakeKey != 0 || frames[i].jolt != 0)
                return true;
        return false;
    }

    static void CarryFling(ref Frame current, Frame older)
    {
        if (current.shakeKey == 0)
        {
            current.shakeKey = older.shakeKey;
            current.shakeSpeed = older.shakeSpeed;
        }
    }

    void AllocateImages()
    {
        Image = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
        buffer = new int[width * height];
        display = new int[width * height];
    }

    internal void Suspend(bool value)
    {
        lock (sync)
        {
            if (stopped || suspended == value)
                return;
            suspended = value;
            Monitor.PulseAll(sync);
            BuffersReleased = false;
            if (value)
            {
                waiting = ready = false;
                motion.Clear();
                Image = null;
                buffer = display = null;
                signal.Set();
            }
            else
            {
                AllocateImages();
            }
        }
    }

    public bool Update(Frame f, Ledge[] strips)
    {
        lock (sync)
        {
            if (stopped || suspended)
                return false;
            if (waiting)
            {
                if (
                    input.spacing != f.spacing
                    || input.depth != f.depth
                    || input.mode != f.mode
                    || (f.reset & 1) != 0
                )
                    motion.Clear();
                else if (
                    f.mode != 1
                    && (input.reset & 3) == 0
                    && (
                        input.x != f.x
                        || input.y != f.y
                        || input.grab != f.grab
                        || input.dragX != f.dragX
                        || input.dragY != f.dragY
                    )
                )
                {
                    if (motion.Count >= MaxStroke - 1)
                    {
                        if (motion[1].jolt != 0 && input.jolt == 0)
                            input.jolt = motion[1].jolt;
                        CarryFling(ref input, motion[1]);
                        motion.RemoveAt(1);
                    }
                    motion.Add(input);
                }
                else
                {
                    if (f.jolt == 0)
                        f.jolt = input.jolt;
                    CarryFling(ref f, input);
                    f.dt = Math.Min(f.fast != 0 ? .03f : .06f, f.dt + input.dt);
                }
                if ((f.reset & 1) == 0)
                    f.reset |= input.reset;
            }
            input = f;
            pending = strips;
            waiting = true;
            if (!PaceBackground || f.grab != 0 || f.shakeKey != 0 || f.jolt != 0)
                Monitor.PulseAll(sync);
            signal.Set();
        }
        return Receive();
    }

    public bool Receive()
    {
        lock (sync)
        {
            if (!ready)
                return false;
            ready = false;
            Last = info;
            Balls = bodies;
            var swap = display;
            display = buffer;
            buffer = swap;
        }
        // The UI alone owns this third buffer. Never hold the queue lock
        // across a WPF upload, which may wait for the compositor.
        Image.WritePixels(new Int32Rect(0, 0, width, height), display, width * 4, 0);
        produced++;
        long now = clock.ElapsedMilliseconds;
        if (now - rateStart >= 1000)
        {
            FrameRate = (int)Math.Round(1000.0 * produced / (now - rateStart));
            produced = 0;
            rateStart = now;
        }
        return true;
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (stopped)
                return;
            stopped = true;
            Monitor.PulseAll(sync);
            signal.Set();
        }
    }
}
