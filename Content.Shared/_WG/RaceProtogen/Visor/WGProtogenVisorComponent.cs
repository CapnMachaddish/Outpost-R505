using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>
/// A visor or a screen for a face that shows a feeling. What it shows is kept here and drawn over the marking, so the marking
/// itself and the saved character never change.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGProtogenVisorComponent : Component
{
    /// <summary>What opens the wheel of moods, or null where something else does.</summary>
    [DataField]
    public EntProtoId? Action = "WGActionVisorMood";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The visor markings that can be coloured. On any other head only the examine line shows.</summary>
    [DataField]
    public Dictionary<ProtoId<MarkingPrototype>, WGVisorArt> Art = new();

    /// <summary>What the player reads it called.</summary>
    [DataField]
    public WGVisorKind Kind;

    /// <summary>
    /// Whether there is none until its player makes one. Without it no mood is held or shown, and the marking stays as it is.
    /// Sent with the head and what it is above, as a body can get its visor with the Synthetic biotype (wgBiotypeExtra). The other
    /// fields a client reads are at their defaults there.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Optional;

    /// <summary>The markings that one the player made takes the place of, besides those in <see cref="Art"/>. Often none.</summary>
    [DataField]
    public HashSet<ProtoId<MarkingPrototype>> Replaces = new();

    /// <summary>The head that a visor the player made is cut to, or null for a species whose heads differ.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<WGVisorHeadPrototype>? Head;

    /// <summary>Those heads, by the marking each is drawn with. One that isn't here has nothing to show a visor on.</summary>
    [DataField]
    public Dictionary<ProtoId<MarkingPrototype>, ProtoId<WGVisorHeadPrototype>> Heads = new();

    /// <summary>The layer it is drawn above. It is hidden with the snout, as what covers a face does that.</summary>
    [DataField]
    public HumanoidVisualLayers Layer = HumanoidVisualLayers.Snout;

    /// <summary>Where something has to be worn to cover it.</summary>
    [DataField]
    public SlotFlags CoveredBy = SlotFlags.All;

    /// <summary>The markings it is drawn above.</summary>
    [DataField, AutoNetworkedField]
    public List<MarkingCategories> Above = new() { MarkingCategories.Snout };

    /// <summary>Whether whatever hides a face covers it too, also where its layer is still drawn.</summary>
    [DataField]
    public bool HiddenWithFace = true;

    /// <summary>The one a player starts with in the editor, as <see cref="WGVisorCode"/> writes it. Empty for the usual.</summary>
    [DataField]
    public string Start = string.Empty;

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

    /// <summary>Whether what is worn over the face hides the visor by now, for one that is optional.</summary>
    [ViewVariables]
    public bool Hides;

    /// <summary>When another mood can be held.</summary>
    [ViewVariables]
    public TimeSpan NextMood;

    /// <summary>When the visor can look different again.</summary>
    [ViewVariables]
    public TimeSpan NextLook;
}

/// <summary>What a visor is called. A screen is one in an old monitor.</summary>
public enum WGVisorKind : byte
{
    Visor,
    Screen,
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
    /// <summary>What the body reports about itself. It goes over any mood until the cause is gone.</summary>
    public ProtoId<WGVisorMoodPrototype>? Status;

    public void Show(WGVisorEffect effect)
    {
        if (effect > Effect)
            Effect = effect;
    }
}

/// <summary>Raised on a body that is about to hold a mood, or to let go of one. Anything else on its visor makes room.</summary>
[ByRefEvent]
public record struct WGVisorHoldAttemptEvent(bool Cancelled);

/// <summary>Opens the wheel of moods on the owner's client.</summary>
public sealed partial class WGVisorMoodActionEvent : InstantActionEvent;

/// <summary>Client to server: hold this mood, or none with null.</summary>
[Serializable, NetSerializable]
public sealed class WGPickVisorMoodMessage : EntityEventArgs
{
    public ProtoId<WGVisorMoodPrototype>? Mood;
}
