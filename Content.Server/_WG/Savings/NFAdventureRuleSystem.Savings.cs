using Content.Server._WG.Savings;

namespace Content.Server._NF.GameRule;

public sealed partial class NFAdventureRuleSystem
{
    [Dependency] private WGSavingsSystem _wgSavings = default!;

    /// <summary>What a character made this round: the change in their bank plus what they moved to savings.</summary>
    private int WGProfit(EntityUid body, PlayerRoundBankInformation info, int endBalance)
    {
        var profit = (long) endBalance - info.StartBalance + _wgSavings.NetMoved(body);
        return (int) Math.Clamp(profit, int.MinValue + 1, int.MaxValue);
    }
}
