using System;
using System.IO;
using System.Runtime.InteropServices;

// Capture both tokens together for a physics step. A phone only overrides
// the computer on the same edge. Zero means a solid wall.
internal readonly struct ExitRoutes
{
    internal readonly int Left,
        Right;

    internal ExitRoutes(int computer, int phone)
    {
        Left = phone < 0 ? phone : Math.Min(computer, 0);
        Right = phone > 0 ? phone : Math.Max(computer, 0);
    }

    internal int For(double velocity) =>
        velocity < 0 ? Left
        : velocity > 0 ? Right
        : 0;

    // Native gate retains -1/0/+1 for left/closed/right, plus 2 for both.
    internal int Gate => Left != 0 ? (Right != 0 ? 2 : -1) : (Right != 0 ? 1 : 0);
}

// Solvers exchange immutable-in-transit state, independent of LAN or phone pairing.
internal interface ISnowballTransport
{
    ExitRoutes Exits { get; }
    bool Depart(Flight shot, int route);
    bool Take(out Flight shot);
}

// All lengths and speeds use desktop DIPs. Only the Y position and depth
// are relative to the receiving screen. Inset is local to the test launcher.
[StructLayout(LayoutKind.Sequential)]
internal struct Flight
{
    public float y,
        r,
        vx,
        vy,
        spin,
        angle,
        loose,
        z,
        vz,
        wx,
        wy,
        inset;

    internal const int BallLimit = 32;

    public bool Valid(int direction) => direction * vx >= 24 && inset == 0 && InRange();

    // Trials can start inside a screen. The wire format has no inset.
    internal bool Fits(double width, double height) =>
        InRange()
        && Math.Abs(vx) >= 24
        && inset >= 0
        && inset < width * .5
        && 2 * r + 4 < width
        && 2 * r < height;

    bool InRange()
    {
        return Math.Abs(vx) <= 2300
            && Math.Abs(vy) <= 4200
            && y >= -6
            && y <= 1.02f
            && r >= 1
            && r <= 98
            && Math.Abs(spin) <= 2000
            && Math.Abs(angle) <= 7
            && loose >= 0
            && loose <= 4000000
            && z >= 0
            && z <= 1
            && Math.Abs(vz) <= 2000
            && Math.Abs(wx) <= 2000
            && Math.Abs(wy) <= 2000;
    }

    public void Write(BinaryWriter w)
    {
        w.Write(y);
        w.Write(r);
        w.Write(vx);
        w.Write(vy);
        w.Write(spin);
        w.Write(angle);
        w.Write(loose);
        w.Write(z);
        w.Write(vz);
        w.Write(wx);
        w.Write(wy);
    }

    public static Flight Read(BinaryReader b)
    {
        return new Flight
        {
            y = b.ReadSingle(),
            r = b.ReadSingle(),
            vx = b.ReadSingle(),
            vy = b.ReadSingle(),
            spin = b.ReadSingle(),
            angle = b.ReadSingle(),
            loose = b.ReadSingle(),
            z = b.ReadSingle(),
            vz = b.ReadSingle(),
            wx = b.ReadSingle(),
            wy = b.ReadSingle(),
        };
    }
}
