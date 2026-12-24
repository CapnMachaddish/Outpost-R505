using System.Numerics;
using Content.Client._WG.PixelShift;
using Content.Shared._WG.Perch;
using Content.Shared._WG.PixelShift;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Perch;

/// <summary>
/// Draws whoever sits on a perch above it. The raise is added to the sprite's offset once animations have set it, and
/// <see cref="WGPerchRestoreSystem"/> takes it off before the next frame, as pixel shifts do. The draw depth stays the
/// body's own: every perch is drawn below people already.
/// </summary>
public sealed partial class WGPerchSystem : SharedWGPerchSystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGPixelShiftVisualsSystem _pixelShift = default!;

    /// <summary>How far the offset may be from what was written and still count as untouched, in tiles.</summary>
    private const float WriteTolerance = 1e-5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        UpdatesAfter.Add(typeof(AppearanceSystem));
        // The shift goes on top of the raise, so it comes off first.
        UpdatesBefore.Add(typeof(WGPixelShiftVisualsSystem));
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<WGPerchedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var perched, out var sprite))
        {
            perched.AppliedRaise = new Vector2(0f, perched.Raise);
            perched.WrittenOffset = sprite.Offset + perched.AppliedRaise;
            _sprite.SetOffset((uid, sprite), perched.WrittenOffset);
        }
    }

    /// <inheritdoc/>
    protected override void Leaving(Entity<WGPerchedComponent> ent)
    {
        Lower(ent);
    }

    /// <summary>Takes this frame's raise off again, unless something has set the offset since.</summary>
    public void Lower(Entity<WGPerchedComponent> ent)
    {
        var raise = ent.Comp.AppliedRaise;
        ent.Comp.AppliedRaise = Vector2.Zero;
        if (raise == Vector2.Zero || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        // Someone who leaves between two frames may still have a pixel shift on top. It comes off first, or it would no
        // longer know the offset it wrote and stay in the sprite.
        if (TryComp<WGPixelShiftComponent>(ent, out var shift))
            _pixelShift.Remove((ent, shift));

        if (Vector2.DistanceSquared(sprite.Offset, ent.Comp.WrittenOffset) < WriteTolerance * WriteTolerance)
            _sprite.SetOffset((ent, sprite), sprite.Offset - raise);
    }
}
