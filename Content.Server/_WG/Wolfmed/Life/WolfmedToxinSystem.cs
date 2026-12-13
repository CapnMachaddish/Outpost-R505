using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfmed.Life;

/// <summary>Toxin load from the body's systemic Poison: downs, then a toxic coma, cleared by a working liver.</summary>
// Past wolfmed.consc_toxin_down the patient is Downed, past wolfmed.consc_toxin_out in a toxic coma that keeps
// breathing and drains the brain on its own clock; the heart stops through the oxygen trigger, named "toxin". A
// working liver clears wolfmed.toxin_clearance a second, the one passive healing a wound host gets; a species with
// no liver clears through the organ whose Wolfmed data says clearsToxins (the Moyo vent). Machines take no Poison.
public sealed partial class WolfmedToxinSystem : EntitySystem
{
    public static readonly ProtoId<DamageTypePrototype> Poison = "Poison";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WolfmedDamageableSystem _damageable = default!;
    [Dependency] private WolfmedShutdownSystem _shutdown = default!;

    // Cached cvars, kept current by Subs.CVar.
    private float _brainToxinSeconds;
    private float _consciousnessToxinDown;
    private float _consciousnessToxinOut;
    private float _toxinClearance;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WolfmedCVars.BrainToxinSeconds, value => _brainToxinSeconds = value, true);
        Subs.CVar(_cfg, WolfmedCVars.ConsciousnessToxinDown, value => _consciousnessToxinDown = value, true);
        Subs.CVar(_cfg, WolfmedCVars.ConsciousnessToxinOut, value => _consciousnessToxinOut = value, true);
        Subs.CVar(_cfg, WolfmedCVars.ToxinClearance, value => _toxinClearance = value, true);
    }

    /// <summary>Systemic Poison: the toxin load.</summary>
    public float GetLoad(EntityUid body) =>
        CompOrNull<SystemicDamageComponent>(body)?.Damage.DamageDict.GetValueOrDefault(Poison).Float() ?? 0f;

    /// <summary>The load against the Downed and the coma lines: 1 at each line.</summary>
    public (float Down, float Out) GetLevels(EntityUid body)
    {
        var load = GetLoad(body);
        if (load <= 0f)
            return (0f, 0f);

        var down = _consciousnessToxinDown;
        var outLine = _consciousnessToxinOut;
        return (down > 0f ? load / down : 0f, outLine > 0f ? load / outLine : 0f);
    }

    /// <summary>A toxic coma: the load at or past the coma line, where the brain drains.</summary>
    public bool InComa(EntityUid body)
    {
        var line = _consciousnessToxinOut;
        return line > 0f && GetLoad(body) >= line && !_mobState.IsDead(body);
    }

    /// <summary>The toxic coma's brain drain, oxygenation a second.</summary>
    public float DrainRate(EntityUid body)
    {
        var seconds = _brainToxinSeconds;
        return seconds > 0f && InComa(body) ? 1f / seconds : 0f;
    }

    /// <summary>
    /// The clearing organ as clearance sees it: none, or its band. One carrying no Wolfmed organ data counts as
    /// working.
    /// </summary>
    public WolfmedLiverState GetLiver(EntityUid body)
    {
        if (GetClearingOrgan(body) is not { } clearing)
            return WolfmedLiverState.None;

        return clearing.Health?.Band switch
        {
            WolfmedOrganBand.Failed => WolfmedLiverState.Failed,
            WolfmedOrganBand.Impaired => WolfmedLiverState.Impaired,
            _ => WolfmedLiverState.Working,
        };
    }

    /// <summary>
    /// Poison cleared a second: wolfmed.toxin_clearance through a working clearing organ, times the organ's
    /// clearanceFactor and its impairedClearanceFactor while it is impaired, nothing through a failed or missing one.
    /// Nothing for the dead or a machine.
    /// </summary>
    public float GetClearanceRate(EntityUid body)
    {
        if (_mobState.IsDead(body) || _shutdown.IsMechanical(body) || GetClearingOrgan(body) is not { } clearing)
            return 0f;

        var rate = MathF.Max(0f, _toxinClearance);
        if (clearing.Health is not { } health)
            return rate;

        rate *= MathF.Max(0f, health.ClearanceFactor);
        return health.Band switch
        {
            WolfmedOrganBand.Failed => 0f,
            WolfmedOrganBand.Impaired => rate * Math.Clamp(health.ImpairedClearanceFactor, 0f, 1f),
            _ => rate,
        };
    }

    /// <summary>
    /// The slot the body's prototype fills with its clearing organ, a liver or an organ whose Wolfmed data says
    /// clearsToxins ("liver"; the Moyo's "vent"), so the analyzer can name what a body without one is missing. Null
    /// when the body has no prototype or the prototype no such organ.
    /// </summary>
    public string? GetClearanceSlot(EntityUid body)
    {
        if (!TryComp(body, out BodyComponent? bodyComponent) || bodyComponent.Prototype is not { } id ||
            !_proto.TryIndex(id, out var prototype))
            return null;

        foreach (var part in prototype.Slots.Values)
        {
            foreach (var (slot, organId) in part.Organs)
            {
                if (!_proto.TryIndex(organId, out EntityPrototype? organ))
                    continue;

                if (organ.TryComp<LiverComponent>(out _, _factory) ||
                    organ.TryComp(out WolfmedOrganComponent? health, _factory) && health.ClearsToxins)
                    return slot;
            }
        }

        return null;
    }

    /// <summary>
    /// The organ clearing toxin, with its Wolfmed data when it has any: the first with a LiverComponent, else the
    /// first whose data says clearsToxins. Null when the body holds neither.
    /// </summary>
    private (EntityUid Organ, WolfmedOrganComponent? Health)? GetClearingOrgan(EntityUid body)
    {
        (EntityUid, WolfmedOrganComponent?)? flagged = null;
        foreach (var (organ, _) in _body.GetBodyOrgans(body))
        {
            TryComp(organ, out WolfmedOrganComponent? health);
            if (HasComp<LiverComponent>(organ))
                return (organ, health);

            if (flagged is null && health is { ClearsToxins: true })
                flagged = (organ, health);
        }

        return flagged;
    }

    /// <summary>One clearance step: the clearing organ takes Poison out of the body. Called from the life tick.</summary>
    public void Clear(EntityUid body, float seconds)
    {
        var load = GetLoad(body);
        if (load <= 0f || seconds <= 0f)
            return;

        var amount = MathF.Min(load, GetClearanceRate(body) * seconds);
        if (amount < 0.01f)
            return;

        _damageable.ChangeDamage(body,
            new DamageSpecifier { DamageDict = { [Poison] = FixedPoint2.New(-amount) } },
            ignoreResistances: true,
            interruptsDoAfters: false);
    }
}
