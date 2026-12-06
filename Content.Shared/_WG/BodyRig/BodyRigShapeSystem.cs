using Content.Shared._DV.Clothing.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Physics;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;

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

    /// <summary>What is added to the chance a shove fails, for each time a human's size its target is larger.</summary>
    private const float ShoveShare = 0.15f;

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
    public void SetSize(Entity<BodyRigShapeComponent> ent, float size)
    {
        if (ent.Comp.Size == size)
            return;

        ent.Comp.Size = size;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent, alsoFriction: true);
        _hunger.WgRefreshNeeds(ent);
    }

    /// <summary>A body's size to a human's: 1 for any that isn't custom.</summary>
    public float Size(EntityUid uid)
    {
        return CompOrNull<BodyRigShapeComponent>(uid)?.Size ?? 1f;
    }

    /// <summary>What a body uses of food, water, the air in its tank and a jetpack's fuel, to what a human does.</summary>
    public float Needs(EntityUid? uid)
    {
        return uid is { } body ? BodyRigSize.Needs(Size(body)) : 1f;
    }

    /// <summary>What the sizes of two bodies add to the chance that one fails to shove the other.</summary>
    public float ShoveResistance(EntityUid user, EntityUid target)
    {
        return (Size(target) - Size(user)) * ShoveShare;
    }

    /// <summary>How much what a body wears or holds slows it: more than a human, if it is smaller.</summary>
    public (float Walk, float Run) Burden(EntityUid uid, float walk, float run)
    {
        var burden = BodyRigSize.Burden(Size(uid));
        return (Slowed(walk), Slowed(run));

        float Slowed(float modifier)
        {
            return modifier < 1f ? Math.Max(0f, 1f - (1f - modifier) * burden) : modifier;
        }
    }

    /// <summary>Whether a body was made with nothing to wear this slot on.</summary>
    public bool IsClosed(EntityUid uid, SlotFlags slot)
    {
        return (CompOrNull<BodyRigShapeComponent>(uid)?.Closed & slot) > 0;
    }
}
