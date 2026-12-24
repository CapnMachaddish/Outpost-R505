using System.Numerics;
using Content.Shared.Construction.Prototypes;
using Robust.Client.GameObjects;

namespace Content.Client.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private SpriteSystem _wgSprite = default!;

    /// <summary>Draws a blueprint, placed or on the cursor, where the finished structure will be drawn.</summary>
    public void WgOffsetGhost(EntityUid? ghost, ConstructionPrototype? prototype)
    {
        if (ghost is { } uid && prototype != null && prototype.GhostOffset != Vector2.Zero)
            _wgSprite.SetOffset(uid, prototype.GhostOffset);
    }
}