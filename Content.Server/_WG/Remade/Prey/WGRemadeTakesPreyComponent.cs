using Content.Shared.Damage;
using Robust.Shared.Audio;

namespace Content.Server._WG.Remade.Prey;

/// <summary>Where a Remade's business with a downed body stands.</summary>
public enum WGRemadePreyStage : byte
{
    /// <summary>No body.</summary>
    None,

    /// <summary>Walking to a body it means to drag off.</summary>
    Seek,

    /// <summary>Dragging the body to the others.</summary>
    Drag,

    /// <summary>At the body, eating.</summary>
    Feed,
}

/// <summary>
/// What a Remade does with someone who is down and still alive (the <c>WGRemadeTakesPrey</c> trait): it takes hold and
/// drags them off to where more of its own are, ignoring everyone else until it is hurt enough to let go, and there, or
/// where they lie if there is nowhere to take them, it feeds. <see cref="WGRemadePreySystem"/> runs it as a numob job.
/// </summary>
[RegisterComponent]
public sealed partial class WGRemadeTakesPreyComponent : Component
{
    /// <summary>Whether it drags the downed off. One that doesn't only feeds where they lie.</summary>
    [DataField]
    public bool Drags = true;

    /// <summary>How far from it a downed body may lie.</summary>
    [DataField]
    public float SearchRange = 9f;

    /// <summary>A body with this many of the others on it already is left to them.</summary>
    [DataField]
    public int MaxFeeders = 2;

    /// <summary>How close it has to be to take hold or to feed.</summary>
    [DataField]
    public float GrabRange = 1.5f;

    /// <summary>How far from the body the others it drags towards may be.</summary>
    [DataField]
    public float DenRange = 40f;

    /// <summary>They have to be at least this far from the body, or it is among them already.</summary>
    [DataField]
    public float DenGap = 9f;

    /// <summary>Remade this close to one another are together; it drags towards the most of them.</summary>
    [DataField]
    public float DenCluster = 6f;

    /// <summary>How close to them it lets go.</summary>
    [DataField]
    public float DropRange = 2.5f;

    /// <summary>The longest it drags one body, in seconds.</summary>
    [DataField]
    public float DragTime = 30f;

    /// <summary>Hurt this much since it went for the body, it lets go and fights.</summary>
    [DataField]
    public float LetGoDamage = 20f;

    /// <summary>Seconds a body that was let go of is left where it lies before anything drags it again.</summary>
    [DataField]
    public float LeaveTime = 45f;

    /// <summary>Seconds between bites while it feeds.</summary>
    [DataField]
    public float FeedInterval = 1.6f;

    [DataField]
    public DamageSpecifier FeedDamage = new();

    /// <summary>Bleeding each bite adds.</summary>
    [DataField]
    public float FeedBleed = 1.5f;

    [DataField]
    public SoundSpecifier? FeedSound = new SoundCollectionSpecifier("WGRemadeBite");

    /// <summary>How often one with no body looks for one, and one with a body looks it over.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>The body it has business with.</summary>
    [ViewVariables]
    public EntityUid? Prey;

    /// <summary>One of the others it drags the body towards.</summary>
    [ViewVariables]
    public EntityUid? Den;

    /// <summary>It is here to eat, not to drag.</summary>
    [ViewVariables]
    public bool Feeding;

    /// <summary>Changes with every new body or change of purpose, so a plan made for the old one fails.</summary>
    [ViewVariables]
    public int Revision;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextFeed;

    [ViewVariables]
    public TimeSpan DragUntil;

    /// <summary>The damage it had taken when it went for the body.</summary>
    [ViewVariables]
    public float DamageAtClaim;

    /// <summary>Bodies it has dragged off, and bites it has taken feeding.</summary>
    [ViewVariables]
    public int Dragged;

    [ViewVariables]
    public int Feeds;
}
