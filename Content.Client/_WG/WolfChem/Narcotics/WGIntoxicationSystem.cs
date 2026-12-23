using Content.Client._WG.DisplayOptions;
using Content.Shared._WG.WolfChem.Narcotics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.WolfChem.Narcotics;

/// <summary>
/// Client half of intoxication: keeps predicted movement speed in step with the networked levels and draws the
/// screen overlay.
/// </summary>
public sealed partial class WGIntoxicationSystem : SharedWGIntoxicationSystem
{
    [Dependency] private WGWorldEffectsSystem _worldEffects = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Seconds a nod takes to shut the eyes.</summary>
    private const float NodCloseSeconds = 0.6f;

    private WGIntoxicationOverlay _overlay = default!;
    private WGNodOverlay _nodOverlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGIntoxicationOverlay(this);
        _overlays.AddOverlay(_overlay);
        _worldEffects.Collect += _overlay.Collect;
        _nodOverlay = new WGNodOverlay(this);
        _overlays.AddOverlay(_nodOverlay);
        SubscribeLocalEvent<WGIntoxicationComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGIntoxicationComponent, ComponentRemove>(OnRemove);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _worldEffects.Collect -= _overlay.Collect;
        _overlays.RemoveOverlay(_overlay);
        _overlay.Dispose();
        _overlays.RemoveOverlay(_nodOverlay);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _overlay.Advance(frameTime);
    }

    /// <summary>How far a nod has shut the local player's eyes: 0 awake, 1 shut.</summary>
    public float NodClosure()
    {
        if (_player.LocalEntity is not { } local
            || !TryComp<WGIntoxicationComponent>(local, out var comp)
            || !IsNodding(comp))
            return 0f;

        return Math.Clamp((float) (_timing.CurTime - comp.NodStart).TotalSeconds / NodCloseSeconds, 0f, 1f);
    }

    /// <summary>How far past its start the overdose tier ramps to full strength, as a share of its start level.</summary>
    private const float OverdoseRamp = 0.5f;

    /// <summary>Chat and audio use a single high. Vision takes the strongest profile in each family.</summary>
    public WGDominantHigh? DominantHigh(WGIntoxicationComponent comp) => CollectHighs(comp, null);

    internal WGDominantHigh? CollectHighs(WGIntoxicationComponent comp, WGDominantHigh?[]? byFamily)
    {
        WGDominantHigh? best = null;
        foreach (var (profile, level) in comp.Levels)
        {
            if (!Proto.TryIndex(profile, out var proto))
                continue;

            var tier = proto.TierAt(level);
            var phase = proto.PhaseOf(tier);
            if (phase == WGDrugPhase.None || proto.Tiers[tier].Overlay <= 0f)
                continue;

            var high = new WGDominantHigh(proto.Family, phase, Strength(proto, tier, level), tier);
            if (byFamily != null && Stronger(high, byFamily[(int) proto.Family]))
                byFamily[(int) proto.Family] = high;
            if (Stronger(high, best))
                best = high;
        }

        return best;

        static bool Stronger(WGDominantHigh candidate, WGDominantHigh? current) =>
            current is not { } prior || candidate.Phase > prior.Phase
            || candidate.Phase == prior.Phase && candidate.Strength > prior.Strength;
    }

    /// <summary>The look's strength at a level: from this tier's overlay towards the next tier's as the level climbs.</summary>
    private static float Strength(WGDrugProfilePrototype proto, int tier, float level)
    {
        var current = proto.Tiers[tier];
        float next, span;
        if (tier + 1 < proto.Tiers.Count)
        {
            next = proto.Tiers[tier + 1].Overlay;
            span = proto.Tiers[tier + 1].Min - current.Min;
        }
        else
        {
            next = 1f;
            span = current.Min * OverdoseRamp;
        }

        var progress = span > 0f ? Math.Clamp((level - current.Min) / span, 0f, 1f) : 1f;
        return Math.Clamp(current.Overlay + (Math.Max(next, current.Overlay) - current.Overlay) * progress, 0f, 1f);
    }

    private void OnState(Entity<WGIntoxicationComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnRemove(Entity<WGIntoxicationComponent> ent, ref ComponentRemove args)
    {
        ent.Comp.Levels.Clear();
        ent.Comp.Crashes.Clear();
        if (!TerminatingOrDeleted(ent))
            Movement.RefreshMovementSpeedModifiers(ent);
    }
}

/// <summary>The high that sets how the world looks: its family, phase, look strength (0-1) and tier.</summary>
public readonly record struct WGDominantHigh(WGDrugFamily Family, WGDrugPhase Phase, float Strength, int Tier);
