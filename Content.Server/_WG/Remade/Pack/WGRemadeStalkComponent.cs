namespace Content.Server._WG.Remade.Pack;

/// <summary>
/// What the Remade add to numob's lurking and pack hunting (the <c>WGRemadeStalks</c> trait): one that is hiding from
/// its prey or circling it goes in the moment the prey's back is turned, and one that is being watched while others
/// are some way off cries out and runs for them, so whatever follows it meets them. <see cref="WGRemadeStalkSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class WGRemadeStalkComponent : Component
{
    /// <summary>Prey looking within this many degrees of it is watching it.</summary>
    [DataField]
    public float WatchAngle = 60f;

    /// <summary>Seconds the prey has to have its back turned, in its sight, before it goes in.</summary>
    [DataField]
    public float BackTurnedAfter = 2f;

    /// <summary>It only goes for a turned back this close.</summary>
    [DataField]
    public float BackTurnedRange = 13f;

    /// <summary>Seconds it has to have been watched before it runs for the others.</summary>
    [DataField]
    public float LureAfter = 3f;

    /// <summary>It runs for the nearest of its own between these distances from it.</summary>
    [DataField]
    public float LureGap = 9f;

    [DataField]
    public float LureReach = 30f;

    /// <summary>The longest it runs.</summary>
    [DataField]
    public float LureTime = 12f;

    /// <summary>Seconds before it will run again.</summary>
    [DataField]
    public float LureCooldown = 45f;

    /// <summary>Remade this close to someone who is pinned are told, and stop holding back.</summary>
    [DataField]
    public float PinCall = 20f;

    /// <summary>The prey the watched and unwatched clocks are counting for.</summary>
    [ViewVariables]
    public EntityUid? Prey;

    [ViewVariables]
    public TimeSpan? UnwatchedSince;

    [ViewVariables]
    public TimeSpan? WatchedSince;

    /// <summary>It is running for the others until this.</summary>
    [ViewVariables]
    public TimeSpan? LureUntil;

    /// <summary>Who it runs for.</summary>
    [ViewVariables]
    public EntityUid? LureTo;

    [ViewVariables]
    public TimeSpan NextLure;

    [ViewVariables]
    public TimeSpan NextCheck;

    /// <summary>Times it has gone for a turned back, and times it has run for the others.</summary>
    [ViewVariables]
    public int Springs;

    [ViewVariables]
    public int Lures;
}
