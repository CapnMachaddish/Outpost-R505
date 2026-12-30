using Content.Server._WG.LazySolutions;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Shared.Chemistry.Components;
using Robust.Shared.Configuration;

namespace Content.Server.Chemistry.Containers.EntitySystems;

/// <summary>Reads the lazy solution switch, and knows which solutions mark what they are in; only the server has either.</summary>
public sealed partial class SolutionContainerSystem
{
    [Dependency] private IConfigurationManager _wgCfg = default!;
    [Dependency] private WGNarcoticGoodsSystem _wgNarcotics = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_wgCfg, WGLazySolutionsCVars.Enabled, value => WGLazy = value, true);
        Subs.CVar(_wgCfg, WGLazySolutionsCVars.Items, value => WGLazyItems = value, true);
        Subs.CVar(_wgCfg, WGLazySolutionsCVars.Pools, value => WGLazyPools = value, true);
    }

    /// <summary>A street drug makes what holds it contraband the moment its solution is made.</summary>
    protected override bool WGMarksOwner(Solution solution) => _wgNarcotics.HoldsNarcotics(solution);
}
