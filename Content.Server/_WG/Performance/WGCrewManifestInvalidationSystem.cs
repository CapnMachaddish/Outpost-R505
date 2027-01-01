using Content.Server.CrewManifest;
using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Server._WG.Performance;

/// <summary>
/// Drops the crew manifest built this tick when a player attaches or leaves a body, or the round restarts, since the
/// manifest lists players' bodies and those changes raise no station record event.
/// </summary>
public sealed partial class WGCrewManifestInvalidationSystem : EntitySystem
{
    [Dependency] private CrewManifestSystem _manifest = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(_ => _manifest.WGInvalidateManifest());
        SubscribeLocalEvent<PlayerDetachedEvent>(_ => _manifest.WGInvalidateManifest());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _manifest.WGInvalidateManifest());
    }
}
