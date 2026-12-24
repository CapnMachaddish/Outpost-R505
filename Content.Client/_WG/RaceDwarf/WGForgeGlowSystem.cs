using Content.Shared._WG.RaceDwarf;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceDwarf;

/// <summary>Draws the metal on a forge heating up to its brightest and cooling again, which is what the smith strikes by.</summary>
public sealed partial class WGForgeGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>Seconds the metal takes to heat up and to cool.</summary>
    private const float Rise = 1.8f;
    private const float Fall = 0.5f;

    private const float BrightestLight = 6f;

    private static readonly Color Cold = Color.FromHex("#5a1f16");
    private static readonly Color Hot = Color.FromHex("#fff3b0");

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var pieces = EntityQueryEnumerator<WGForgePieceComponent, SpriteComponent>();
        while (pieces.MoveNext(out var uid, out var piece, out var sprite))
        {
            var heat = piece.Struck ? 0f : Heat((float) (piece.PeakAt - _timing.CurTime).TotalSeconds);
            _sprite.SetColor((uid, sprite), Color.InterpolateBetween(Cold, Hot, heat));
            if (TryComp<PointLightComponent>(uid, out var light))
                _light.SetEnergy(uid, heat * BrightestLight, light);
        }
    }

    /// <summary>How hot the metal looks, 0 to 1, with this many seconds to go before its brightest.</summary>
    private static float Heat(float toPeak)
    {
        var share = toPeak >= 0f ? 1f - toPeak / Rise : 1f + toPeak / Fall;
        share = Math.Clamp(share, 0f, 1f);
        return share * share;
    }
}
