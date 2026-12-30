using Content.Shared.Damage.Components;

namespace Content.Shared.Damage;

public sealed partial class PassiveDamageSystem
{
    /// <summary>
    /// Moves the next turn on by the ticks it takes a second to pass, counted from when this one was due and not from
    /// when it was looked at, so looking less often heals no slower.
    /// </summary>
    private void WGSetNext(PassiveDamageComponent comp, TimeSpan now)
    {
        var second = TimeSpan.FromSeconds(1);
        var next = comp.NextDamage + _timing.TickPeriod * Math.Ceiling(second / _timing.TickPeriod);
        comp.NextDamage = next > now ? next : now + second;
    }
}
