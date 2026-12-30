using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerAsk;

/// <summary>What this player is being asked, oldest first for each alert.</summary>
[RegisterComponent, Access(typeof(WGPlayerAskSystem))]
public sealed partial class WGAskedComponent : Component
{
    [ViewVariables]
    public Dictionary<ProtoId<AlertPrototype>, List<WGPlayerAsk>> Asks = new();
}

/// <summary>One question: who asks, and until when it can be answered.</summary>
public readonly record struct WGPlayerAsk(EntityUid Asker, TimeSpan Until);

/// <summary>Raised on the one who asked when the other player said yes in time.</summary>
[ByRefEvent]
public readonly record struct WGAskAcceptedEvent(EntityUid Asked, ProtoId<AlertPrototype> Alert);
