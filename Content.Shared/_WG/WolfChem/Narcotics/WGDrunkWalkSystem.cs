using System.Numerics;
using Content.Shared.Drunk;
using Content.Shared.StatusEffect;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Timing;

namespace Content.Shared._WG.WolfChem.Narcotics;

/// <summary>A drunk body can't walk straight: its steps swing left and right, more the drunker it is.</summary>
public sealed partial class WGDrunkWalkSystem : EntitySystem
{
    [Dependency] private EntityQuery<DrunkComponent> _drunk = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    /// <summary>Seconds of drunkenness left that count as tipsy, drunk and blind drunk: 2, 6 and 12 u of ethanol.</summary>
    public const float LightSeconds = 40f;
    public const float HeavySeconds = 120f;
    public const float OverdoseSeconds = 240f;

    /// <summary>The furthest a body veers off its way at each of them, in degrees.</summary>
    private const float LightDegrees = 8f;
    private const float HeavyDegrees = 28f;
    private const float OverdoseDegrees = 50f;

    /// <summary>Turns where a body wants to walk to where its legs take it. The speed stays the same.</summary>
    public Vector2 Stumble(EntityUid uid, Vector2 wish)
    {
        if (wish == Vector2.Zero || !_drunk.HasComp(uid)
            || !_status.TryGetTime(uid, SharedDrunkSystem.DrunkKey, out var time))
            return wish;

        var most = Veer((float) (time.Value.Item2 - _timing.CurTime).TotalSeconds);
        if (most <= 0f)
            return wish;

        if (TryComp<AlcoholToleranceComponent>(uid, out var tolerance))
            most *= tolerance.VisualScaleMultiplier;

        // From the tick and the ID alone, so that the client predicts the same step.
        var sway = Sway((float) _timing.CurTime.TotalSeconds, GetNetEntity(uid).Id % 97);
        return Angle.FromDegrees(most * sway).RotateVec(wish);
    }

    /// <summary>How far a body veers with this much drunkenness left, in degrees.</summary>
    public static float Veer(float seconds)
    {
        return seconds switch
        {
            < LightSeconds => 0f,
            < HeavySeconds => MathHelper.Lerp(LightDegrees, HeavyDegrees, (seconds - LightSeconds) / (HeavySeconds - LightSeconds)),
            < OverdoseSeconds => MathHelper.Lerp(HeavyDegrees, OverdoseDegrees, (seconds - HeavySeconds) / (OverdoseSeconds - HeavySeconds)),
            _ => OverdoseDegrees,
        };
    }

    /// <summary>An uneven swing between -1 and 1, about one lurch to each side in three seconds.</summary>
    private static float Sway(float time, float seed)
    {
        return 0.7f * MathF.Sin(2.1f * time + seed) + 0.3f * MathF.Sin(0.83f * time + 2.1f * seed);
    }
}
