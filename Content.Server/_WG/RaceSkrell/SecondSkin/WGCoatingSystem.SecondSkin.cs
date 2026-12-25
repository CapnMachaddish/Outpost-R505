using Content.Shared._WG.Liquids;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    /// <summary>How much of the body the mucus shines on. Just under what counts as soaked, so it doesn't drip.</summary>
    private const float MucusCoverage = 0.6f;

    /// <summary>Gives a body or what it wears a wet shine until the given time, over anything but a lasting stain.</summary>
    public void ShineWithMucus(EntityUid target, Color tint, TimeSpan until)
    {
        var own = CompOrNull<WGCoatingComponent>(Surface(target))?.Own ?? default;
        if (own.Coverage > 0f && (!Fades(own.Finish) || own.WetUntil >= until))
            return;

        Deposit(target, tint, WGFinish.Water, MucusCoverage, null, until);
    }

    /// <summary>Takes that shine off again, if it is still the one from <see cref="ShineWithMucus"/>.</summary>
    public void DryMucus(EntityUid target, TimeSpan until)
    {
        var surface = Surface(target);
        if (TryComp<WGCoatingComponent>(surface, out var coat) && coat.Own.Finish == WGFinish.Water && coat.Own.WetUntil == until)
            WashStain(target, surface, coat.Own.Coverage);
    }
}
