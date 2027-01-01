using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.StillPoint;

/// <summary>A Skrell who can hold the Still Point.</summary>
[RegisterComponent, Access(typeof(WGSkrellStillPointSystem))]
public sealed partial class WGSkrellStillPointComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGStillPoint";

    /// <summary>The share of Drift kept off everyone near.</summary>
    [DataField]
    public float Share = 0.5f;

    /// <summary>What it puts in the Skrell's own head each minute while it keeps Drift off someone else, and up to where.</summary>
    [DataField]
    public float OwnDrift = 3f;

    [DataField]
    public float OwnDriftMax = 60f;

    /// <summary>With more Drift than this in its own head, a Skrell can't hold it.</summary>
    [DataField]
    public float TooMuch = 50f;
}
