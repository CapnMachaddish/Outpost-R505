using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.Breath;

/// <summary>
/// The breaths an Oni has gathered by sitting still, shown as flames over the shoulders. They pay for feats. Read and
/// spend them through <see cref="WGOniBreathSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGOniBreathComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Count;

    [DataField]
    public int Max = 3;

    /// <summary>How long they sit for each.</summary>
    [DataField]
    public TimeSpan GatherTime = TimeSpan.FromSeconds(8);

    /// <summary>How long after the last one was gathered they are all gone.</summary>
    [DataField]
    public TimeSpan FadeTime = TimeSpan.FromMinutes(10);

    /// <summary>The wait between two that are let go in a fight.</summary>
    [DataField]
    public TimeSpan ReleaseGap = TimeSpan.FromSeconds(6);

    /// <summary>How long a breath let go on their feet waits for a heavy blow to go into.</summary>
    [DataField]
    public TimeSpan SteadyTime = TimeSpan.FromSeconds(8);

    /// <summary>How far a clap blows out fires and clears smoke, in tiles.</summary>
    [DataField]
    public float ClapRange = 3f;

    /// <summary>How long someone has to stay beside them, and how near, to get up calmer.</summary>
    [DataField]
    public TimeSpan CompanyTime = TimeSpan.FromMinutes(1);

    [DataField]
    public float CompanyRange = 2f;

    [DataField]
    public float CompanyComfort = 10f;

    /// <summary>How long until sitting with them does the same person good again.</summary>
    [DataField]
    public TimeSpan CompanyWait = TimeSpan.FromMinutes(10);

    /// <summary>Those who were calmed lately, and until when that lasts. Getting up doesn't change it.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Calmed = new();

    [DataField]
    public EntProtoId SitAction = "WGActionSitStill";

    [DataField]
    public EntProtoId ReleaseAction = "WGActionLetBreathGo";

    [DataField]
    public EntProtoId ClapAction = "WGActionBreathClap";

    [DataField]
    public EntityUid? SitActionEntity;

    [DataField]
    public EntityUid? ReleaseActionEntity;

    [DataField]
    public EntityUid? ClapActionEntity;

    [DataField]
    public SoundSpecifier ReleaseSound =
        new SoundPathSpecifier("/Audio/Effects/Gasp/gasp_male1.ogg", AudioParams.Default.WithVolume(2f).WithPitchScale(0.55f));

    [DataField]
    public SoundSpecifier ClapSound = new SoundCollectionSpecifier("ClapSingle", AudioParams.Default.WithVolume(6f).WithPitchScale(0.7f));

    /// <summary>Until then no hit breaks their next heavy blow.</summary>
    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan SteadyUntil;

    /// <summary>When all of them fade.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan FadesAt;

    /// <summary>When the next one can be let go in a fight.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan NextRelease;
}

/// <summary>Someone sitting cross-legged and still.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGSittingStillComponent : Component
{
    /// <summary>When the next breath is gathered.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan NextBreath;

    /// <summary>Where they sit. Moved off it, they are disturbed.</summary>
    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>Those who keep them company: since when, and where they stay.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, (TimeSpan Since, Vector2 Spot)> Company = new();
}

/// <summary>Raised on an Oni when the number of breaths they have changes, on the server and on clients.</summary>
[ByRefEvent]
public readonly record struct WGOniBreathChangedEvent(int Count);

/// <summary>Sit down cross-legged, or get up.</summary>
public sealed partial class WGSitStillActionEvent : InstantActionEvent;

/// <summary>Let a breath go: steady the next heavy blow, or be up from the floor.</summary>
public sealed partial class WGLetBreathGoActionEvent : InstantActionEvent;

/// <summary>Clap with a breath.</summary>
public sealed partial class WGBreathClapActionEvent : InstantActionEvent;
