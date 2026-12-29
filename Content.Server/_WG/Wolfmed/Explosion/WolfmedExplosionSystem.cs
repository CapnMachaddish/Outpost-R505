using Content.Server._WG.BalanceStats;
using Content.Server._WG.BodyRig;
using Content.Shared._Onyx.Targeting;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Wolfmed.Explosion;

/// <summary>Routes explosion damage on wound hosts through the distributed per-part split instead of one flat body hit.</summary>
public sealed partial class WolfmedExplosionSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;
    [Dependency] private AmputationSystem _amputation = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WolfmedBodySystem _wolfBody = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGFightStatsSystem _fights = default!;

    private static readonly ProtoId<DamageTypePrototype> Radiation = "Radiation";

    /// <summary>Test seam: replaces every blast dismemberment roll with this value.</summary>
    public float? ForcedRoll;

    private float _variation;
    private float _multiplier;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // Both CVars have shipped unconsumed since phase 1; this is their first and only reader.
        Subs.CVar(_cfg, CCVars.ExplosionLimbDamageVariation, value => _variation = value, true);
        Subs.CVar(_cfg, CCVars.ExplosionWoundMultiplier, value => _multiplier = value, true);
    }

    /// <summary>True when the blast was spread across a wound host's parts; false means the caller should fall through.</summary>
    public bool TryApplyExplosionDamage(EntityUid entity, DamageSpecifier damage)
    {
        if (!HasComp<WoundHostComponent>(entity))
            return false;

        var applied = _routing.TryRouteDistributedDamage(entity,
            CapRadiation(damage),
            TargetBodyPart.All,
            DamageDistribution.SplitWithVariation,
            ignoreResistances: true,
            interruptsDoAfters: true, // M6 (OD18): a blast is a hit, as it is upstream.
            variation: _variation,
            isExplosion: true,
            woundSeverityMultiplier: _multiplier,
            originFlag: DamageableSystem.DamageOriginFlag.Explosion);

        _fights.MarkBlast(entity);
        if (applied)
            TryBlastDismember(entity, damage);

        return applied;
    }

    /// <summary>A blast's damage with its radiation held to the limit. Limbs are still rolled on the whole blast.</summary>
    private DamageSpecifier CapRadiation(DamageSpecifier damage)
    {
        var max = FixedPoint2.New(_cfg.GetCVar(WolfmedCVars.BlastRadiationMax));
        if (max <= 0 || damage.DamageDict.GetValueOrDefault(Radiation.Id) <= max)
            return damage;

        var capped = new DamageSpecifier(damage);
        capped.DamageDict[Radiation.Id] = max;
        return capped;
    }

    /// <summary>Rolls limbs off a body from the size of the blast it took, armour already counted in.</summary>
    /// <remarks>
    /// Onyx's own explosion severing reads each limb's share against limb totals, which a blast split over ten
    /// parts almost never reaches. This reads the whole blast instead.
    /// </remarks>
    public int TryBlastDismember(EntityUid body, DamageSpecifier damage)
    {
        if (!_cfg.GetCVar(WolfmedCVars.BlastDismember) || TerminatingOrDeleted(body))
            return 0;

        var min = _cfg.GetCVar(WolfmedCVars.BlastDismemberMin);
        var full = Math.Max(min + 1f, _cfg.GetCVar(WolfmedCVars.BlastDismemberFull));
        var total = damage.GetTotal().Float();
        if (total <= min)
            return 0;

        var chance = Math.Clamp((total - min) / (full - min), 0f, 1f) * _cfg.GetCVar(WolfmedCVars.BlastDismemberChance);
        var heads = _cfg.GetCVar(WolfmedCVars.BlastDismemberHead);

        // Of a custom body first a kind of limb is picked, so spare limbs of one kind don't shield those of the others.
        var custom = HasComp<BodyRigLimbsComponent>(body);
        var kinds = new List<(BodyPartType Kind, List<EntityUid> Limbs)>();
        foreach (var (id, part) in _body.GetBodyChildren(body))
        {
            if (part.PartType == BodyPartType.Torso || part.PartType == BodyPartType.Head && !heads ||
                !HasComp<WoundableComponent>(id) || !_wolfBody.MayDetach(id))
                continue;

            var kind = custom ? part.PartType : BodyPartType.Other;
            var index = kinds.FindIndex(k => k.Kind == kind);
            if (index >= 0)
                kinds[index].Limbs.Add(id);
            else
                kinds.Add((kind, new List<EntityUid> { id }));
        }

        var severed = 0;
        for (var rolls = 1 + (int) (total / full); rolls > 0 && kinds.Count > 0; rolls--)
        {
            var picked = _random.Pick(kinds);
            var limb = _random.PickAndTake(picked.Limbs);
            if (picked.Limbs.Count == 0)
                kinds.Remove(picked);

            if ((ForcedRoll ?? _random.NextFloat()) >= chance)
                continue;

            var attempt = new WolfmedSeverAttemptEvent(limb, total) { IsExplosion = true };
            RaiseLocalEvent(body, ref attempt);
            if (!attempt.Cancelled && _amputation.TryAmputate(body, limb))
                severed++;
        }

        return severed;
    }
}
