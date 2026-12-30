using Content.Shared.Alert;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceResomi.ShoulderSeat;

/// <summary>
/// A body small enough to ride on the shoulder of anyone of ordinary build, whatever its own size setting, and that
/// keeps its hands to itself up there.
/// </summary>
[RegisterComponent]
public sealed partial class WGShoulderPerchComponent : Component
{
    /// <summary>How many times its own weight a carrier has to be. This leaves out the other small races.</summary>
    [DataField]
    public float MassRatio = 1.25f;

    /// <summary>Headgear that leaves no room on the shoulder.</summary>
    [DataField]
    public EntityWhitelist? BlockedHeadwear;

    /// <summary>The question put to someone asked for a ride.</summary>
    [DataField]
    public ProtoId<AlertPrototype> AskAlert = "WGShoulderSeatAsk";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(15);

    /// <summary>How long a fall puts both of them on the floor.</summary>
    [DataField]
    public TimeSpan FallTime = TimeSpan.FromSeconds(2);

    /// <summary>When it may next be told that it can't fight from up there.</summary>
    [ViewVariables]
    public TimeSpan NextNotice;
}
