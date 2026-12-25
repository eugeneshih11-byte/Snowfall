using System;
using System.Windows;

// Keep gesture and flight sampling fast. Only a quiet desktop is paced.
internal sealed class DesktopPacing
{
    Point pointer;
    double until;

    int previousBreaks;
    double burstUntil;

    internal void Reset()
    {
        until = burstUntil = 0;
        previousBreaks = 0;
    }

    internal bool Scattering(double now, int breaks)
    {
        if (breaks < previousBreaks)
            burstUntil = 0;
        if (breaks > previousBreaks)
            burstUntil = now + .85;
        previousBreaks = breaks;
        return now < burstUntil;
    }

    static bool Near(Point point, SnowSurface ledge, double reach) =>
        point.Y >= ledge.y - reach && point.Y <= ledge.y + 10 && ledge.Open(point.X);

    static bool NearSnow(Point point, Drift scene)
    {
        double reach = scene.Settings["height"] + 24;
        var surfaces = scene.Surfaces;
        if (
            Near(point, surfaces.Floor, reach)
            || (surfaces.Visible && Near(point, surfaces.Rim, reach))
        )
            return true;
        foreach (var edge in surfaces.Edges)
            if (Near(point, edge, reach))
                return true;
        return false;
    }

    internal bool Interacting(double now, Point current, bool dragging, Drift scene)
    {
        var solver = scene.VolumeView.Solver;
        bool active =
            dragging || ((current - pointer).LengthSquared >= 1 && NearSnow(current, scene));
        pointer = current;
        if (solver != null)
            foreach (var ball in solver.Balls)
                if (ball.vx * ball.vx + ball.vy * ball.vy > 60 * 60)
                {
                    active = true;
                    break;
                }
        if (active)
            until = now + .4;
        bool burst = solver != null && Scattering(now, solver.Last.broken);
        return burst || now < until;
    }

    // Keep the native fixed step intact. Reduce the number of steps queued
    // per quiet frame under load instead of trying to catch up indefinitely.
    internal static float Budget(double costMs) =>
        costMs >= 20 ? .01f
        : costMs >= 12 ? .02f
        : .03f;

    // A rolling ball may stay active for a long time. Bound the number of
    // fixed steps per presentation even then, without skipping grab samples.
    internal static float InteractiveBudget(double costMs) =>
        costMs >= 26 ? .01f
        : costMs >= 14 ? .02f
        : .03f;

    // Reserve time for foreground apps. A new gesture interrupts this wait.
    internal static int Rest(long elapsedMs) => elapsedMs < 9 ? 0 : (int)Math.Min(36, elapsedMs);

    // Scale parcel size with desktop width. Keep it fixed for the life of
    // the scene so a full snowbank never needs resampling during a throw.
    internal static int Spacing(double width) =>
        Math.Max(7, Math.Min(12, (int)Math.Round(7 * Math.Sqrt(width / 640.0))));

    internal static double Scale(int x, int y) =>
        Math.Max(.45, Math.Min(.8, Math.Sqrt(420000.0 / ((double)x * y))));
}
