using System;
using System.Windows;

// Keep gesture and flight sampling fast. Only a quiet desktop is paced.
internal sealed class DesktopPacing
{
    Point pointer;
    double until;

    internal void Reset() => until = 0;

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
        return now < until;
    }

    // Keep the native fixed step intact. Reduce the number of steps queued
    // per quiet frame under load instead of trying to catch up indefinitely.
    internal static float Budget(double costMs) =>
        costMs >= 20 ? .01f
        : costMs >= 12 ? .02f
        : .03f;

    internal static double Scale(int x, int y) =>
        Math.Max(.45, Math.Min(.8, Math.Sqrt(850000.0 / ((double)x * y))));
}
