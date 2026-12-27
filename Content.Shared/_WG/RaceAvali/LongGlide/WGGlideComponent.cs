using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceAvali.LongGlide;

/// <summary>
/// Turns a fall into a slow slide down and forward, for a wearer of wings that has said it wants that. Off by default,
/// and a fall with it off is an ordinary fall.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(WGGlideSystem))]
public sealed partial class WGGlideComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionAvaliGlide";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;

    /// <summary>The next fall becomes a glide.</summary>
    [DataField, AutoNetworkedField]
    public bool Ready;

    /// <summary>The wings are open now.</summary>
    [DataField, AutoNetworkedField]
    public bool Gliding;

    /// <summary>Where the glide is heading, in the world.</summary>
    [DataField, AutoNetworkedField]
    public Angle Heading;

    /// <summary>
    /// The wings stay folded for the rest of this fall: it began before they were ready or came from orbit, or a hit or
    /// the owner folded them. Standing on something, or flying, clears it.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool Spent;

    /// <summary>Levels lost a second. A landing starts to hurt at 3.5.</summary>
    [DataField]
    public float SinkSpeed = 1f / 6f;

    /// <summary>Tiles covered a second, always forward.</summary>
    [DataField]
    public float ForwardSpeed = 2.5f;

    /// <summary>How fast steering turns it, in degrees a second.</summary>
    [DataField]
    public float TurnSpeed = 120f;

    /// <summary>A hit of this much damage or more folds the wings.</summary>
    [DataField]
    public float FoldDamage = 1f;

    /// <summary>How long a landing among trees or in water trips it up.</summary>
    [DataField]
    public TimeSpan TripTime = TimeSpan.FromSeconds(2);

    /// <summary>Outer clothing that slows its wearer to less than this share is too heavy to glide in.</summary>
    [DataField]
    public float LightestDrag = 0.85f;
}

/// <summary>Raised on an Avali that readies its wings for the next fall, or folds them.</summary>
public sealed partial class WGGlideActionEvent : InstantActionEvent;
