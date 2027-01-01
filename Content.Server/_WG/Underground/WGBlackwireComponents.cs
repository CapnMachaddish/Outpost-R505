using Content.Server._WG.Contracts;

namespace Content.Server._WG.Underground;

/// <summary>The parties and account must still match when processing finishes.</summary>
internal readonly record struct WGBlackwireScan(WGContractHolder Thief, EntityUid Body, WGContractHolder Victim,
    int Slot, bool Persistent);

/// <summary>Single-use reader sold by Rook.</summary>
[RegisterComponent]
public sealed partial class WGBlackwireSkimmerComponent : Component
{
    /// <summary>Bind the mobile processing step to the original bodies and character account.</summary>
    internal WGBlackwireScan? Scan;
}

/// <summary>Only the original token can release its matching reserve.</summary>
[RegisterComponent]
public sealed partial class WGBlackwireTokenComponent : Component;
