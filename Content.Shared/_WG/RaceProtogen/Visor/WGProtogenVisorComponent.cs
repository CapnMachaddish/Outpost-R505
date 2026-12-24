using Content.Shared.Actions;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>
/// A visor that shows a feeling. What it shows is kept here and drawn over the visor marking, so the marking itself and
/// the saved character never change.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGProtogenVisorComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionVisorMood";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The visor markings that can be coloured. On any other head only the examine line shows.</summary>
    [DataField]
    public Dictionary<ProtoId<MarkingPrototype>, WGVisorArt> Art = new();

    /// <summary>The head that a visor the player made is cut to.</summary>
    [DataField]
    public ProtoId<WGVisorHeadPrototype> Head = "WGVisorHeadProtogen";

    /// <summary>The face of a visor the player made while no mood is held. It is never sent.</summary>
    [DataField]
    public ProtoId<WGVisorMoodPrototype> RestMood = "WGVisorRest";

    /// <summary>What a visor shows while its owner is knocked out or dead.</summary>
    [DataField]
    public ProtoId<WGVisorMoodPrototype> DarkMood = "WGVisorDark";

    /// <summary>What a visor shows while its owner is asleep.</summary>
    [DataField]
    public ProtoId<WGVisorMoodPrototype> SleepMood = "WGVisorSleep";

    /// <summary>The wait between two held moods.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(3);

    /// <summary>How long a laugh or a scream stays on the visor.</summary>
    [DataField]
    public TimeSpan ReactionTime = TimeSpan.FromSeconds(5);

    /// <summary>What everyone sees now, or null for the visor's own colours. A covered visor always says null.</summary>
    [AutoNetworkedField]
    public ProtoId<WGVisorMoodPrototype>? Shown;

    /// <summary>What moves over the colour now.</summary>
    [AutoNetworkedField]
    public WGVisorEffect Effect;

    /// <summary>The mood its owner holds. Server only, like the rest below.</summary>
    [ViewVariables]
    public ProtoId<WGVisorMoodPrototype>? Mood;

    [ViewVariables]
    public ProtoId<WGVisorMoodPrototype>? Reaction;

    [ViewVariables]
    public TimeSpan ReactionUntil;

    /// <summary>When another mood can be held.</summary>
    [ViewVariables]
    public TimeSpan NextMood;

    /// <summary>When the visor can look different again.</summary>
    [ViewVariables]
    public TimeSpan NextLook;
}

/// <summary>Which sprite of a visor marking is the screen, and how much its dark art has to be lit for a colour to show.</summary>
[DataDefinition]
public sealed partial class WGVisorArt
{
    [DataField(required: true)]
    public string State = string.Empty;

    [DataField]
    public float Light = 1f;
}

/// <summary>What moves over a visor's colour, the one that wins last.</summary>
[Serializable, NetSerializable]
public enum WGVisorEffect : byte
{
    None,

    /// <summary>Colours that drift into each other.</summary>
    Shimmer,

    /// <summary>A soft flicker.</summary>
    Sparks,

    /// <summary>A slow glow on a dark visor.</summary>
    Pulse,

    /// <summary>Drops in and out.</summary>
    Glitch,
}

/// <summary>Raised on a body whose visor is about to be shown. A handler puts its effect in if it wins over the one there.</summary>
[ByRefEvent]
public record struct WGVisorLookEvent(WGVisorEffect Effect)
{
    public void Show(WGVisorEffect effect)
    {
        if (effect > Effect)
            Effect = effect;
    }
}

/// <summary>Opens the wheel of moods on the owner's client.</summary>
public sealed partial class WGVisorMoodActionEvent : InstantActionEvent;

/// <summary>Client to server: hold this mood, or none with null.</summary>
[Serializable, NetSerializable]
public sealed class WGPickVisorMoodMessage : EntityEventArgs
{
    public ProtoId<WGVisorMoodPrototype>? Mood;
}
