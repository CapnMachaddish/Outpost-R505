using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Underwear;

/// <summary>Independent appearance slots. The profile stores a mask of the ones initially hidden.</summary>
[Flags, Serializable, NetSerializable]
public enum UnderwearSlot : byte
{
    None = 0,
    Top = 1,
    Bottom = 2,
    Socks = 4,
    All = Top | Bottom | Socks,
}

/// <summary>Existing designs and studio drawings share the same three slots.</summary>
public static class UnderwearSlots
{
    /// <summary>The slot for a catalogue design.</summary>
    public static UnderwearSlot Of(MarkingCategories category) => category switch
    {
        MarkingCategories.UndergarmentTop => UnderwearSlot.Top,
        MarkingCategories.UndergarmentBottom => UnderwearSlot.Bottom,
        MarkingCategories.UndergarmentSocks => UnderwearSlot.Socks,
        _ => UnderwearSlot.None,
    };

    /// <summary>The slot for art drawn directly on the body canvas.</summary>
    public static UnderwearSlot Of(CustomMarkingPlacement placement) => placement switch
    {
        CustomMarkingPlacement.UndergarmentTop => UnderwearSlot.Top,
        CustomMarkingPlacement.UndergarmentBottom => UnderwearSlot.Bottom,
        CustomMarkingPlacement.UndergarmentSocks => UnderwearSlot.Socks,
        _ => UnderwearSlot.None,
    };
}
