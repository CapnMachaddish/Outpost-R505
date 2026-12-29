using System.Linq;
using Content.Shared._WG.Augments;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>The augment picked for each place; a place left out keeps the body's own part.</summary>
    [DataField]
    public Dictionary<WGAugmentPlace, WGAugmentChoice> Augments { get; set; } = new();

    /// <summary>Implants picked for the limbs their slots name, up to what each part holds.</summary>
    [DataField]
    public HashSet<WGAugmentPick> AugmentImplants { get; set; } = new();

    /// <summary>
    /// The copies of priced augments this character owns: paid for, or kept from a round. Only the server adds to it.
    /// One the character doesn't pick stays owned until it is put in <see cref="AugmentSales"/>.
    /// </summary>
    [DataField]
    public List<ProtoId<WGAugmentPrototype>> AugmentUnlocks { get; set; } = new();

    /// <summary>The unlocks kept from a round instead of paid for, which sell back for nothing. Only the server adds to it.</summary>
    [DataField]
    public List<ProtoId<WGAugmentPrototype>> AugmentFound { get; set; } = new();

    /// <summary>
    /// The owned copies the player put up for sale, sold by the server on the next creator save. Never stored.
    /// </summary>
    [DataField]
    public List<ProtoId<WGAugmentPrototype>> AugmentSales { get; set; } = new();

    /// <summary>The styles picked for the limbs a trait puts in; a slot left out is drawn in <see cref="WGAugmentRules.TraitLimbStyle"/>.</summary>
    [DataField]
    public Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>> AugmentTraitStyles { get; set; } = new();

    /// <summary>Copy of this profile with the given styles for its traits' limbs.</summary>
    public HumanoidCharacterProfile WithAugmentTraitStyles(IReadOnlyDictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>> styles)
    {
        return new(this) { AugmentTraitStyles = new(styles) };
    }

    /// <summary>Copy of this profile with those of its owned copies up for sale that it doesn't pick.</summary>
    public HumanoidCharacterProfile WithAugmentSales(IEnumerable<ProtoId<WGAugmentPrototype>> sales)
    {
        return new(this) { AugmentSales = Among(sales, WGAugmentRules.Unpicked(this)) };
    }

    /// <summary>Copy of this profile with the given augment choices.</summary>
    public HumanoidCharacterProfile WithAugments(IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> augments)
    {
        return new(this) { Augments = new(augments) };
    }

    /// <summary>Copy of this profile with the given implants.</summary>
    public HumanoidCharacterProfile WithAugmentImplants(IEnumerable<WGAugmentPick> implants)
    {
        return new(this) { AugmentImplants = new(implants) };
    }

    /// <summary>Copy of this profile with the given unlocks; found ones no longer among them are dropped.</summary>
    public HumanoidCharacterProfile WithAugmentUnlocks(IEnumerable<ProtoId<WGAugmentPrototype>> unlocks)
    {
        var kept = unlocks.ToList();
        return new(this) { AugmentUnlocks = kept, AugmentFound = Among(AugmentFound, kept) };
    }

    /// <summary>Copy of this profile with those of its unlocks marked as found, not paid for.</summary>
    public HumanoidCharacterProfile WithAugmentFound(IEnumerable<ProtoId<WGAugmentPrototype>> found)
    {
        return new(this) { AugmentFound = Among(found, AugmentUnlocks) };
    }

    /// <summary>
    /// Copy of this profile with another's augments and cyborg modules: its picks, implants and owned copies. An imported character keeps
    /// the slot's, as an import that left a bought augment out would sell it back.
    /// </summary>
    public HumanoidCharacterProfile WithAugmentsOf(HumanoidCharacterProfile other)
    {
        return new(this)
        {
            Augments = new(other.Augments),
            AugmentImplants = new(other.AugmentImplants),
            AugmentTraitStyles = new(other.AugmentTraitStyles),
            AugmentUnlocks = new(other.AugmentUnlocks),
            AugmentFound = new(other.AugmentFound),
            AugmentSales = new(),
            BioAugments = other.BioAugments,
            BankedGoo = other.BankedGoo,
            BankedIchor = other.BankedIchor,
            BioOrder = new(),
            CyborgModules = new(other.CyborgModules),
            CyborgModulesFree = new(other.CyborgModulesFree),
            CyborgModulesFitted = new(other.CyborgModulesFitted),
            CyborgModuleOrder = new(),
            CyborgModuleSales = new(),
        };
    }

    /// <summary>Those of the copies that the others have one for.</summary>
    private static List<ProtoId<WGAugmentPrototype>> Among(IEnumerable<ProtoId<WGAugmentPrototype>> copies,
        List<ProtoId<WGAugmentPrototype>> others)
    {
        var left = others.ToList();
        return copies.Where(left.Remove).ToList();
    }

    private bool AugmentsEqual(HumanoidCharacterProfile other)
    {
        return BioEqual(other)
               && CyborgModulesEqual(other)
               && Augments.Count == other.Augments.Count
               && Augments.All(a => other.Augments.TryGetValue(a.Key, out var o) && o == a.Value)
               && AugmentImplants.SetEquals(other.AugmentImplants)
               && AugmentTraitStyles.Count == other.AugmentTraitStyles.Count
               && AugmentTraitStyles.All(s => other.AugmentTraitStyles.TryGetValue(s.Key, out var o) && o == s.Value)
               && WGAugmentRules.SameCopies(AugmentUnlocks, other.AugmentUnlocks)
               && WGAugmentRules.SameCopies(AugmentFound, other.AugmentFound)
               && WGAugmentRules.SameCopies(AugmentSales, other.AugmentSales);
    }

    private void EnsureAugmentsValid(IPrototypeManager proto, IComponentFactory factory)
    {
        // Crafted network data can deliver null.
        BioOrder ??= new();
        BioAugments ??= "";
        EnsureCyborgModulesValid(proto);
        Augments = WGAugmentRules.Validate(Species, Augments, TraitPreferences, proto, factory, Biotype, BodyRig != null);
        AugmentImplants = WGAugmentRules.ValidateImplants(Species, Augments, AugmentImplants, TraitPreferences, proto, factory, Biotype, BodyRig != null);
        AugmentTraitStyles = WGAugmentRules.ValidateTraitStyles(AugmentTraitStyles, TraitPreferences, proto);
        AugmentUnlocks = (AugmentUnlocks ?? new()).Take(WGAugmentRules.MaxCopies).Where(u => proto.HasIndex(u)).ToList();
        AugmentFound = Among((AugmentFound ?? new()).Take(WGAugmentRules.MaxCopies), AugmentUnlocks);
        AugmentSales = Among((AugmentSales ?? new()).Take(WGAugmentRules.MaxCopies), WGAugmentRules.Unpicked(this));
    }
}
