using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CharacterSize;

/// <summary>
/// A body hit in a wider circle than its species' is tougher to match: its trauma threshold (read by Wolfmed), blood
/// volume and limbs scale together. Hunger and thirst slow a large body sooner, checked once a second.
/// </summary>
public sealed partial class CharacterSizeSystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;

    private const float UsualRadius = 0.35f;
    private TimeSpan _nextAppetite;

    private void InitializeToughness()
    {
        SubscribeLocalEvent<BodyRigShapeComponent, BodyPartAddedEvent>(OnPartAdded);
        SubscribeLocalEvent<BodyRigShapeComponent, BodyPartRemovedEvent>(OnPartRemoved);
    }

    /// <summary>Set a new toughness after the fixtures are fitted, rescaling blood and limbs from the old one.</summary>
    private void FitToughness(Entity<BodyRigShapeComponent> ent, CharacterSizeMetrics metrics)
    {
        var own = SpeciesRadius(ent);
        var toughness = CharacterSizeMetrics.Toughness(metrics.Radius(own), own);
        var old = ent.Comp.Toughness;
        if (toughness == old)
            return;

        ent.Comp.Toughness = toughness;
        FitBlood(ent, toughness);
        ScaleLimbs(ent, toughness / old);
    }

    private float SpeciesRadius(Entity<BodyRigShapeComponent> ent)
    {
        return TryComp<FixturesComponent>(ent, out var fixtures)
               && fixtures.Fixtures.TryGetValue(BodyRigShapeSystem.BodyFixture, out var body)
               && body.Shape is PhysShapeCircle circle
            ? circle.Radius / ent.Comp.Girth
            : UsualRadius;
    }

    /// <summary>Scale the blood limit and the blood in it, so the body keeps the same share it had.</summary>
    private void FitBlood(Entity<BodyRigShapeComponent> ent, float toughness)
    {
        if (!TryComp<BloodstreamComponent>(ent, out var blood))
            return;

        ent.Comp.BaseBlood ??= blood.BloodMaxVolume;
        _bloodstream.WgResizeBlood((ent, blood), ent.Comp.BaseBlood.Value * toughness);
    }

    /// <summary>Multiply what each limb of the body takes before it is lost. The torso and head are not limbs.</summary>
    private void ScaleLimbs(EntityUid uid, float by)
    {
        if (by == 1f || !TryComp<BodyComponent>(uid, out var body))
            return;

        foreach (var (part, comp) in _body.GetBodyChildren(uid, body))
        {
            if (comp.PartType is BodyPartType.Torso or BodyPartType.Head
                || !TryComp<WolfmedBodyPartComponent>(part, out var limb))
                continue;

            limb.MaxDamage *= by;
            limb.AmputationThresholds = Scale(limb.AmputationThresholds, by);
            limb.DismembermentFinishingDamage = Scale(limb.DismembermentFinishingDamage, by);
        }
    }

    /// <summary>
    /// Give a limb its prototype's damage limits times <paramref name="toughness"/>, and times the toughness of the body
    /// it is on, if any.
    /// </summary>
    public void SetLimbToughness(EntityUid limb, float toughness, EntityUid? body)
    {
        if (MetaData(limb).EntityPrototype is not { } proto
            || !proto.TryComp(out WolfmedBodyPartComponent? stock, EntityManager.ComponentFactory)
            || !TryComp<WolfmedBodyPartComponent>(limb, out var part))
            return;

        if (body is { } owner)
            toughness *= _shape.Toughness(owner);

        part.MaxDamage = stock.MaxDamage * toughness;
        part.AmputationThresholds = Scale(stock.AmputationThresholds, toughness);
        part.DismembermentFinishingDamage = Scale(stock.DismembermentFinishingDamage, toughness);
    }

    private static Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2> Scale(
        Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2> damage,
        float by)
    {
        return damage.ToDictionary(pair => pair.Key, pair => pair.Value * by);
    }

    // A custom body fits its own limbs (BodyRigSystem.Toughen), so these handle stock bodies only.
    private void OnPartAdded(Entity<BodyRigShapeComponent> ent, ref BodyPartAddedEvent args)
    {
        if (!HasComp<BodyRigLimbsComponent>(ent) && args.Part.Comp.PartType is not (BodyPartType.Torso or BodyPartType.Head))
            SetLimbToughness(args.Part, 1f, ent);
    }

    private void OnPartRemoved(Entity<BodyRigShapeComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (!HasComp<BodyRigLimbsComponent>(ent) && !TerminatingOrDeleted(args.Part))
            SetLimbToughness(args.Part, 1f, null);
    }

    /// <summary>Hunger and thirst refresh speed only at their own thresholds, so refresh a large body at the rest.</summary>
    private void UpdateAppetite()
    {
        if (_timing.CurTime < _nextAppetite)
            return;

        _nextAppetite = _timing.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<BodyRigShapeComponent>();
        while (query.MoveNext(out var uid, out var shape))
        {
            if (shape.Metrics.Growth <= 0f && shape.AppetiteBand == 0)
                continue;

            var (hunger, thirst) = _sizes.Appetite(uid);
            var band = shape.Metrics.Growth > 0f ? 1 + hunger * 3 + thirst : 0;
            if (band == shape.AppetiteBand)
                continue;

            shape.AppetiteBand = band;
            _movement.RefreshMovementSpeedModifiers(uid);
        }
    }
}
