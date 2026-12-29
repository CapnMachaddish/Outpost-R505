using System.Linq;
using System.Text;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CyborgModules;
using Content.Shared._WG.LegStyle;
using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>Where each slot sits on a body, which augments and styles a character may pick, and how they are stored.</summary>
public static class WGAugmentRules
{
    private const char EntrySeparator = ';';
    private const char FieldSeparator = ':';
    private const string ImplantEntry = "Implant";
    private const string FoundEntry = "Found";
    private const string TraitStyleEntry = "TraitStyle";
    private const string FoundSuffix = ":" + FoundEntry;

    /// <summary>The style a trait's limbs (Prybar Prosthetics) are drawn in until the player picks another.</summary>
    public static readonly ProtoId<WGAugmentStylePrototype> TraitLimbStyle = "WGAugmentStyleEEBishop";

    /// <summary>The most unlocked copies read from a profile a client sent, far more than it can pick.</summary>
    public const int MaxCopies = 1024;

    /// <summary>Slots implants were stored under before a part could hold several.</summary>
    private static readonly string[] LegacyImplantSlots = ["LeftArmImplant", "RightArmImplant", "Dermal", "Muscles"];

    /// <summary>The body slot holding the part a limb augment replaces, or the organ an organ augment replaces.</summary>
    public static string PartSlot(WGAugmentSlot slot) => slot switch
    {
        WGAugmentSlot.Head or WGAugmentSlot.Eyes => "head",
        WGAugmentSlot.LeftArm => "left arm",
        WGAugmentSlot.RightArm => "right arm",
        WGAugmentSlot.LeftLeg => "left leg",
        WGAugmentSlot.RightLeg => "right leg",
        WGAugmentSlot.LeftHand => "left hand",
        WGAugmentSlot.RightHand => "right hand",
        WGAugmentSlot.LeftFoot => "left foot",
        WGAugmentSlot.RightFoot => "right foot",
        WGAugmentSlot.Tail => "tail",
        WGAugmentSlot.Segment => "segment",
        _ => "torso",
    };

    /// <summary>The share of its price, in percent, an augment taken off in the creator pays back.</summary>
    public const int RefundPercent = 50;

    /// <summary>What a paid-for augment taken off in the creator pays back.</summary>
    public static int Refund(WGAugmentPrototype augment) => augment.Price * RefundPercent / 100;

    /// <summary>Implants a part the species was born with holds: two in the torso, one in any other part.</summary>
    public static int NaturalImplantSlots(WGAugmentSlot slot) => slot == WGAugmentSlot.Chest ? 2 : 1;

    /// <summary>The limb a hand or foot sits on, which it comes with unless picked on its own.</summary>
    public static WGAugmentSlot? LimbAbove(WGAugmentSlot slot) => slot switch
    {
        WGAugmentSlot.LeftHand => WGAugmentSlot.LeftArm,
        WGAugmentSlot.RightHand => WGAugmentSlot.RightArm,
        WGAugmentSlot.LeftFoot => WGAugmentSlot.LeftLeg,
        WGAugmentSlot.RightFoot => WGAugmentSlot.RightLeg,
        _ => null,
    };

    /// <summary>The entity an augment puts in the body, which is also what scavengers find of it.</summary>
    public static EntProtoId? Installed(WGAugmentPrototype augment) => augment.Kind switch
    {
        WGAugmentKind.Limb => augment.Part,
        WGAugmentKind.Organ => augment.Organ,
        WGAugmentKind.Upgrade => augment.Autosurgeon,
        _ => null,
    };

    /// <summary>The augment's name: its own, else the installed entity's.</summary>
    public static string Name(WGAugmentPrototype augment, IPrototypeManager proto)
    {
        if (augment.Name is { } name)
            return Loc.GetString(name);
        return Installed(augment) is { } id && proto.TryIndex(id, out var entity) ? entity.Name : augment.ID;
    }

    /// <summary>The augment's description: its own, else the installed entity's.</summary>
    public static string Description(WGAugmentPrototype augment, IPrototypeManager proto)
    {
        if (augment.Description is { } description)
            return Loc.GetString(description);
        return Installed(augment) is { } id && proto.TryIndex(id, out var entity) ? entity.Description : string.Empty;
    }

    /// <summary>How often scavengers find an augment, against the others: the inverse of its price.</summary>
    public static float ScavengeWeight(WGAugmentPrototype augment)
    {
        return augment.Price > 0 && Installed(augment) != null ? 100_000f / augment.Price : 0f;
    }

    /// <summary>The organ slot an organ augment fills, or null for a part.</summary>
    public static string? OrganSlot(WGAugmentSlot slot) => slot switch
    {
        WGAugmentSlot.Eyes => "eyes",
        WGAugmentSlot.Heart => "heart",
        WGAugmentSlot.Lungs => "lungs",
        WGAugmentSlot.Liver => "liver",
        WGAugmentSlot.Stomach => "stomach",
        _ => null,
    };

    /// <summary>The humanoid layers a limb or plating in this slot draws over.</summary>
    public static HumanoidVisualLayers[] Layers(WGAugmentSlot slot) => slot switch
    {
        WGAugmentSlot.Head => [HumanoidVisualLayers.Head],
        WGAugmentSlot.Chest => [HumanoidVisualLayers.Chest],
        WGAugmentSlot.LeftArm => [HumanoidVisualLayers.LArm, HumanoidVisualLayers.LHand],
        WGAugmentSlot.RightArm => [HumanoidVisualLayers.RArm, HumanoidVisualLayers.RHand],
        WGAugmentSlot.LeftLeg => [HumanoidVisualLayers.LLeg, HumanoidVisualLayers.LFoot],
        WGAugmentSlot.RightLeg => [HumanoidVisualLayers.RLeg, HumanoidVisualLayers.RFoot],
        WGAugmentSlot.LeftHand => [HumanoidVisualLayers.LHand],
        WGAugmentSlot.RightHand => [HumanoidVisualLayers.RHand],
        WGAugmentSlot.LeftFoot => [HumanoidVisualLayers.LFoot],
        WGAugmentSlot.RightFoot => [HumanoidVisualLayers.RFoot],
        _ => [],
    };

    /// <summary>
    /// Whether the character's body can have the part or organ at this place. A limb beyond a species' own is the
    /// custom body's, whose limbs the server only counts when it spawns: one it lacks keeps the augment picked for it.
    /// </summary>
    private static bool PlaceAvailable(string species,
        WGAugmentPlace place,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype,
        bool customBody)
    {
        if (!WGAugmentLayout.IsLimb(place.Slot))
            return place.Index == 0 && SlotAvailable(species, place.Slot, proto, factory, biotype);

        if (place.Index >= BodyRigRules.MaxPartsCap)
            return false;

        return place.Index > 0
               || place.Slot is WGAugmentSlot.Tail or WGAugmentSlot.Segment
               || SlotAvailable(species, place.Slot, proto, factory, biotype, customBody);
    }

    /// <summary>Whether the character's body has the part or organ this slot works on. A custom body may have any limb.</summary>
    public static bool SlotAvailable(string species,
        WGAugmentSlot slot,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default,
        bool customBody = false)
    {
        if (customBody && WGAugmentLayout.IsLimb(slot))
            return true;

        if (Body(species, biotype, proto, factory) is not { } body
            || !body.Slots.TryGetValue(PartSlot(slot), out var part))
            return false;

        return OrganSlot(slot) is not { } organ || part.Organs.ContainsKey(organ);
    }

    /// <summary>
    /// The body a character is built with: its species' own, or the biotype's when it is converted to a biotype that
    /// isn't its species' (a synthetic human gets the chassis, with no heart to replace).
    /// </summary>
    public static BodyPrototype? Body(string species, WGBiotype biotype, IPrototypeManager proto, IComponentFactory factory)
    {
        if (!proto.TryIndex<SpeciesPrototype>(species, out var speciesProto))
            return null;

        var effective = WGBiotypeRules.Resolve(biotype, speciesProto);
        var overlay = effective == speciesProto.Biotype
            ? null
            : proto.EnumeratePrototypes<WGBiotypePrototype>().FirstOrDefault(o => o.Biotype == effective);
        var id = overlay?.Body
                 ?? (proto.TryIndex(speciesProto.Prototype, out var mob) && mob.TryComp(out BodyComponent? body, factory)
                     ? body.Prototype
                     : null);
        return id is { } bodyId && proto.TryIndex(bodyId, out var bodyProto) ? bodyProto : null;
    }

    /// <summary>The sprite a style draws on a layer, the digitigrade one on digitigrade legs.</summary>
    public static ProtoId<HumanoidSpeciesSpriteLayer>? Sprite(WGAugmentStylePrototype style, HumanoidVisualLayers layer, bool digitigrade)
    {
        if (digitigrade && style.Digitigrade.TryGetValue(layer, out var digi))
            return digi;
        return style.Sprites.TryGetValue(layer, out var sprite) ? sprite : (ProtoId<HumanoidSpeciesSpriteLayer>?) null;
    }

    /// <summary>
    /// The sprite a style draws on a layer over a body whose own limb there is <paramref name="under"/>: the style
    /// fitted to that limb's shape when it differs from the human's, else the human-shaped one.
    /// </summary>
    public static ProtoId<HumanoidSpeciesSpriteLayer>? Sprite(WGAugmentStylePrototype style,
        HumanoidVisualLayers layer,
        bool digitigrade,
        string? under,
        IPrototypeManager proto)
    {
        if (under != null && style.Fitted.Count > 0)
        {
            foreach (var shape in proto.EnumeratePrototypes<WGAugmentShapePrototype>())
            {
                if (style.Fitted.TryGetValue(shape.ID, out var fitted) && shape.BaseSprites.Contains(under))
                    return fitted;
            }
        }

        return Sprite(style, layer, digitigrade);
    }

    /// <summary>
    /// What a style draws on a layer of a body: the sprite fitted to its limb there, or for a natural style that limb
    /// itself, in the skin colour where it takes one. Null for a layer it leaves alone.
    /// </summary>
    public static CustomBaseLayerInfo? Look(WGAugmentStylePrototype style,
        HumanoidVisualLayers layer,
        bool digitigrade,
        HumanoidAppearanceComponent? humanoid,
        IPrototypeManager proto)
    {
        var under = humanoid == null ? null : Underlying(humanoid, layer, proto);
        if (!style.Natural)
            return Sprite(style, layer, digitigrade, under, proto) is { } sprite ? new CustomBaseLayerInfo(sprite) : null;

        if (humanoid == null
            || under == null
            || !proto.TryIndex<HumanoidSpeciesSpriteLayer>(HumanoidVisualLayersExtension.GetSexMorph(layer, humanoid.Sex, under), out var own))
            return null;

        return new CustomBaseLayerInfo(own.ID, own.MatchSkin ? humanoid.SkinColor.WithAlpha(own.LayerAlpha) : Color.White);
    }

    /// <summary>The base sprite a body draws on a layer without augments: its leg style's, else its species'.</summary>
    public static string? Underlying(HumanoidAppearanceComponent humanoid, HumanoidVisualLayers layer, IPrototypeManager proto)
    {
        if (humanoid.LegStyle is { } legStyleId
            && proto.TryIndex(legStyleId, out var legStyle)
            && legStyle.Sprites.TryGetValue(layer, out var legSprite))
            return legSprite;

        if (proto.TryIndex<SpeciesPrototype>(humanoid.Species, out var species)
            && proto.TryIndex<HumanoidSpeciesBaseSpritesPrototype>(species.SpriteSet, out var set)
            && set.Sprites.TryGetValue(layer, out var sprite))
            return sprite;

        return null;
    }

    /// <summary>Whether a style draws every layer of a slot. A natural one is for limbs and the chest: a head shell would show nothing.</summary>
    public static bool StyleFits(WGAugmentStylePrototype style, WGAugmentSlot slot)
    {
        if (style.Natural)
            return slot != WGAugmentSlot.Head;

        return Layers(slot).All(style.Sprites.ContainsKey);
    }

    /// <summary>The styles that fit a slot, ordered by prototype id.</summary>
    public static List<WGAugmentStylePrototype> StylesFor(WGAugmentSlot slot, IPrototypeManager proto)
    {
        return proto.EnumeratePrototypes<WGAugmentStylePrototype>()
            .Where(s => StyleFits(s, slot))
            .OrderBy(s => s.ID)
            .ToList();
    }

    /// <summary>The augments a character of the species and biotype may take in a slot, in order.</summary>
    public static List<WGAugmentPrototype> AugmentsFor(string species,
        WGAugmentSlot slot,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default,
        bool customBody = false)
    {
        if (!SlotAvailable(species, slot, proto, factory, biotype, customBody))
            return new List<WGAugmentPrototype>();

        return proto.EnumeratePrototypes<WGAugmentPrototype>()
            .Where(a => a.Slot == slot && a.Kind != WGAugmentKind.Upgrade && !a.SpeciesBlacklist.Contains(species))
            .Where(a => !customBody || a.Kind != WGAugmentKind.Shell)
            .OrderBy(a => a.Order)
            .ThenBy(a => a.ID)
            .ToList();
    }

    /// <summary>The implants a character of the species and biotype may take in a slot's part, in order.</summary>
    public static List<WGAugmentPrototype> ImplantsFor(string species,
        WGAugmentSlot slot,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default,
        bool customBody = false)
    {
        if (!SlotAvailable(species, slot, proto, factory, biotype, customBody))
            return new List<WGAugmentPrototype>();

        return proto.EnumeratePrototypes<WGAugmentPrototype>()
            .Where(a => a.Slot == slot && a.Kind == WGAugmentKind.Upgrade && !a.SpeciesBlacklist.Contains(species))
            .OrderBy(a => a.Order)
            .ThenBy(a => a.ID)
            .ToList();
    }

    /// <summary>
    /// How many implants the slot's part holds with these choices: the picked limb's count, plating's if it holds
    /// more than the natural part, none for a missing one or a hand or foot whose limb is missing, one in a trait's
    /// limb, else the natural part's. On a custom body, <paramref name="above"/> is the limb a hand or foot is drawn on,
    /// and <paramref name="spareHands"/> is how many it has beyond a human's, each of which takes a slot of the torso.
    /// </summary>
    public static int ImplantSlots(WGAugmentPlace place,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        IReadOnlyDictionary<WGAugmentSlot, ProtoId<TraitPrototype>> claimed,
        IPrototypeManager proto,
        bool customBody = false,
        WGAugmentPlace? above = null,
        int spareHands = 0)
    {
        var slots = PartImplantSlots(place, choices, claimed, proto, customBody, above);
        return place.Slot == WGAugmentSlot.Chest ? Math.Max(0, slots - spareHands) : slots;
    }

    private static int PartImplantSlots(WGAugmentPlace place,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        IReadOnlyDictionary<WGAugmentSlot, ProtoId<TraitPrototype>> claimed,
        IPrototypeManager proto,
        bool customBody,
        WGAugmentPlace? above)
    {
        var slot = place.Slot;
        if (!customBody && LimbAbove(slot) is { } carrier)
            above = new WGAugmentPlace(carrier, place.Index);
        if (Claims(claimed, place))
            return 1;
        if (choices.TryGetValue(place, out var choice) && proto.TryIndex(choice.Augment, out var augment))
        {
            if (augment.Kind == WGAugmentKind.Limb)
                return augment.ImplantSlots;
            if (augment.Kind == WGAugmentKind.Plating)
                return Math.Max(augment.ImplantSlots, NaturalImplantSlots(slot));
            if (augment.Kind == WGAugmentKind.Missing)
                return 0;
        }
        else if (above is { } on
                 && choices.TryGetValue(on, out var limb)
                 && proto.TryIndex(limb.Augment, out var limbAugment)
                 && limbAugment.Kind == WGAugmentKind.Missing)
        {
            return 0;
        }

        return NaturalImplantSlots(slot);
    }

    /// <summary>
    /// Whether the slot's part is synthetic with these choices: a picked or trait limb or plating is, a hand or foot not picked
    /// on its own is what its limb is, and a natural part is if its prototype is cybernetic or not built of flesh
    /// (an IPC's, or the chassis of a synthetic biotype). On a custom body, <paramref name="above"/> is the limb a
    /// hand or foot is drawn on, and a limb the species has none of is made like its torso.
    /// </summary>
    public static bool Synthetic(string species,
        WGAugmentPlace place,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        IReadOnlyDictionary<WGAugmentSlot, ProtoId<TraitPrototype>> claimed,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default,
        bool customBody = false,
        WGAugmentPlace? above = null)
    {
        if (Claims(claimed, place))
            return true;
        if (choices.TryGetValue(place, out var choice) && proto.TryIndex(choice.Augment, out var augment))
        {
            if (augment.Kind == WGAugmentKind.Limb)
                return augment.Part is not { } picked || SyntheticPart(picked, proto, factory);
            if (augment.Kind == WGAugmentKind.Plating)
                return true;
        }

        if (!customBody && LimbAbove(place.Slot) is { } carrier)
            above = new WGAugmentPlace(carrier, place.Index);
        if (above is { } limb && (Claims(claimed, limb) || choices.ContainsKey(limb)))
            return Synthetic(species, limb, choices, claimed, proto, factory, biotype, customBody);

        var natural = NaturalPart(species, biotype, place.Slot, proto, factory)
                      ?? NaturalPart(species, biotype, WGAugmentSlot.Chest, proto, factory);
        return natural is { } part && SyntheticPart(part, proto, factory);
    }

    /// <summary>Whether a trait puts its own part at a place: only ever in the first limb of a slot.</summary>
    public static bool Claims(IReadOnlyDictionary<WGAugmentSlot, ProtoId<TraitPrototype>> claimed, WGAugmentPlace place)
    {
        return place.Index == 0 && claimed.ContainsKey(place.Slot);
    }

    private static bool SyntheticPart(EntProtoId part, IPrototypeManager proto, IComponentFactory factory)
    {
        if (!proto.TryIndex(part, out var entity))
            return false;
        if (entity.TryComp(out CyberneticsComponent? _, factory))
            return true;
        return entity.TryComp(out DamageableComponent? damageable, factory)
               && damageable.DamageContainerID is { } container
               && container.Id != "Biological"
               && container.Id != "OrganicPart";
    }

    /// <summary>The part prototype the character's body has in the slot.</summary>
    private static EntProtoId? NaturalPart(string species,
        WGBiotype biotype,
        WGAugmentSlot slot,
        IPrototypeManager proto,
        IComponentFactory factory)
    {
        if (Body(species, biotype, proto, factory) is not { } body
            || !body.Slots.TryGetValue(PartSlot(slot), out var part)
            || part.Part is not { } partId)
            return null;

        return partId;
    }

    /// <summary>Whether an implant goes in a part that is or isn't synthetic.</summary>
    public static bool HostFits(WGAugmentPrototype implant, bool synthetic) => implant.Host switch
    {
        WGAugmentHost.Organic => !synthetic,
        WGAugmentHost.Synthetic => synthetic,
        _ => true,
    };

    /// <summary>
    /// Drops implants the species can't take, that don't fit the part the choices leave in their slot, those past
    /// what the part holds and those that share an exclusive group with one already kept, keeping the first by order.
    /// What a custom body's hand or foot sits on is only known when it spawns, so any implant may be picked for one.
    /// </summary>
    public static HashSet<WGAugmentPick> ValidateImplants(string species,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        IEnumerable<WGAugmentPick>? implants,
        IEnumerable<ProtoId<TraitPrototype>> traits,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default,
        bool customBody = false)
    {
        var valid = new HashSet<WGAugmentPick>();
        if (implants == null)
            return valid;

        var claimed = ClaimedSlots(traits, proto);
        var used = new Dictionary<WGAugmentPlace, int>();
        var groups = new HashSet<string>();
        var picked = implants
            .Select(pick => (Pick: pick, Augment: proto.TryIndex(pick.Augment, out var augment) ? augment : null))
            .Where(p => p.Augment is { Kind: WGAugmentKind.Upgrade })
            .Distinct()
            .OrderBy(p => p.Augment!.Order)
            .ThenBy(p => p.Augment!.ID)
            .ThenBy(p => p.Pick.Index);
        foreach (var (pick, augment) in picked)
        {
            var implant = augment!;
            var place = new WGAugmentPlace(implant.Slot, pick.Index);
            var unknown = (customBody || place.Index > 0)
                          && LimbAbove(place.Slot) != null
                          && !choices.ContainsKey(place)
                          && !Claims(claimed, place);
            if (implant.SpeciesBlacklist.Contains(species)
                || !PlaceAvailable(species, place, proto, factory, biotype, customBody)
                || !unknown && !HostFits(implant, Synthetic(species, place, choices, claimed, proto, factory, biotype, customBody))
                || used.GetValueOrDefault(place) >= ImplantSlots(place, choices, claimed, proto, customBody)
                || implant.Exclusive is { } group && !groups.Add(group))
                continue;

            used[place] = used.GetValueOrDefault(place) + 1;
            valid.Add(pick);
        }

        return valid;
    }

    /// <summary>Whether the profile's legs are digitigrade.</summary>
    public static bool Digitigrade(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        return LegStyleRules.IsDigitigrade(profile.Species, profile.LegStance, proto);
    }

    /// <summary>The slots the given traits put their own parts in, with the trait that claims each.</summary>
    public static Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>> ClaimedSlots(IEnumerable<ProtoId<TraitPrototype>> traits,
        IPrototypeManager proto)
    {
        var claimed = new Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>>();
        foreach (var trait in traits)
        {
            if (!proto.TryIndex<WGAugmentTraitSlotsPrototype>(trait.Id, out var slots))
                continue;
            foreach (var slot in slots.Slots)
                claimed.TryAdd(slot, trait);
        }

        return claimed;
    }

    /// <summary>The style a trait's limb in a slot is drawn in: the player's pick, else <see cref="TraitLimbStyle"/>.</summary>
    public static ProtoId<WGAugmentStylePrototype> TraitStyle(HumanoidCharacterProfile profile, WGAugmentSlot slot)
    {
        return profile.AugmentTraitStyles.TryGetValue(slot, out var style) ? style : TraitLimbStyle;
    }

    /// <summary>Drops the styles picked for slots no trait claims, and those that don't fit their slot.</summary>
    public static Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>> ValidateTraitStyles(
        IReadOnlyDictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>? styles,
        IEnumerable<ProtoId<TraitPrototype>> traits,
        IPrototypeManager proto)
    {
        var valid = new Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>();
        if (styles == null || styles.Count == 0)
            return valid;

        foreach (var slot in ClaimedSlots(traits, proto).Keys)
        {
            if (styles.TryGetValue(slot, out var picked) && proto.TryIndex(picked, out var style) && StyleFits(style, slot))
                valid[slot] = picked;
        }

        return valid;
    }

    /// <summary>
    /// Drops choices the species or the biotype's body can't take, slots a trait claims, augments that don't belong to
    /// their slot, styles that don't fit and hands or feet under a missing limb, and gives a styled augment without a
    /// style the first one that fits.
    /// </summary>
    public static Dictionary<WGAugmentPlace, WGAugmentChoice> Validate(string species,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice>? choices,
        IEnumerable<ProtoId<TraitPrototype>> traits,
        IPrototypeManager proto,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default,
        bool customBody = false)
    {
        var claimed = ClaimedSlots(traits, proto);
        var valid = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
        if (choices == null)
            return valid;

        foreach (var (place, choice) in choices)
        {
            var slot = place.Slot;
            if (!Enum.IsDefined(typeof(WGAugmentSlot), slot)
                || Claims(claimed, place)
                || !proto.TryIndex(choice.Augment, out var augment)
                || augment.Slot != slot
                || augment.Kind == WGAugmentKind.Upgrade
                || customBody && augment.Kind == WGAugmentKind.Shell
                || augment.SpeciesBlacklist.Contains(species)
                || !PlaceAvailable(species, place, proto, factory, biotype, customBody))
                continue;

            ProtoId<WGAugmentStylePrototype>? style = null;
            if (augment.Styled)
            {
                if (choice.Style is { } picked && proto.TryIndex(picked, out var pickedStyle) && StyleFits(pickedStyle, slot))
                    style = picked;
                else if (StylesFor(slot, proto).FirstOrDefault() is { } first)
                    style = first.ID;
                else
                    continue;
            }

            valid[place] = new WGAugmentChoice(augment.ID, style);
        }

        // Which limb a custom body's hand or foot is on is only known when it spawns.
        if (customBody)
            return valid;

        // A hand or foot can't go on a limb that isn't there.
        foreach (var place in valid.Keys.ToList())
        {
            if (LimbAbove(place.Slot) is { } above
                && valid.TryGetValue(new WGAugmentPlace(above, place.Index), out var limb)
                && proto.TryIndex(limb.Augment, out var limbAugment)
                && limbAugment.Kind == WGAugmentKind.Missing)
                valid.Remove(place);
        }

        return valid;
    }

    /// <summary>Every augment the profile picked and the limb it is for: its choices and its implants.</summary>
    public static IEnumerable<WGAugmentPick> Picked(HumanoidCharacterProfile profile)
    {
        return profile.Augments.Select(c => new WGAugmentPick(c.Value.Augment, c.Key.Index)).Concat(profile.AugmentImplants);
    }

    /// <summary>How many copies of each augment there are.</summary>
    public static Dictionary<ProtoId<WGAugmentPrototype>, int> Copies(IEnumerable<ProtoId<WGAugmentPrototype>> augments)
    {
        var copies = new Dictionary<ProtoId<WGAugmentPrototype>, int>();
        foreach (var id in augments)
        {
            copies[id] = copies.GetValueOrDefault(id) + 1;
        }

        return copies;
    }

    /// <summary>The first augments without one copy for each in the second.</summary>
    public static List<ProtoId<WGAugmentPrototype>> Less(IEnumerable<ProtoId<WGAugmentPrototype>> augments,
        IEnumerable<ProtoId<WGAugmentPrototype>> taken)
    {
        var left = augments.ToList();
        foreach (var id in taken)
        {
            left.Remove(id);
        }

        return left;
    }

    /// <summary>Whether both hold as many copies of each augment.</summary>
    public static bool SameCopies(IReadOnlyCollection<ProtoId<WGAugmentPrototype>> one, IReadOnlyCollection<ProtoId<WGAugmentPrototype>> other)
    {
        return one.Count == other.Count && Less(one, other).Count == 0;
    }

    /// <summary>The price due for the priced augments the profile picked more copies of than it has unlocked.</summary>
    public static int Due(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        var due = 0;
        foreach (var id in Less(Picked(profile).Select(p => p.Augment), profile.AugmentUnlocks))
        {
            if (proto.TryIndex(id, out var augment) && augment.Price > 0)
                due += augment.Price;
        }

        return due;
    }

    /// <summary>The copies the profile owns and doesn't pick, whether kept or up for sale.</summary>
    public static List<ProtoId<WGAugmentPrototype>> Unpicked(HumanoidCharacterProfile profile)
    {
        return Less(profile.AugmentUnlocks, Picked(profile).Select(p => p.Augment));
    }

    /// <summary>The copies the profile owns that it neither picks nor sells: kept, and worn by nobody.</summary>
    public static List<WGAugmentPrototype> Unfitted(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        var unfitted = new List<WGAugmentPrototype>();
        foreach (var id in Less(Unpicked(profile), profile.AugmentSales).OrderBy(id => id.Id))
        {
            if (proto.TryIndex(id, out var augment))
                unfitted.Add(augment);
        }

        return unfitted;
    }

    /// <summary>The profile without the choices and implants its species, biotype, traits and limbs rule out. It still owns them.</summary>
    public static HumanoidCharacterProfile Fit(HumanoidCharacterProfile profile, IPrototypeManager proto, IComponentFactory factory)
    {
        var custom = profile.BodyRig != null;
        var choices = Validate(profile.Species, profile.Augments, profile.TraitPreferences, proto, factory, profile.Biotype, custom);
        return profile.WithAugments(choices).WithAugmentImplants(ValidateImplants(profile.Species, choices,
            profile.AugmentImplants, profile.TraitPreferences, proto, factory, profile.Biotype, custom))
            .WithAugmentTraitStyles(ValidateTraitStyles(profile.AugmentTraitStyles, profile.TraitPreferences, proto));
    }

    /// <summary>
    /// The profile once its player has changed the picks in the creator. An owned copy they took off goes up for sale;
    /// one that only stopped fitting because of the change stays owned.
    /// </summary>
    public static HumanoidCharacterProfile Edit(HumanoidCharacterProfile profile,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        IEnumerable<WGAugmentPick> implants,
        IPrototypeManager proto,
        IComponentFactory factory)
    {
        var edited = profile.WithAugments(choices).WithAugmentImplants(implants);
        var takenOff = Less(Picked(profile).Select(p => p.Augment), Picked(edited).Select(p => p.Augment));
        return Fit(edited.WithAugmentSales(profile.AugmentSales.Concat(takenOff)), proto, factory);
    }

    /// <summary>
    /// The unlocked copies the profile puts up for sale, which are sold back or scrapped when it is saved, and what
    /// each pays. Paid-for copies go before those kept from a round, which pay nothing.
    /// </summary>
    public static List<(WGAugmentPrototype Augment, int Refund)> Sold(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        var sold = new List<(WGAugmentPrototype Augment, int Refund)>();
        var paid = Copies(Less(profile.AugmentUnlocks, profile.AugmentFound));
        foreach (var id in profile.AugmentSales.OrderBy(id => id.Id))
        {
            if (!proto.TryIndex(id, out var augment))
                continue;

            var left = paid.GetValueOrDefault(id);
            paid[id] = left - 1;
            sold.Add((augment, left > 0 ? Refund(augment) : 0));
        }

        return sold;
    }

    /// <summary>
    /// The profile without the given picks, each with one copy of its unlock. A priced augment picked more times than
    /// it is then unlocked loses the picks past that: the copy taken is the one that was moved there.
    /// </summary>
    public static HumanoidCharacterProfile Without(HumanoidCharacterProfile profile,
        IReadOnlyCollection<WGAugmentPick> picks,
        IPrototypeManager proto)
    {
        var augments = profile.Augments
            .Where(a => !picks.Contains(new WGAugmentPick(a.Value.Augment, a.Key.Index)))
            .ToDictionary(a => a.Key, a => a.Value);
        var implants = profile.AugmentImplants.Where(i => !picks.Contains(i)).ToHashSet();
        var unlocks = Less(profile.AugmentUnlocks, picks.Select(p => p.Augment));

        foreach (var id in picks.Select(p => p.Augment).Distinct())
        {
            if (!proto.TryIndex(id, out var augment) || augment.Price <= 0)
                continue;

            var owned = unlocks.Count(u => u == id);
            foreach (var place in augments.Where(a => a.Value.Augment == id).Select(a => a.Key).Order().Skip(owned).ToList())
            {
                augments.Remove(place);
            }

            foreach (var implant in implants.Where(i => i.Augment == id).OrderBy(i => i.Index).Skip(owned).ToList())
            {
                implants.Remove(implant);
            }
        }

        return profile.WithAugments(augments).WithAugmentImplants(implants).WithAugmentUnlocks(unlocks);
    }

    /// <summary>
    /// Choices and implants as stored in the database: slot:augment[:style] and Implant:augment entries, the slot or
    /// the implant followed by the number of its limb ("LeftArm#2") past the first. The styles of trait limbs follow as
    /// TraitStyle:slot:style.
    /// </summary>
    public static string ToStored(IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        IEnumerable<WGAugmentPick> implants,
        IReadOnlyDictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>? traitStyles = null)
    {
        var builder = new StringBuilder();
        foreach (var (place, choice) in choices.OrderBy(c => c.Key))
        {
            if (builder.Length > 0)
                builder.Append(EntrySeparator);
            builder.Append(place).Append(FieldSeparator).Append(choice.Augment.Id);
            if (choice.Style is { } style)
                builder.Append(FieldSeparator).Append(style.Id);
        }

        foreach (var implant in implants.Select(i => i.ToString()).Order())
        {
            if (builder.Length > 0)
                builder.Append(EntrySeparator);
            builder.Append(ImplantEntry).Append(FieldSeparator).Append(implant);
        }

        if (traitStyles == null)
            return builder.ToString();

        foreach (var (slot, style) in traitStyles.OrderBy(s => s.Key))
        {
            if (builder.Length > 0)
                builder.Append(EntrySeparator);
            builder.Append(TraitStyleEntry).Append(FieldSeparator).Append(slot.ToString()).Append(FieldSeparator).Append(style.Id);
        }

        return builder.ToString();
    }

    /// <summary>Reads the styles of trait limbs from stored choices.</summary>
    public static Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>> TraitStylesFromStored(string? stored)
    {
        var styles = new Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>();
        if (string.IsNullOrEmpty(stored))
            return styles;

        foreach (var entry in stored.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = entry.Split(FieldSeparator);
            if (fields.Length > 2 && fields[0] == TraitStyleEntry && Enum.TryParse<WGAugmentSlot>(fields[1], out var slot))
                styles[slot] = fields[2];
        }

        return styles;
    }

    /// <summary>Reads the choices of <see cref="ToStored(IReadOnlyDictionary{WGAugmentPlace, WGAugmentChoice}, IEnumerable{WGAugmentPick}, IReadOnlyDictionary{WGAugmentSlot, ProtoId{WGAugmentStylePrototype}})"/> text. Entries it can't read are dropped.</summary>
    public static Dictionary<WGAugmentPlace, WGAugmentChoice> FromStored(string? stored)
    {
        var choices = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
        if (string.IsNullOrEmpty(stored))
            return choices;

        foreach (var entry in stored.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = entry.Split(FieldSeparator);
            if (fields.Length < 2 || !WGAugmentPlace.TryParse(fields[0], out var place))
                continue;

            choices[place] = new WGAugmentChoice(fields[1], fields.Length > 2 ? fields[2] : null);
        }

        return choices;
    }

    /// <summary>Reads the implants of stored choices, including those saved in the old one-per-slot implant slots.</summary>
    public static HashSet<WGAugmentPick> ImplantsFromStored(string? stored)
    {
        var implants = new HashSet<WGAugmentPick>();
        if (string.IsNullOrEmpty(stored))
            return implants;

        foreach (var entry in stored.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = entry.Split(FieldSeparator);
            if (fields.Length >= 2
                && (fields[0] == ImplantEntry || LegacyImplantSlots.Contains(fields[0]))
                && WGAugmentPick.TryParse(fields[1], out var pick))
                implants.Add(pick);
        }

        return implants;
    }

    /// <summary>Unlocked augments as stored in the database: an augment or augment:Found entry for each copy.</summary>
    public static string ToStored(IEnumerable<ProtoId<WGAugmentPrototype>> unlocks, IReadOnlyCollection<ProtoId<WGAugmentPrototype>> found)
    {
        return string.Join(EntrySeparator,
            Less(unlocks, found).Select(u => u.Id).Concat(found.Select(f => f.Id + FoundSuffix)).Order());
    }

    /// <summary>Reads stored unlocks, paid for and found.</summary>
    public static List<ProtoId<WGAugmentPrototype>> UnlocksFromStored(string? stored)
    {
        return UnlocksFromStored(stored, false);
    }

    /// <summary>Reads the stored unlocks that were found. One stored before this was tracked was paid for.</summary>
    public static List<ProtoId<WGAugmentPrototype>> FoundFromStored(string? stored)
    {
        return UnlocksFromStored(stored, true);
    }

    private static List<ProtoId<WGAugmentPrototype>> UnlocksFromStored(string? stored, bool foundOnly)
    {
        var unlocks = new List<ProtoId<WGAugmentPrototype>>();
        if (string.IsNullOrEmpty(stored))
            return unlocks;

        foreach (var entry in stored.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = entry.Split(FieldSeparator);
            // A cyborg module is stored beside the augments but is none of them.
            if (fields[0] == WGCyborgModuleRules.Entry)
                continue;

            if (!foundOnly || fields.Length > 1 && fields[1] == FoundEntry)
                unlocks.Add(fields[0]);
        }

        return unlocks;
    }
}
