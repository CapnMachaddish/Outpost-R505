using Content.Server._WG.LazyParts;

namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private WGLazyPartsSystem _wgLazyParts = default!;
}
