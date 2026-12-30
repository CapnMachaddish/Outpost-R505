using System.Linq;
using System.Numerics;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Server._WG.BodyRig;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

/// <summary>
/// Swaps a body's parts and organs for the augments its profile picked, then puts its implants in. The old part or
/// organ is cut loose from the body before it is deleted, so its loss doesn't read as an injury; a hand keeps what it
/// holds. A custom body's limbs are fitted before, so each augment goes in the limb it was picked for.
/// </summary>
public sealed partial class WGAugmentSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private AutoSurgeonSystem _autoSurgeon = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;
    [Dependency] private WoundDamageProjectionSystem _projection = default!;

    private static readonly ProtoId<BodyPartProfilePrototype> PlatedProfile = "CyberneticBodyPartProfile";
    private static readonly ProtoId<FractureProfilePrototype> PlatedFractures = "CyberneticFractureProfile";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, WGApplyAugmentsEvent>(OnApplyAugments);
        InitializePersistence();
        InitializePaid();
        InitializeScavenge();
        InitializeExtract();
        InitializeBioGrafts();
    }

    private void OnApplyAugments(Entity<BodyComponent> ent, ref WGApplyAugmentsEvent args)
    {
        if (LifeStage(ent) < EntityLifeStage.MapInitialized || TerminatingOrDeleted(ent))
            return;

        Apply(ent, args.Profile);
    }

    /// <summary>Puts a profile's augments in a body whose limbs are the ones it has from now on.</summary>
    private void Apply(Entity<BodyComponent> ent, HumanoidCharacterProfile profile)
    {
        var digitigrade = WGAugmentRules.Digitigrade(profile, _proto);
        foreach (var (slot, choice) in profile.Augments.OrderBy(a => a.Key))
        {
            if (!_proto.TryIndex(choice.Augment, out var augment))
                continue;

            switch (augment.Kind)
            {
                case WGAugmentKind.Limb when augment.Part is { } part:
                    if (ReplaceLimb(ent, slot, part) is { } limb && choice.Style is { } style && _proto.TryIndex(style, out var styleProto))
                        StyleLimb(ent, limb, styleProto, digitigrade);
                    break;
                case WGAugmentKind.Plating when slot.Slot == WGAugmentSlot.Chest:
                    PlateTorso(ent);
                    break;
                case WGAugmentKind.Missing:
                    if (FindLimb(ent, slot) is { } missing)
                    {
                        TryComp<BodyRigLimbsComponent>(ent, out var limbs);
                        if (limbs != null && !_bodyRig.Lose((ent, limbs), missing.Id))
                            break;

                        CutLoose(ent, missing, keepHands: false);
                        if (limbs != null)
                            _bodyRig.Lost((ent, limbs));
                    }
                    break;
                case WGAugmentKind.Organ when augment.Organ is { } organ:
                    ReplaceOrgan(ent, slot.Slot, organ);
                    break;
            }
        }

        // Implants go in after the limbs they sit in.
        var claimed = WGAugmentRules.ClaimedSlots(profile.TraitPreferences, _proto);
        var torso = TorsoSlots(ent, profile, claimed);
        foreach (var pick in profile.AugmentImplants.OrderBy(i => i.Augment.Id).ThenBy(i => i.Index))
        {
            if (_proto.TryIndex(pick.Augment, out var implant)
                && Surgeon(implant) is { } surgeon
                && UpgradeTarget(ent, implant, pick.Index) is { } target
                && HostFits(ent, implant, pick, profile, claimed)
                && (implant.Slot != WGAugmentSlot.Chest || torso-- > 0))
                _autoSurgeon.WgApplyUpgrade(ent, surgeon, target);
        }
    }

    /// <summary>Gives a living torso a cybernetic limb's wounds and fractures. Its organs stay as they are.</summary>
    private void PlateTorso(Entity<BodyComponent> body)
    {
        foreach (var (torso, _) in _body.GetBodyChildrenOfType(body, BodyPartType.Torso, body.Comp))
        {
            if (!TryComp(torso, out WoundableComponent? woundable) || _traits.IsMechanical((torso, woundable)))
                continue;

            woundable.Profile = PlatedProfile;
            Dirty(torso, woundable);
            EnsureComp<WolfmedBodyPartComponent>(torso).FractureProfile = PlatedFractures;
            EnsureComp<WolfmedPlatedPartComponent>(torso);
            // Reads the new profile, which feels no pain.
            _projection.OnPartInserted(torso, body);
        }
    }

    /// <summary>How many implants a body's torso takes. A custom body's hands beyond two leave room for fewer.</summary>
    private int TorsoSlots(Entity<BodyComponent> body,
        HumanoidCharacterProfile profile,
        Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>> claimed)
    {
        if (!_cfg.GetCVar(BodyRigCVars.ShapeStats) || CompOrNull<BodyRigLimbsComponent>(body)?.Body is not { } rig)
            return int.MaxValue;

        return WGAugmentRules.ImplantSlots(WGAugmentSlot.Chest,
            profile.Augments,
            claimed,
            _proto,
            true,
            spareHands: WGAugmentLayout.SpareHands(rig));
    }

    /// <summary>
    /// Whether an implant goes in the limb it was picked for. For a custom body this was left open until its limbs
    /// were known.
    /// </summary>
    private bool HostFits(Entity<BodyComponent> body,
        WGAugmentPrototype implant,
        WGAugmentPick pick,
        HumanoidCharacterProfile profile,
        Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>> claimed)
    {
        if (CompOrNull<BodyRigLimbsComponent>(body)?.Body is not { } rig || !WGAugmentLayout.IsLimb(implant.Slot))
            return true;

        var place = new WGAugmentPlace(implant.Slot, pick.Index);
        var above = WGAugmentLayout.Above(rig, WGAugmentLayout.Parts(rig), place);
        return WGAugmentRules.HostFits(implant,
            WGAugmentRules.Synthetic(profile.Species, place, profile.Augments, claimed, _proto, _factory, profile.Biotype, true, above));
    }

    /// <summary>The part or organ an implant works on, in the nth of the body's limbs in its slot; null if it has none.</summary>
    private EntityUid? UpgradeTarget(Entity<BodyComponent> body, WGAugmentPrototype implant, int index)
    {
        if (Surgeon(implant) is not { } surgeon)
            return null;

        return surgeon.TargetOrgan == null && WGAugmentLayout.SlotOf(surgeon.TargetBodyPart, surgeon.TargetBodyPartSymmetry) is { } slot
            ? FindLimb(body, new WGAugmentPlace(slot, (byte) index))?.Id
            : index == 0 ? _autoSurgeon.WgUpgradeTarget(body, surgeon) : null;
    }

    /// <summary>The limb a body has at a place. A lost limb of a custom body leaves its place empty.</summary>
    public (EntityUid Id, BodyPartComponent Component)? FindLimb(Entity<BodyComponent> body, WGAugmentPlace place)
    {
        if (WGAugmentLayout.Limb(place.Slot) is not { } limb)
            return null;

        if (TryComp<BodyRigLimbsComponent>(body, out var limbs))
        {
            return _bodyRig.LimbAt((body, limbs), limb.Type, limb.Side, place.Index) is { } fitted
                ? (fitted, Comp<BodyPartComponent>(fitted))
                : null;
        }

        foreach (var part in _body.GetBodyChildrenOfType(body, limb.Type, body.Comp, limb.Side))
            return place.Index == 0 ? part : null;
        return null;
    }

    /// <summary>The limbs a body has in an augment's slot, or 1 for what it has one of.</summary>
    private int Count(Entity<BodyComponent> body, WGAugmentSlot slot)
    {
        return WGAugmentLayout.Limb(slot) is { } limb && CompOrNull<BodyRigLimbsComponent>(body)?.Body is { } rig
            ? BodyRigRules.Limbs(rig, limb.Type, limb.Side).Count
            : 1;
    }

    /// <summary>The part a missing limb in the slot would hang from: the torso, or the arm or leg for a hand or foot.</summary>
    private EntityUid? LimbParent(Entity<BodyComponent> body, WGAugmentSlot slot)
    {
        if (WGAugmentRules.LimbAbove(slot) is { } limb)
            return FindLimb(body, limb)?.Id;

        var torso = _body.GetBodyChildrenOfType(body, BodyPartType.Torso, body.Comp).FirstOrDefault().Id;
        return torso.Valid ? torso : null;
    }

    /// <summary>The autosurgeon component an upgrade augment installs from.</summary>
    private AutoSurgeonComponent? Surgeon(WGAugmentPrototype augment)
    {
        return augment.Autosurgeon is { } id
               && _proto.TryIndex(id, out var entity)
               && entity.TryComp(out AutoSurgeonComponent? surgeon, _factory)
            ? surgeon
            : null;
    }

    /// <summary>Replaces the slot's limb with a fresh one of the given prototype; the new limb, or null if it failed.</summary>
    private EntityUid? ReplaceLimb(Entity<BodyComponent> body, WGAugmentPlace place, EntProtoId proto)
    {
        var slot = place.Slot;
        var slotId = WGAugmentRules.PartSlot(slot);
        EntityUid? parent;
        var found = FindLimb(body, place);
        if (found is { } limbThere && MetaData(limbThere.Id).EntityPrototype?.ID == proto.Id)
            return limbThere.Id;

        // A custom body has the limbs it is drawn with: one it lacks isn't added, and what hangs from one stays.
        if (TryComp<BodyRigLimbsComponent>(body, out var limbs))
            return found is { } fitted ? _bodyRig.ReplaceLimb((body, limbs), fitted.Id, proto) : null;

        if (place.Index > 0)
            return null;

        if (found is { } old)
        {
            parent = _body.GetParentPartOrNull(old.Id);
            slotId = old.Component.ParentSlot?.Id ?? slotId;
            CutLoose(body, old, keepHands: true);
        }
        else
        {
            parent = LimbParent(body, slot);
        }

        if (parent is not { Valid: true } parentUid || !TryComp(parentUid, out BodyPartComponent? parentPart))
            return null;

        var limb = SpawnAttachedTo(proto, new EntityCoordinates(body, Vector2.Zero));
        if (!TryComp(limb, out BodyPartComponent? limbPart)
            || !_body.AttachPart(parentUid, slotId, limb, parentPart, limbPart))
        {
            Del(limb);
            return null;
        }

        return limb;
    }

    /// <summary>Gives a limb and the parts under it the style's sprites, so a severed one keeps its look.</summary>
    private void StyleLimb(EntityUid body, EntityUid limb, WGAugmentStylePrototype style, bool digitigrade)
    {
        TryComp(body, out HumanoidAppearanceComponent? humanoid);
        foreach (var (part, comp) in _body.GetBodyPartChildren(limb))
        {
            if (comp.ToHumanoidLayers() is not { } layer)
                continue;

            if (WGAugmentRules.Look(style, layer, digitigrade, humanoid, _proto) is not { } look)
                continue;

            var appearance = EnsureComp<BodyPartAppearanceComponent>(part);
            appearance.Type = layer;
            appearance.ID = look.Id;
            appearance.Color = look.Color;
            Dirty(part, appearance);
        }
    }

    /// <summary>Takes a limb off without it reading as an injury. A replaced limb's hand keeps what it holds.</summary>
    private void CutLoose(Entity<BodyComponent> body, (EntityUid Id, BodyPartComponent Component) limb, bool keepHands)
    {
        if (!keepHands)
        {
            foreach (var (_, comp) in _body.GetBodyPartChildren(limb.Id, limb.Component))
            {
                if (comp.PartType == BodyPartType.Hand && comp.ParentSlot is { } handSlot)
                    _hands.RemoveHand(body, SharedBodySystem.GetPartSlotContainerId(handSlot.Id));
            }
        }

        _body.WgCutLoose(body, limb.Id, body.Comp, limb.Component);
    }

    private void ReplaceOrgan(Entity<BodyComponent> body, WGAugmentSlot slot, EntProtoId proto)
    {
        if (WGAugmentRules.OrganSlot(slot) is not { } organSlot)
            return;

        var partType = WGAugmentRules.PartSlot(slot) == "head" ? BodyPartType.Head : BodyPartType.Torso;
        if (_body.GetBodyChildrenOfType(body, partType, body.Comp).FirstOrDefault() is not { Id.Valid: true } part
            || !_containers.TryGetContainer(part.Id, SharedBodySystem.GetOrganContainerId(organSlot), out var container))
            return;

        foreach (var old in container.ContainedEntities.ToList())
        {
            if (MetaData(old).EntityPrototype?.ID == proto.Id)
                return;

            _body.WgDeleteOrgan(body, old);
        }

        var organ = SpawnAttachedTo(proto, new EntityCoordinates(body, Vector2.Zero));
        if (!_body.InsertOrgan(part.Id, organ, organSlot, part.Component))
            Del(organ);
    }

}
