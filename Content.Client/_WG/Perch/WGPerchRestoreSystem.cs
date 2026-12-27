using Content.Client._WG.PixelShift;
using Content.Shared._WG.Perch;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Perch;

/// <summary>Takes last frame's raise off everyone on a perch before animations and visualizers read their sprite.</summary>
public sealed partial class WGPerchRestoreSystem : EntitySystem
{
    [Dependency] private WGPerchSystem _perch = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(AnimationPlayerSystem));
        UpdatesBefore.Add(typeof(AppearanceSystem));
        UpdatesAfter.Add(typeof(WGPixelShiftRestoreSystem));
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<WGPerchedComponent>();
        while (query.MoveNext(out var uid, out var perched))
        {
            _perch.Lower((uid, perched));
        }
    }
}
