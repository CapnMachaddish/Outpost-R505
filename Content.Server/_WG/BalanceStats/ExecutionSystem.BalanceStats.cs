using Content.Server._WG.BalanceStats;

namespace Content.Server._DV.Execution;

public sealed partial class ExecutionSystem
{
    /// <summary>Told of executions, so no weapon is credited with them.</summary>
    [Dependency] private WGFightStatsSystem _wgFights = default!;
}
