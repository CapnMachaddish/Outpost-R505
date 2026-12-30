using Content.Server.Bible.Components;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared._WG.Xenobiology.Components;
using Content.Shared._WG.Xenonids;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.RaceFelionoid;

/// <summary>What a Felionoid can take for prey: which animals belong to someone, and who is too big to bring down.</summary>
public sealed partial class WGPreySystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;

    private const string PetFaction = "PetsNT";

    /// <summary>
    /// Whether an animal is somebody's: a ship's pet, a familiar, a tamed slime, an animal with a name of its own, or one that
    /// wears something, such as a collar. People are nobody's pets.
    /// </summary>
    public bool IsPet(EntityUid uid)
    {
        if (HasComp<HumanoidAppearanceComponent>(uid))
            return false;

        if (HasComp<FamiliarComponent>(uid) || _faction.IsMember(uid, PetFaction)
            || TryComp<SlimeComponent>(uid, out var slime) && slime.Tamer != null
            || TryComp<GrammarComponent>(uid, out var grammar) && grammar.ProperNoun == true)
            return true;

        return TryComp<InventoryComponent>(uid, out var inventory)
               && _inventory.GetSlotEnumerator((uid, inventory)).NextItem(out _);
    }

    /// <summary>
    /// Whether a body is too big to hold down: a Xenonid, a cyborg, anything heavier than the limit, or a beast that takes more
    /// than <paramref name="maxHealth"/> damage to kill, as many big ones weigh nearly nothing.
    /// </summary>
    public bool IsTooBig(EntityUid uid, float maxMass, float maxHealth)
    {
        if (!HasComp<HumanoidAppearanceComponent>(uid) && _thresholds.TryGetThresholdForState(uid, MobState.Dead, out var dead)
            && dead.Value > maxHealth)
            return true;

        return HasComp<XenoComponent>(uid) || HasComp<BorgChassisComponent>(uid)
               || _size.TryGetSize(uid, out var size) && !_size.IsHumanoidSized(size)
               || TryComp<PhysicsComponent>(uid, out var body) && body.FixturesMass > maxMass;
    }
}
