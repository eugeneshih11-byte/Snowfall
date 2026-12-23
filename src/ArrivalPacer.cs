// Each paired transport owns one pacer. Only new, valid balls consume
// a slot. Duplicate receipts and other control packets stay responsive.
internal sealed class ArrivalPacer
{
    internal const int IntervalMs = 80;
    long next;

    internal bool Admit(long now)
    {
        if (now < next)
            return false;
        next = now + IntervalMs;
        return true;
    }
}
