using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server._WG.Numob;

/// <summary>Lets a mob call out lines or sounds on events, with an ally replying.</summary>
[RegisterComponent]
public sealed partial class MobBarkComponent : Component
{
    /// <summary>
    /// Bark sets (`barks/&lt;set&gt;.ftl`), the first with lines for an event is used. None means no lines.
    /// </summary>
    [DataField]
    public List<string> Sets = new();

    /// <summary>Settings per event. A trait setting some events keeps the rest from the trait below it.</summary>
    [DataField, AlwaysPushInheritance]
    public Dictionary<MobBarkKind, MobBarkEvent> Events = new();

    /// <summary>Shortest time between two barks from this mob, unless the later one has a higher priority.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(6);

    /// <summary>How long a bark kind stays quiet for the mob's side (its group) once any mob of it says it.</summary>
    [DataField]
    public TimeSpan KindCooldown = TimeSpan.FromSeconds(4);

    /// <summary>How far a bark keeps other mobs quiet.</summary>
    [DataField]
    public float AreaRange = 6f;

    /// <summary>How long a bark keeps barks of the same or a lower priority quiet within the area range.</summary>
    [DataField]
    public TimeSpan AreaGap = TimeSpan.FromSeconds(1.5);

    /// <summary>Least seconds before an ally replies.</summary>
    [DataField]
    public float ReplyDelayMin = 0.8f;

    /// <summary>Most seconds before an ally replies.</summary>
    [DataField]
    public float ReplyDelayMax = 1.2f;

    /// <summary>How far away an ally can be and still reply.</summary>
    [DataField]
    public float ReplyRange = 8f;

    /// <summary>Share of the damage to incapacitation above which a hit makes the mob bark.</summary>
    [DataField]
    public float HurtAbove = 0.5f;

    /// <summary>The mob only barks with a player within this range.</summary>
    [DataField]
    public float HearRange = 12f;

    /// <summary>Keeps barks out of the chat box and the admin log.</summary>
    [DataField]
    public bool HideChat = true;

    /// <summary>Least time between two idle barks. Idle barks are off while the longest time is zero.</summary>
    [DataField]
    public TimeSpan IdleMin = TimeSpan.FromSeconds(40);

    /// <summary>Most time between two idle barks.</summary>
    [DataField]
    public TimeSpan IdleMax = TimeSpan.Zero;

    /// <summary>Most targets the mob remembers barking about.</summary>
    [DataField]
    public int SeenMax = 8;

    /// <summary>Lowest voice pitch the mob can get. The voice keeps its own pitch while the highest is zero.</summary>
    [DataField]
    public float VoicePitchMin;

    /// <summary>Highest voice pitch the mob can get.</summary>
    [DataField]
    public float VoicePitchMax;

    /// <summary>Earliest time of this mob's next bark of the same or a lower priority.</summary>
    [ViewVariables]
    public TimeSpan NextBark;

    /// <summary>The priority of the mob's last bark.</summary>
    [ViewVariables]
    public int LastPriority;

    /// <summary>When the mob next says an idle bark.</summary>
    [ViewVariables]
    public TimeSpan NextIdle;

    /// <summary>The targets of the mob's barks on events that remember them.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Seen = new();

    /// <summary>True once the mob's voice pitch has been picked.</summary>
    [ViewVariables]
    public bool Voiced;
}

/// <summary>The settings for one bark kind.</summary>
[DataDefinition]
public sealed partial class MobBarkEvent
{
    /// <summary>Replaces the component's kind cooldown for this kind.</summary>
    [DataField]
    public TimeSpan? Cooldown;

    /// <summary>A bark skips the mob's cooldown and the area gap set by a bark of a lower priority.</summary>
    [DataField]
    public int Priority = 1;

    /// <summary>Remembers the bark's target. A later bark of this kind about it uses the `again` lines.</summary>
    [DataField]
    public bool Remember;

    /// <summary>A sound played with the bark.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>An emote whose sound, from the mob's own emote sounds, is played with the bark.</summary>
    [DataField]
    public ProtoId<EmotePrototype>? Emote;
}

/// <summary>The events a mob barks on.</summary>
public enum MobBarkKind : byte
{
    Contact,
    Lost,
    Rushed,
    Gun,
    ManDown,
    LastStanding,
    FallBack,
    Flee,
    Hit,
    Grenade,
    Flank,
    NoCover,
    Reload,
    Search,
    Clear,
    LeaderDown,
    Rally,
    Dry,
    Surrender,
    GroupSurrender,
    Rout,
    LastStand,
    Surrendered,
    Radio,
    LowAmmo,
    Suspect,
    TargetDown,
    TargetReloading,
    TargetDry,
    TargetFled,
    Idle,
    Missing,
    Warn,

    /// <summary>Off to fetch what a need takes (<see cref="MobNeedSystem"/>).</summary>
    Fetch,

    /// <summary>No means left for a need.</summary>
    GiveUp,
}

/// <summary>Why a bark was not said.</summary>
public enum MobBarkDrop : byte
{
    Cooldown,
    Area,
    Unheard,
    NoLines,
    Count,
}
