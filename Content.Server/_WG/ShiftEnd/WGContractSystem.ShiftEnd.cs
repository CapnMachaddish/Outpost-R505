using System.Linq;

namespace Content.Server._WG.Contracts;

/// <summary>What the shift-end panel settles with contracts before an unplanned round end.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>What a player's character is owed for finished contracts and has not yet been paid.</summary>
    public int OwedTo(EntityUid mob)
    {
        return HolderOf(mob) is { } holder ? _owed.GetValueOrDefault(holder) : 0;
    }

    /// <summary>Pays what a player's character is owed into their bank, or into an Ironman's hands; the amount paid, or 0.</summary>
    public int CollectOwed(EntityUid mob)
    {
        if (HolderOf(mob) is not { } holder || !_owed.TryGetValue(holder, out var owed))
            return 0;

        PayOwed(holder, cash: true);
        return _owed.ContainsKey(holder) ? 0 : owed;
    }

    /// <summary>
    /// Calls off every live contract through no fault of its holder and returns the deposits, as the shift ends early.
    /// The number called off.
    /// </summary>
    public int VoidAllActive(string reason)
    {
        var voided = 0;
        foreach (var contract in _contracts.Values.ToList())
        {
            if (contract.Status != Content.Shared._WG.Contracts.WGContractStatus.Active)
                continue;

            Void(contract, reason);
            voided++;
        }

        return voided;
    }
}
