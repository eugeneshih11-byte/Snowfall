using static SnowPhysics;
using Dynamics = nkast.Aether.Physics2D.Dynamics;

internal class Snowball
{
    public int spatial;
    public bool visitor;
    public int route;
    public Flight shot;
    public Dynamics.Body body;
    public Dynamics.Fixture fixture;
    public double fitted,
        shock;
    public SnowSurface support;
    public double x,
        y,
        r,
        v,
        u,
        age,
        angle,
        free,
        press,
        spin,
        loose;
    public double tangentX = 1,
        tangentY,
        wallIn,
        load;
    public Snowball joining;
    public double blend,
        joinX,
        joinY,
        oldR;
    public readonly double seed = ++serial * 2.39996;
    public SnowSurface bed,
        castFrom;
    public double Mass
    {
        get { return Volume(r) + loose; }
    }
}
