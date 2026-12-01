using Content.Shared._WG.EngineCompat;
using Robust.Server.Physics;

namespace Content.Server._WG.EngineCompat;

/// <inheritdoc/>
public sealed class WGReanchorSystem : SharedWGReanchorSystem
{
    [Dependency] private GridFixtureSystem _gridFixture = default!;

    public override bool IsReanchoring(EntityUid uid) => _gridFixture.IsReanchoring(uid);
}
