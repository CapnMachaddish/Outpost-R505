using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Actions;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceReptilian;

/// <summary>A body that can thump out a message with its tail. Its client opens the wheel of patterns.</summary>
[RegisterComponent]
public sealed partial class WGTailTalkComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionTailTalk";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>What a body has to understand to read the pattern.</summary>
    [DataField]
    public ProtoId<LanguagePrototype> Language = "Draconic";

    /// <summary>The emote everyone near hears and sees.</summary>
    [DataField]
    public ProtoId<EmotePrototype> Emote = "Thump";

    /// <summary>Tiles the thump carries through the floor.</summary>
    [DataField]
    public float Range = 12f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    /// <summary>When the tail can thump again. Server only.</summary>
    [ViewVariables]
    public TimeSpan NextThump;

    /// <summary>The Fluent id of what a pattern says.</summary>
    public static string PatternName(WGTailThump pattern) => pattern switch
    {
        WGTailThump.ComeHere => "wg-reptilian-thump-come-here",
        WGTailThump.Danger => "wg-reptilian-thump-danger",
        WGTailThump.Quiet => "wg-reptilian-thump-quiet",
        WGTailThump.AllWell => "wg-reptilian-thump-all-well",
        _ => "wg-reptilian-thump-help",
    };
}

/// <summary>What a pattern of thumps says.</summary>
[Serializable, NetSerializable]
public enum WGTailThump : byte
{
    ComeHere,
    Danger,
    Quiet,
    AllWell,
    Help,
}

/// <summary>Opens the wheel of patterns on the owner's client.</summary>
public sealed partial class WGTailTalkActionEvent : InstantActionEvent;

/// <summary>Client to server: thump this pattern.</summary>
[Serializable, NetSerializable]
public sealed class WGTailThumpMessage : EntityEventArgs
{
    public WGTailThump Pattern;
}
