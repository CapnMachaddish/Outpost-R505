using Content.Shared.FixedPoint;

namespace Content.Shared._Onyx.Wounds;

public sealed partial class PainSystem
{
    /// <summary>How long a held relief would take to fade by itself, in seconds, should whoever holds it be gone.</summary>
    private const float WgHeldFade = 10f;

    /// <summary>
    /// Sets how much of a body's pain something takes away now, in place of what it took before. Unlike
    /// <see cref="SuppressPain"/> it doesn't add up, and it speeds no recovery. Zero gives the pain back.
    /// </summary>
    public void WgHoldRelief(Entity<PainComponent?> body, string identifier, FixedPoint2 amount)
    {
        if (!_net.IsServer || !Resolve(body, ref body.Comp, false))
            return;

        if (amount > FixedPoint2.Zero)
            body.Comp.SuppressionModifiers[identifier] = new PainSuppressionModifier(amount, amount / WgHeldFade, 1f);
        else if (!body.Comp.SuppressionModifiers.Remove(identifier))
            return;

        RefreshSuppression((body.Owner, body.Comp));
    }
}