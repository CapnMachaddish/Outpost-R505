using Content.Server._WG.BalanceStats;

namespace Content.Server.Explosion.EntitySystems;

public sealed partial class ExplosionSystem
{
    /// <summary>Credits what a blast does to the weapon behind it.</summary>
    [Dependency] private WGFightStatsSystem _wgFights = default!;
}
