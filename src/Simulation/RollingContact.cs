using System;
using static SnowPhysics;

// Contact forces are computed in the frame of the supporting surface.
// The caller supplies the hand state at the start of each fixed time step.
internal static class RollingContact
{
    // Compare the resolved change in wall-normal velocity, using a fixed
    // contact interval, independent of UI refresh rate. A glancing pass
    // keeps most of its tangential velocity and should not fracture.
    internal static bool WallFracture(Snowball q, double shatter)
    {
        double normalLoss = Math.Max(0, Math.Abs(q.wallIn) - Math.Sign(q.wallIn) * q.v);
        double braking = normalLoss / FixedDt;
        double strength = shatter * .92 * CriticalSpeed(Radius(q.Mass), 0) / FixedDt;
        if (braking >= strength)
            return true;
        q.press = Math.Max(q.press, Math.Min(.11, normalLoss * .00019));
        return false;
    }

    static bool CloseToSnow(Snowball q, SnowSurface bed)
    {
        double gap = double.MaxValue;
        for (int j = -3; j <= 3; j++)
        {
            double offset = j * q.r * .25,
                x = q.x + offset;
            if (!bed.Open(x))
                continue;
            gap = Math.Min(gap, Surface(bed, x, 0) - q.y - Math.Sqrt(q.r * q.r - offset * offset));
        }
        return gap <= 2.25;
    }

    internal static void Apply(
        Snowball q,
        bool held,
        bool pushing,
        double drive,
        double handX,
        int handDirection,
        double resistance,
        double gravityScale,
        MotionFrame motion
    )
    {
        var b = q.body;
        b.LinearDamping = .025f;
        b.AngularDamping = .18f;
        if (held || q.bed == null || !q.bed.Open(q.x))
            return;
        bool roof = q.bed.y <= 10;
        // At the upper screen boundary the visible strip is only a lip.
        // Gravity always acts. Allow a brief horizontal sweep through it.
        if (roof)
        {
            if (pushing && q.y < q.bed.y)
            {
                double force = Limit((drive - q.v) * 30, -5800, 5800);
                b.ApplyForce(Vec(force * b.Mass, 0), b.Position + Vec(0, -q.r * .5));
            }
            return;
        }
        double tx = q.tangentX,
            ty = q.tangentY;
        double v = (b.LinearVelocity.X * tx + b.LinearVelocity.Y * ty) * Scale;
        double r = Math.Max(1, q.fitted);
        // Static friction acts at the contact patch. Bound the correction
        // by the available shear force, preserving skids on sudden reversals.
        double slip = v - r * b.AngularVelocity;
        double inverse = 1 / b.Mass + (r / Scale) * (r / Scale) / Math.Max(1e-10, b.Inertia);
        double cap =
            b.Mass * Gravity * gravityScale * motion.down * FixedDt * (pushing ? 1.45 : .94);
        double impulse = Limit(-slip / inverse, -cap, cap);
        b.ApplyLinearImpulse(Vec(impulse * tx, impulse * ty), b.Position + Vec(-ty * r, tx * r));
        double accel = 0;
        if (pushing)
        {
            // A compliant push only acts in the direction of the stroke.
            // A heavier ball takes longer to catch up to the same hand.
            double strain = (handX - q.x) * tx + handDirection * Math.Min(8, r * .26);
            double demand = strain * 295 + (drive - v) * 28;
            double max =
                (8400 + 11000 * Ease((Math.Abs(drive) - 410) / 360) * Ease((16 - r) / 12))
                / (1 + Math.Pow(q.r / 34, 2));
            accel = handDirection * Limit(handDirection * demand, 0, max);
        }
        double drag = (pushing ? 36 : 125) + Math.Abs(v) * (pushing ? .3 : 1.35) + .00175 * v * v;
        double potential =
            v + FixedDt * (accel + Gravity * gravityScale * (motion.down * ty + motion.side * tx));
        accel -= Limit(potential / FixedDt, -drag * resistance, drag * resistance);
        // Put the pushing force above centre according to the actual moment
        // of inertia instead of overwriting the solver's angular velocity.
        double arm = b.Inertia * Scale * Scale / (b.Mass * r);
        double pressure = pushing
            ? Math.Min(4400, Math.Max(0, -q.u * 46) + .12 * Math.Abs(accel))
            : 0;
        b.ApplyForce(Vec(accel * b.Mass, pressure * b.Mass), b.Position + Vec(0, -arm));
    }

    internal static void Finish(Snowball q, double before, bool driven, double maxRadius)
    {
        SnowSurface bed = q.support;
        bool contact = bed != null && (bed.ground || bed.Open(q.x));
        if (contact)
        {
            q.bed = bed;
            q.free = 0;
            q.castFrom = null;
        }
        else
        {
            q.free += FixedDt;
            bed = q.bed;
            if (bed != null)
            {
                bool inSnow =
                    bed.y <= 10
                        ? q.y < bed.y && q.free < .095
                        : (bed.ground || Surface(bed, q.x, 0) >= 2 * q.r) && CloseToSnow(q, bed);
                if (!inSnow || !bed.Open(q.x))
                    q.bed = null;
            }
        }
        q.load += ((q.bed == null ? 0 : 1) - q.load) * (1 - Math.Exp(-FixedDt / .042));
        if (q.bed == null || q.r >= maxRadius || Math.Abs(q.x - before) < .003)
            return;
        if (driven || Math.Abs(q.v) > 23)
        {
            double end = q.x;
            q.x = before;
            q.bed.Gather(q, end);
        }
    }
}
