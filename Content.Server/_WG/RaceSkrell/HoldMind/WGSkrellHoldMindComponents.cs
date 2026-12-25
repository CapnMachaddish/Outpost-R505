using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.HoldMind;

/// <summary>A Skrell who can hold on to a dying person's mind.</summary>
[RegisterComponent, Access(typeof(WGSkrellHoldMindSystem))]
public sealed partial class WGSkrellHoldMindComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGHoldTheMind";

    /// <summary>The share of its usual speed at which a held brain runs out of air.</summary>
    [DataField]
    public float Factor = 0.2f;

    /// <summary>The longest hold.</summary>
    [DataField]
    public TimeSpan Longest = TimeSpan.FromMinutes(5);

    /// <summary>How long a hand has to lie on someone before the Skrell is sure that nobody is there.</summary>
    [DataField]
    public TimeSpan SureTime = TimeSpan.FromSeconds(3);

    /// <summary>How long the Skrell lies on the floor when someone dies in its hold, and how long it is shaken.</summary>
    [DataField]
    public TimeSpan CollapseTime = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan ShakenTime = TimeSpan.FromMinutes(5);
}

/// <summary>Someone whose mind a Skrell holds. What it does to their brain lasts exactly as long as this does.</summary>
[RegisterComponent, Access(typeof(WGSkrellHoldMindSystem))]
public sealed partial class WGSkrellHeldMindComponent : Component
{
    [ViewVariables]
    public EntityUid Holder;

    [ViewVariables]
    public float Factor = 1f;
}
