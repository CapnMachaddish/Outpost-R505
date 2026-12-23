using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._White.Standing;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Wolfmed.Consciousness;

/// <summary>
/// Raised on a body after every other speed modifier, from the marked line in
/// <c>MovementSpeedModifierSystem.RefreshMovementSpeedModifiers</c>. A handler may raise or lower the final
/// modifiers; the base speeds are there to turn a floor speed into a modifier. The slowdowns are the part of the
/// modifiers that came from factors below 1.
/// </summary>
[ByRefEvent]
public record struct WolfmedSpeedFloorEvent(float BaseWalk, float BaseSprint, float Walk, float Sprint,
    float WalkSlowdown = 1f, float SprintSlowdown = 1f);

/// <summary>Lets a Downed body always crawl, however hurt, until it is Unconscious or has no working limbs.</summary>
// While Downed the crawl never falls under wolfmed.crawl_floor of the normal Downed crawl; with no working leg the
// body drags itself on its arms at exactly that; with no working arm and no working leg it cannot move.
/// <remarks>
/// Shitmed sets a body's base speed from its enabled legs, so a body with none has a base of 0 and no modifier can
/// move it. The marked line in <c>SharedBodySystem.UpdateMovementSpeed</c> gives a wound host
/// <see cref="LeglessBase"/> instead, and this system sets the actual speed.
/// </remarks>
public sealed partial class WolfmedCrawlSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private BodyPartFunctionalitySystem _functionality = default!;
    [Dependency] private WolfmedBodyPainSystem _bodyPain = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedWolfmedConsciousnessSystem _consciousness = default!;

    /// <summary>The base a legless wound host gets in place of Shitmed's 0: a healthy body's.</summary>
    public static (float Walk, float Sprint, float Acceleration) LeglessBase =>
        (MovementSpeedModifierComponent.DefaultBaseWalkSpeed, MovementSpeedModifierComponent.DefaultBaseSprintSpeed,
            MovementSpeedModifierComponent.DefaultAcceleration);

    /// <summary>Bodies whose limbs were switched on or off this tick, refreshed once the switch has landed.</summary>
    private readonly HashSet<EntityUid> _refresh = new();

    private readonly List<EntityUid> _refreshing = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WoundHostComponent, WolfmedSpeedFloorEvent>(OnSpeedFloor);
        SubscribeLocalEvent<WoundableComponent, BodyPartEnableChangedEvent>(OnPartEnableChanged);
    }

    /// <summary>
    /// An arm switching on or off moves the legless crawl, and a leg or whatever else carries the body decides whether
    /// it is Downed for lost legs. The part's own flag is set by another subscriber, maybe after this one, so the
    /// refresh waits for the update.
    /// </summary>
    private void OnPartEnableChanged(Entity<WoundableComponent> part, ref BodyPartEnableChangedEvent args)
    {
        if (CompOrNull<BodyPartComponent>(part)?.Body is { } body)
            _refresh.Add(body);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_refresh.Count == 0)
            return;

        // Copied out first: what a refresh sets off may switch another part.
        _refreshing.Clear();
        _refreshing.AddRange(_refresh);
        _refresh.Clear();
        foreach (var body in _refreshing)
        {
            if (TerminatingOrDeleted(body))
                continue;

            // The end of an EMP changes no wound, so a cybernetic leg would go on counting as lost.
            _functionality.Refresh(body);
            _movement.RefreshMovementSpeedModifiers(body);
            // A part switched off with no damage to go with it (an EMP, a custom body's switch) raises nothing else
            // consciousness reads, so the lost legs would wait for some unrelated change.
            _consciousness.Refresh(body);
        }
    }

    private void OnSpeedFloor(Entity<WoundHostComponent> ent, ref WolfmedSpeedFloorEvent args)
    {
        if (!TryComp(ent, out BodyComponent? body) || body.RequiredLegs <= 0 ||
            args.BaseWalk <= 0f || args.BaseSprint <= 0f)
            return;

        var downed = HasComp<WolfmedDownedComponent>(ent);
        if (!downed)
            return;

        var legs = HasWorkingLimb(ent, BodyPartType.Leg, body.LegEntities);
        if (!legs)
        {
            // Arms only, or what a custom body grasps with: exactly the floor, or nothing with none to pull with.
            var arms = HasWorkingLimb(ent, BodyPartType.Arm, _body.WgGraspers((ent, body)));
            var (walk, sprint) = arms ? Floor(ent, downed) : (0f, 0f);
            args.Walk = walk / args.BaseWalk;
            args.Sprint = sprint / args.BaseSprint;
            return;
        }

        var (floorWalk, floorSprint) = Floor(ent, true);
        args.Walk = MathF.Max(args.Walk, floorWalk / args.BaseWalk);
        args.Sprint = MathF.Max(args.Sprint, floorSprint / args.BaseSprint);
    }

    /// <summary>The floor as speeds: the CVar's share of a healthy body's crawl, with a running adrenaline burst.</summary>
    private (float Walk, float Sprint) Floor(EntityUid body, bool downed)
    {
        var share = MathF.Max(0f, _cfg.GetCVar(WolfmedCVars.CrawlFloor)) *
                    (CompOrNull<LayingDownComponent>(body)?.SpeedModify ?? 1f);
        if (downed && _bodyPain.HasAdrenaline(body))
            share *= _bodyPain.AdrenalineCrawlMultiplier;

        return (share * MovementSpeedModifierComponent.DefaultBaseWalkSpeed,
            share * MovementSpeedModifierComponent.DefaultBaseSprintSpeed);
    }

    /// <summary>
    /// A limb of this type, or one of <paramref name="others"/>, is attached, switched on, and not disabled by its wounds.
    /// </summary>
    public bool HasWorkingLimb(EntityUid body, BodyPartType type, HashSet<EntityUid>? others = null)
    {
        foreach (var (part, bodyPart) in _body.GetBodyChildren(body))
        {
            if ((bodyPart.PartType == type || others?.Contains(part) == true) && bodyPart.Enabled &&
                _functionality.GetState(part) != BodyPartFunctionalityState.Disabled)
                return true;
        }

        return false;
    }
}

/// <summary>
/// Playtest 2: what counts towards Shitmed switching a wound host's limb off. Burns never do: they slow the hand or
/// the leg through its wounds instead (<see cref="Wounds.WolfmedLimbPenaltyBehavior"/>), and the limb works until it
/// is actually destroyed or crumbles. Read by the marked line in <c>SharedBodySystem.CheckBodyPart</c>.
/// </summary>
public static class WolfmedLimbIntegrity
{
    public static readonly ProtoId<DamageGroupPrototype> BurnGroup = "Burn";

    /// <summary>The part's total damage less its burn group.</summary>
    public static FixedPoint2 ForEnable(DamageableComponent damageable, IPrototypeManager prototypes)
    {
        var total = damageable.TotalDamage;
        if (!prototypes.TryIndex(BurnGroup, out var group))
            return total;

        foreach (var type in group.DamageTypes)
        {
            if (damageable.Damage.DamageDict.TryGetValue(type, out var amount))
                total -= amount;
        }

        return FixedPoint2.Max(total, FixedPoint2.Zero);
    }

    /// <summary>
    /// Share of a limb's max damage at which it switches off. Shitmed's flat 90 is out of reach of a hand or a foot,
    /// which store at most 60.
    /// </summary>
    public const float DisableFraction = 0.8f;

    /// <summary>
    /// Lowers Shitmed's switch-off and switch-on lines for an arm, hand, leg or foot to
    /// <see cref="DisableFraction"/> of its max damage, keeping the gap between them in proportion.
    /// </summary>
    public static void ScaleLines(IEntityManager entities, Entity<BodyPartComponent> part, ref float disableLine, ref float enableLine)
    {
        if (part.Comp.PartType is not (BodyPartType.Arm or BodyPartType.Hand or BodyPartType.Leg or BodyPartType.Foot) ||
            !entities.TryGetComponent(part, out WolfmedBodyPartComponent? data) || data.MaxDamage <= FixedPoint2.Zero ||
            disableLine <= 0f)
            return;

        var scaled = data.MaxDamage.Float() * DisableFraction;
        if (scaled >= disableLine)
            return;

        enableLine *= scaled / disableLine;
        disableLine = scaled;
    }
}
