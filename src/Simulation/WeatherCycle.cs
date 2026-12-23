using System;
using static SnowPhysics;

internal sealed class WeatherCycle : ISnowWeather
{
    readonly double w,
        h;
    readonly Tuning options;
    readonly Meltwater water;
    readonly Random wind;
    readonly Action clearStorm;

    internal WeatherCycle(
        double width,
        double height,
        Tuning settings,
        Meltwater water,
        Random wind,
        Action clearStorm
    )
    {
        w = width;
        h = height;
        options = settings;
        this.water = water;
        this.wind = wind;
        this.clearStorm = clearStorm;
    }

    internal double Phase { get; private set; }

    internal void AdvanceClock(double dt) => Phase += dt;

    public bool Thawing => SunAge < DayLength;
    public bool Storming => Gust > .001;
    public double ThawRate { get; private set; } = 1;
    public double Settling { get; private set; } = 1;
    public double Heat { get; private set; }

    void ISnowWeather.MeltOn(SnowSurface shelf, double x, double amount) =>
        water.MeltOn(shelf, x, amount);

    internal int Count { get; private set; } = 84;
    internal double FallSpeed { get; private set; } = 1;
    internal double FlakeSize { get; private set; } = 1;
    internal double HeatScale { get; private set; } = 1;
    internal double WindSpeed { get; private set; } = 1;
    internal double AirCount { get; private set; } = 1;
    internal bool AllowSun { get; private set; } = true;
    internal bool AllowStorm { get; private set; } = true;
    internal double DayLength { get; private set; } = 21;
    internal double StormLength { get; private set; } = 14;

    internal void Configure()
    {
        double oldDay = DayLength,
            oldStorm = StormLength;
        Count = options["flakes"];
        FallSpeed = options.Scale("fall");
        FlakeSize = options.Scale("size");
        Settling = options.Scale("settle");
        bool previous = Automatic;
        Automatic = options.Is("auto");
        Strong = options.Is("strong");
        DayLength = options["day"];
        StormLength = options["stormTime"];
        WindSpeed = options.Scale("wind");
        AirCount = options.Scale("powder");
        StormRadius = Limit(w * .135, 92, 215) * options.Scale("width");

        ThawRate = options.Scale("thaw");
        HeatScale = options.Scale("heat");

        bool hadWeather = AllowSun || AllowStorm;

        AllowSun = options.Is("sun");
        AllowStorm = options.Is("storm");
        if (!AllowStorm)
            FocusDelay = -1;
        if (SunAge < oldDay)
        {
            SunAge *= DayLength / oldDay;
            nextWeather = DayLength - SunAge + options["calm"];
        }
        else if (StormAge < oldStorm + .4)
        {
            StormAge *= StormLength / oldStorm;
            untilSun = StormLength + .4 - StormAge;
        }
        else
        {
            SunAge = 1000;
            if (calm != options["calm"])
                nextWeather = Math.Max(0, nextWeather + options["calm"] - calm);
        }
        calm = options["calm"];
        if (
            (previous && !Automatic)
            || (!AllowSun && SunAge < DayLength)
            || (!AllowStorm && !double.IsInfinity(untilSun))
        )
            StopWeather();
        if (
            (!previous || !hadWeather)
            && Automatic
            && SunAge >= DayLength
            && StormAge > StormLength
        )
            nextWeather = calm;
        UpdateSun();
    }

    internal byte MobileWeather
    {
        get
        {
            return (byte)(
                SunAge < DayLength ? 2
                : StormAge < StormLength ? 1
                : 0
            );
        }
    }
    internal string WeatherName
    {
        get
        {
            return FocusDelay >= 0 ? "準備降暴雪"
                : SunAge < DayLength
                    ? (
                        SunAge < DayLength * .16 ? "日出"
                        : SunAge > DayLength * .84 ? "日落"
                        : "晴天"
                    )
                : StormAge < StormLength ? "暴風雪"
                : "一般飄雪";
        }
    }

    internal void StormHere()
    {
        FocusDelay = -1;
        StartStorm(w * .48, h * .73);
    }

    // Sunlight replaces all sources of precipitation. A visible wave of
    // thaw moves with the sun, and a shaded area still receives diffuse light.
    double calm = 5,
        untilSun = double.PositiveInfinity;
    internal double SunAge { get; private set; } = 1000;
    internal SolarPath Solar { get; private set; }
    internal double SunX
    {
        get { return Solar.position.X; }
    }
    internal double SunY
    {
        get { return Solar.position.Y; }
    }

    void UpdateSun()
    {
        Solar = SolarPath.At(options, w, h, SunRadius, SunAge / DayLength);
        Heat = AllowSun && SunAge < DayLength ? Solar.heat : 0;
    }

    public double LowSun(double x, double y)
    {
        if (Heat <= 0 || Solar.grazing <= 0)
            return 0;
        double dx = (x - SunX) / Math.Max(65, w * .142),
            dy = (h - y) / Math.Max(86, h * .36);
        double falloff = 1 / (1 + dx * dx + dy * dy);
        return Solar.grazing * falloff * falloff;
    }

    public double Warmth(double x)
    {
        double t = (x - SunX) / Math.Max(118, w * .21);
        return 1 / (1 + t * t * 1.55);
    }

    public void StartSun()
    {
        if (!AllowSun)
            return;
        StormAge = 99;
        untilSun = double.PositiveInfinity;
        FocusDelay = -1;
        Gust = 0;
        clearStorm();
        SunAge = 0;
        UpdateSun();
        nextWeather = DayLength + calm;
    }

    internal bool Automatic { get; set; } = true;
    internal bool Strong { get; set; }
    double nextWeather = 5;
    internal double Gust { get; private set; }
    internal double StormX { get; private set; }
    internal double StormY { get; private set; }
    internal double StormAge { get; private set; } = 99;
    internal double FocusDelay { get; private set; } = -1;
    internal double StormRadius { get; private set; }
    internal double Lean { get; private set; }
    internal double WindPhase { get; private set; }

    public void StopWeather()
    {
        StormAge = 99;
        SunAge = 1000;
        Heat = 0;
        Gust = 0;
        clearStorm();
        untilSun = double.PositiveInfinity;
        FocusDelay = -1;
        nextWeather = calm;
    }

    public void TargetStorm()
    {
        if (AllowStorm)
            FocusDelay = 3;
    }

    public void StartStorm(double x, double y)
    {
        if (!AllowStorm)
            return;
        SunAge = 1000;
        Heat = 0;
        untilSun = StormLength + .4;
        StormAge = 0;
        StormX = Limit(x, 0, w);
        StormY = Limit(y, 0, h);
        StormRadius = Limit(w * .135, 92, 215) * options.Scale("width");
        Lean = wind.Next(2) == 0 ? -1 : 1;
        WindPhase = wind.NextDouble() * 6.28;
        nextWeather = double.PositiveInfinity;
        calm = options["calm"];
        wind.NextDouble(); // preserve seeded snowfall distribution across versions
    }

    internal double Axis(double y)
    {
        return StormX
            + (y - StormY) * Lean * .17
            + Math.Sin(StormAge * .57 + y * .009 + WindPhase) * StormRadius * .19;
    }

    public double Band(double x, double y)
    {
        if (Gust < .001)
            return 0;
        double d = (x - Axis(y)) / StormRadius;
        if (Math.Abs(d) > 1.4)
            return 0;
        double t = Math.Max(0, 1 - d * d * .51);
        return Gust * t * t * (.78 + .22 * Math.Cos(d * 5 + StormAge * .43));
    }

    internal double Breeze(double x, double y)
    {
        return Band(x, y)
            * (Lean * (56 + 29 * Math.Cos(StormAge * 1.3)) + Math.Sin(y * .035 + Phase * 3) * 31);
    }

    internal void Advance(double dt, double mx, double my)
    {
        nextWeather -= dt;
        StormAge += dt;
        SunAge += dt;
        untilSun -= dt;
        if (FocusDelay >= 0)
        {
            FocusDelay -= dt;
            if (FocusDelay < 0)
                StartStorm(mx, my);
        }
        else if (untilSun <= 0)
        {
            if (AllowSun)
                StartSun();
            else
                StopWeather();
        }
        else if (Automatic && nextWeather <= 0)
        {
            if (AllowStorm)
                StartStorm(w * (.16 + .68 * wind.NextDouble()), h * .73);
            else if (AllowSun)
                StartSun();
            else
                nextWeather = calm;
        }
        if (SunAge < DayLength)
            UpdateSun();
        else
            Heat = 0;
        Gust = AllowStorm
            ? Ease(StormAge / 2.3) * Ease((StormLength - StormAge) / 3) * (Strong ? 1.35 : 1)
            : 0;
    }

    public double DayProgress
    {
        get { return AllowSun && SunAge < DayLength ? SunAge / DayLength : -1; }
    }
}
