using Content.Shared.Roles;
using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.StationRoles;

/// <summary>
/// On a store whose balance is its staff's common pot, such as the MMC requisition kiosk: lets one of them clock out with
/// their cut of it.
/// </summary>
[RegisterComponent]
public sealed partial class WGClockOutComponent : Component
{
    /// <summary>The jobs that share the pot.</summary>
    [DataField(required: true)]
    public HashSet<ProtoId<JobPrototype>> Jobs = new();

    /// <summary>The currency the pot is held in.</summary>
    [DataField(required: true)]
    public ProtoId<CurrencyPrototype> Currency;

    /// <summary>Thalers handed out for each unit of the currency; keep it at what the store's own payout listings give.</summary>
    [DataField(required: true)]
    public int CashEach;
}
