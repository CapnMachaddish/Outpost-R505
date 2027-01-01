using System.Linq;
using System.Reflection;
using Content.Server.Symphony;
using Prometheus;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;

namespace Content.Server._WG.Performance;

/// <summary>
/// Exports <c>wg_build_info</c>, always 1, whose labels say what is running: the build, the engine, the commit each was
/// built from and the test merged pull requests. Stored beside the other metrics, it tells one build's figures from
/// another's weeks later.
/// </summary>
public sealed partial class WGBuildInfoSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _resources = default!;

    private static readonly Gauge BuildInfo = Metrics.CreateGauge(
        "wg_build_info",
        "Always 1; its labels say which build and engine are running",
        new GaugeConfiguration { LabelNames = ["version", "commit", "engine", "engine_commit", "test_merges"] });

    public override void Initialize()
    {
        base.Initialize();

        // Read once whoever asks first; this system may start before Symphony's.
        SymphonyTestMerges.Load(_resources, Log);
        BuildInfo.WithLabels(
            _cfg.GetCVar(CVars.BuildVersion),
            CommitOf(typeof(WGBuildInfoSystem).Assembly),
            _cfg.GetCVar(CVars.BuildEngineVersion),
            CommitOf(typeof(Robust.Server.Physics.GridFixtureSystem).Assembly),
            string.Join(',', SymphonyTestMerges.MergedPullRequests.Select(pr => pr.Number).Order())).Set(1);
    }

    /// <summary>The commit an assembly was built from, or nothing when it carries none: content does only when packaged.</summary>
    public static string CommitOf(Assembly assembly)
    {
        return CommitIn(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
    }

    /// <summary>The commit in an informational version, which the SDK writes after a plus: "1.0.0+4fd2c1...".</summary>
    public static string CommitIn(string? version)
    {
        var plus = version?.IndexOf('+') ?? -1;
        return plus < 0 ? string.Empty : version![(plus + 1)..];
    }
}
