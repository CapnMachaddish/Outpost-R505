using Content.Shared._DV.Clothing.Events;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Intimacy;
using Content.Shared.Inventory.Events;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Closes the slots a custom body has nothing to wear on, keeps the larger circle a large one is hit in from getting
/// in its way, and says what its size means to its wearer.
/// </summary>
public sealed partial class BodyRigShapeSystem : EntitySystem
{
    /// <summary>The fixture that moves a mob.</summary>
    public const string BodyFixture = "fix1";

    /// <summary>The fixture a body larger than that is hit in. It is hit by what hits mobs, and blocks nothing.</summary>
    public const string HitFixture = "wgBodyRigHit";

    public const int HitLayer = (int) CollisionGroup.MobLayer;

    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private HungerSystem _hunger = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodyRigShapeComponent, IsEquippingAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<BodyRigShapeComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<BodyRigShapeComponent, ModifyClothingSlowdownEvent>(OnModifyClothingSlowdown);
    }

    private void OnEquipAttempt(Entity<BodyRigShapeComponent> ent, ref IsEquippingAttemptEvent args)
    {
        if (args.EquipTarget != ent.Owner || (ent.Comp.Closed & args.SlotFlags) == 0)
            return;

        args.Reason = "wg-body-rig-slot-closed";
        args.Cancel();
    }

    /// <summary>Some systems give every fixture of a mob a mask, such as space wind; this one still blocks nothing.</summary>
    private void OnPreventCollide(Entity<BodyRigShapeComponent> ent, ref PreventCollideEvent args)
    {
        if ((args.OtherFixture.CollisionMask & HitLayer) == 0
            && TryComp<FixturesComponent>(ent, out var fixtures)
            && fixtures.Fixtures.TryGetValue(HitFixture, out var hit)
            && hit == args.OurFixture)
        {
            args.Cancelled = true;
        }
    }

    private void OnModifyClothingSlowdown(Entity<BodyRigShapeComponent> ent, ref ModifyClothingSlowdownEvent args)
    {
        (args.WalkModifier, args.RunModifier) = Burden(ent, args.WalkModifier, args.RunModifier);
    }

    /// <summary>Gives a body its size, a human's being 1.</summary>
    public void SetSize(Entity<BodyRigShapeComponent> ent, CharacterSizeMetrics size)
    {
        if (ent.Comp.Metrics == size)
            return;

        ent.Comp.Metrics = size;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent, alsoFriction: true);
        _hunger.WgRefreshNeeds(ent);
    }

    /// <summary>Dimensions after fitting a profile, or the species baseline.</summary>
    public CharacterSizeMetrics Metrics(EntityUid uid)
    {
        return CompOrNull<BodyRigShapeComponent>(uid)?.Metrics ?? CharacterSizeMetrics.Standard;
    }

    /// <summary>Use the same localized build in the editor and on examination.</summary>
    public string BuildName(SizeCategory category) => Loc.GetString($"wg-size-{category.ToString().ToLowerInvariant()}");

    /// <summary>Display real fixture mass and estimated height for medical scans and scales.</summary>
    public string Measurements(EntityUid uid)
    {
        var mass = MathF.Round(CompOrNull<PhysicsComponent>(uid)?.FixturesMass ?? 0f, 1);
        return HasComp<HumanoidAppearanceComponent>(uid)
            ? Loc.GetString("wg-size-measured", ("height", Metrics(uid).Centimetres), ("mass", mass))
            : Loc.GetString("wg-size-mass-only", ("mass", mass));
    }

    /// <summary>Mass relative to the species.</summary>
    public float Size(EntityUid uid)
    {
        return Metrics(uid).Mass;
    }

    /// <summary>What a body uses of the air in its tank and a jetpack's fuel, to what a human does.</summary>
    public float Needs(EntityUid? uid)
    {
        return uid is { } body ? Metrics(body).Needs : 1f;
    }

    /// <summary>What a body uses of food and water, to what a human does.</summary>
    public float Appetite(EntityUid? uid, bool thirst = false)
    {
        if (uid is not { } body)
            return 1f;

        var appetite = Metrics(body).Appetite;
        if (TryComp<PregnancyStageComponent>(body, out var stage))
            appetite *= thirst ? stage.Thirst : stage.Hunger;

        return appetite;
    }

    /// <summary>Trauma threshold, blood volume and limb toughness, to its species'. Set by the server when it fits the body.</summary>
    public float Toughness(EntityUid uid)
    {
        return CompOrNull<BodyRigShapeComponent>(uid)?.Toughness ?? 1f;
    }

    /// <summary>How much faster each of a body's wounds bleeds, to its species'.</summary>
    public float Bleeding(EntityUid uid)
    {
        return Metrics(uid).Bleeding;
    }

    /// <summary>What the sizes of two bodies add to the chance that one fails to shove the other.</summary>
    public float ShoveResistance(EntityUid user, EntityUid target)
    {
        var body = Metrics(target);
        var resistance = body.Resistance - Metrics(user).Resistance;
        if (body.Imbalance > 0f && EntityManager.System<SharedCharacterSizeSystem>().IndoorPenalty(target) > 0f)
            resistance -= body.Imbalance;

        return resistance;
    }

    /// <summary>How much what a body wears or holds slows it: more than a human, if it is smaller.</summary>
    public (float Walk, float Run) Burden(EntityUid uid, float walk, float run)
    {
        var burden = Metrics(uid).Burden;
        return (Slowed(walk), Slowed(run));

        float Slowed(float modifier)
        {
            return modifier is > 0f and < 1f ? Math.Max(0f, 1f - (1f - modifier) * burden) : modifier;
        }
    }

    /// <summary>Whether a body was made with nothing to wear this slot on.</summary>
    public bool IsClosed(EntityUid uid, SlotFlags slot)
    {
        return (CompOrNull<BodyRigShapeComponent>(uid)?.Closed & slot) > 0;
    }
}
