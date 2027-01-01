using Content.Shared.Armor;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Wolfmed.Targeting;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Wolfmed.Armor;

/// <summary>Armours a wound host's localized damage on the equipped item, once routing resolved the struck part.</summary>
/// <remarks>
/// HOOK 10's other half. SharedArmorSystem armours only the systemic types for a wound host and returns early,
/// so the localized types (Blunt, Slash, Piercing, Heat, Cold, Shock, Caustic) would otherwise reach the part
/// unarmoured. WoundDamageRoutingSystem relays PartDamageModifyEvent to the wearer's inventory; this system is
/// the only subscriber of that relayed pair. Lives in _WG rather than inside SharedArmorSystem so the upstream
/// file keeps exactly the edit PLAN §3 HOOK 10 authorises — and because Onyx's own registration site
/// (SharedArmorSystem.cs:30) would be a duplicate directed subscription and crash the server at start.
/// P3-D5 (Option B): an armour may declare an ordered PartModifiers list whose first match wins, and its global
/// Modifiers reach a part only when Coverage/CoverageSymmetry admit it. Both branches wrap PenetrateArmor (D23)
/// or every AP weapon silently stops working. Onyx's MaskComponent.IsToggled gate is deliberately not ported.
/// </remarks>
public sealed partial class WolfmedPartArmorSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WoundTargetResolver _targets = default!;

    private static readonly BodyPartType[] InTorso = [BodyPartType.Torso];

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ArmorComponent, InventoryRelayedEvent<PartDamageModifyEvent>>(OnPartDamageModify);
    }

    /// <summary>Applies this armour's per-part or global penetration-adjusted modifiers to the routed part's damage.</summary>
    private void OnPartDamageModify(EntityUid uid, ArmorComponent component, InventoryRelayedEvent<PartDamageModifyEvent> args)
    {
        var worn = Worn(uid, args.Args.Part);
        if (worn is { Length: 0 })
            return;

        foreach (var profile in component.PartModifiers) // Onyx SharedArmorSystem.cs:114-122, first match wins.
        {
            if (profile.Parts.Count != 0 && !Includes(profile.Parts, args.Args.PartType, worn) ||
                profile.Symmetry.Count != 0 && !profile.Symmetry.Contains(args.Args.Symmetry))
                continue;

            args.Args.Damage = DamageSpecifier.ApplyModifierSet(args.Args.Damage,
                DamageSpecifier.PenetrateArmor(profile.Modifiers, args.Args.ArmorPenetration)); // D23
            return;
        }

        // The coverage gate scopes the global fallback only, matching Onyx's <Onyx-ArmorGlobalProtection> comment;
        // moving it above the loop makes a partModifiers entry unreachable on any part outside Coverage.
        if (!Covers(component, args.Args.PartType, args.Args.Symmetry, worn))
            return;

        args.Args.Damage = DamageSpecifier.ApplyModifierSet(args.Args.Damage,
            DamageSpecifier.PenetrateArmor(component.Modifiers, args.Args.ArmorPenetration));
    }

    /// <summary>Whether worn armour protects a part of its wearer.</summary>
    public bool Protects(Entity<ArmorComponent> armor, EntityUid part, BodyPartComponent comp)
    {
        return Covers(armor.Comp, comp.PartType, comp.Symmetry, Worn(armor, part));
    }

    /// <summary>
    /// The body parts an item has to be made for to protect a part of a custom body, by what that wears in the item's
    /// slot. Empty if it wears nothing there; null if it goes by its type. A head that isn't drawn is in the torso.
    /// </summary>
    public BodyPartType[]? Worn(EntityUid item, EntityUid part)
    {
        // A custom body's limb that was put on another body is armoured as that one's.
        if (CompOrNull<BodyPartComponent>(part)?.Body is not { } body || !_body.WgHasCustomBody(body))
            return null;

        if (_targets.IsHidden(body, part) && _targets.TryResolveExact(body, TargetBodyPart.Torso, out var torso))
            return Worn(item, torso) ?? InTorso;

        if (!TryComp<BodyRigWearsComponent>(part, out var wears)
            || !_containers.TryGetContainingContainer((item, null, null), out var slot)
            || BodyRigRules.WarpedIndex(slot.ID) is var index && (index < 0 || index >= wears.Armor.Length))
        {
            return null;
        }

        return wears.Armor[index];
    }

    /// <summary>As <see cref="Includes(HashSet{BodyPartType}, BodyPartType)"/>, for a part that wears something there.</summary>
    public static bool Includes(HashSet<BodyPartType> parts, BodyPartType type, BodyPartType[]? worn)
    {
        return worn == null ? Includes(parts, type) : worn.Length > 0 && Array.TrueForAll(worn, parts.Contains);
    }

    /// <summary>
    /// Whether a list of body parts takes in a part of this type. A custom body's tail and segments, which no armour
    /// is made for, count as the torso.
    /// </summary>
    public static bool Includes(HashSet<BodyPartType> parts, BodyPartType type)
    {
        return parts.Contains(type) || type is BodyPartType.Tail or BodyPartType.Segment && parts.Contains(BodyPartType.Torso);
    }

    /// <summary>Whether this armour's global modifiers reach the given part. Unset or empty covers everything.</summary>
    /// <remarks>Public since P6, so the coverage content pass can be asserted against the shipped prototypes.</remarks>
    public static bool Covers(ArmorComponent component, BodyPartType type, BodyPartSymmetry symmetry, BodyPartType[]? worn = null)
    {
        if (worn is { Length: 0 } || component.Coverage is { Count: > 0 } parts && !Includes(parts, type, worn))
            return false;

        return component.CoverageSymmetry is not { Count: > 0 } sides || sides.Contains(symmetry);
    }
}
