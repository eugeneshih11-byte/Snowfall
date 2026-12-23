using System;
using System.IO;
using System.Runtime.InteropServices;

// Solvers exchange immutable-in-transit state, independent of LAN or phone pairing.
internal interface ISnowballTransport
{
    int ExitRoute { get; }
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

    public bool Valid(int direction)
    {
        return direction * vx >= 24
            && Math.Abs(vx) <= 2300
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
            && Math.Abs(wy) <= 2000
            && inset == 0;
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
