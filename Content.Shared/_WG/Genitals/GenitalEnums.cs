using Content.Shared.Humanoid.Markings;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Genitals;

/// <summary>Allowlisted character fluid choices. Saved by name, never a user-supplied chemical ID.</summary>
[Serializable, NetSerializable]
public enum EjaculateType : byte
{
    Cum,
    Clear,
}

/// <summary>Shell colours for laid eggs. Saved by name, and each has a WGInertEgg prototype.</summary>
[Serializable, NetSerializable]
public enum EggColor : byte
{
    White,
    Cream,
    Blue,
    Green,
    Purple,
    Red,
}

/// <summary>Sizes of laid eggs. Saved by name.</summary>
[Serializable, NetSerializable]
public enum EggSize : byte
{
    Small,
    Medium,
    Large,
}

/// <summary>Conception routes that a character explicitly permits.</summary>
[Flags, Serializable, NetSerializable]
public enum ConceptionRoute : byte
{
    None = 0,
    Vaginal = 1,
    Anal = 2,
    Oral = 4,
    All = Vaginal | Anal | Oral,

    /// <summary>A tail maw. It can be finished in but never conceives, so it is no part of <see cref="All"/>.</summary>
    Maw = 8,
}

/// <summary>Organ slot a genital organ occupies.</summary>
[Serializable, NetSerializable]
public enum GenitalSlot : byte
{
    Penis,
    Testicles,
    Vagina,
    Womb,
    Breasts,
}

/// <summary>Several organ slots: bit i stands for the <see cref="GenitalSlot"/> numbered i.</summary>
[Flags, Serializable, NetSerializable]
public enum GenitalSlotFlags : byte
{
    None = 0,
    Penis = 1 << GenitalSlot.Penis,
    Testicles = 1 << GenitalSlot.Testicles,
    Vagina = 1 << GenitalSlot.Vagina,
    Womb = 1 << GenitalSlot.Womb,
    Breasts = 1 << GenitalSlot.Breasts,
}

/// <summary>Body regions clothing and undergarments can cover.</summary>
[Flags, Serializable, NetSerializable]
public enum GenitalRegion : byte
{
    None = 0,
    Chest = 1 << 0,
    Groin = 1 << 1,
    All = Chest | Groin,
}

/// <summary>How a penis is housed: exposed, in a sheath or in a genital slit.</summary>
[Serializable, NetSerializable]
public enum SheathType : byte
{
    None,
    Sheath,
    Slit,
}

/// <summary>Profile-level choice. None means no testicle organ is built.</summary>
[Serializable, NetSerializable]
public enum TesticleType : byte
{
    None,
    External,
    Internal,
}

/// <summary>Per-organ visibility override the owner sets from the Anatomy panel.</summary>
[Serializable, NetSerializable]
public enum GenitalVisibility : byte
{
    Normal,
    AlwaysHidden,
    ShowThroughClothing,

    /// <summary>Drawn on the body whatever is worn over it, so only what a garment's sprite leaves open shows.</summary>
    ShowUnderClothing,
}

/// <summary>Whether removing the undergarment or only the clothing exposes anatomy.</summary>
[Serializable, NetSerializable]
public enum GenitalRevealMode : byte
{
    UndergarmentRemoval,
    ClothingRemoval,
}

/// <summary>Arousal stage derived from the arousal value.</summary>
[Serializable, NetSerializable]
public enum ArousalState : byte
{
    None,
    Partial,
    Full,
}

/// <summary>Runtime undergarment state. ByOther bits mark removals by another player; they are undone when the owner revokes WGUndergarmentStrip.</summary>
[Flags, Serializable, NetSerializable]
public enum UndergarmentFlags : byte
{
    None = 0,
    TopRemoved = 1 << 0,
    BottomRemoved = 1 << 1,
    TopByOther = 1 << 2,
    BottomByOther = 1 << 3,
}

/// <summary>Undergarment top or bottom slot.</summary>
[Serializable, NetSerializable]
public enum UndergarmentSlot : byte
{
    Top,
    Bottom,
}

/// <summary>What an undergarment slot maps to: its marking category, body region and runtime flags.</summary>
public static class UndergarmentSlots
{
    public static MarkingCategories CategoryOf(UndergarmentSlot slot)
    {
        return slot == UndergarmentSlot.Top ? MarkingCategories.UndergarmentTop : MarkingCategories.UndergarmentBottom;
    }

    /// <summary>The slot of an undergarment marking category; null for any other category.</summary>
    public static UndergarmentSlot? SlotOf(MarkingCategories category)
    {
        return category switch
        {
            MarkingCategories.UndergarmentTop => UndergarmentSlot.Top,
            MarkingCategories.UndergarmentBottom => UndergarmentSlot.Bottom,
            _ => null,
        };
    }

    public static GenitalRegion RegionOf(UndergarmentSlot slot)
    {
        return slot == UndergarmentSlot.Top ? GenitalRegion.Chest : GenitalRegion.Groin;
    }

    /// <summary>The slot's undergarment is removed.</summary>
    public static UndergarmentFlags RemovedFlag(UndergarmentSlot slot)
    {
        return slot == UndergarmentSlot.Top ? UndergarmentFlags.TopRemoved : UndergarmentFlags.BottomRemoved;
    }

    /// <summary>Another player removed the slot's undergarment.</summary>
    public static UndergarmentFlags ByOtherFlag(UndergarmentSlot slot)
    {
        return slot == UndergarmentSlot.Top ? UndergarmentFlags.TopByOther : UndergarmentFlags.BottomByOther;
    }

    /// <summary>The Removed and ByOther bits of one slot.</summary>
    public static UndergarmentFlags SlotBits(UndergarmentSlot slot)
    {
        return RemovedFlag(slot) | ByOtherFlag(slot);
    }
}

/// <summary>Which anchor a slot draws against this frame.</summary>
[Serializable, NetSerializable]
public enum GenitalLayerSet : byte
{
    Hidden,

    /// <summary>Uncovered anatomy: over the hands, underwear and uniform, under shoes and outer clothing.</summary>
    Under,

    /// <summary>Over outer clothing.</summary>
    Over,

    /// <summary>On the body itself, under every garment.</summary>
    BelowClothing,
}

/// <summary>Creator preview override. Client-only.</summary>
[Serializable, NetSerializable]
public enum GenitalPreviewMode : byte
{
    AsWorn,
    UnderwearOnly,
    Nude,
}
