using Content.Shared._WG.Vigil;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Vigil;

/// <summary>Draws what someone keeping a vigil heard as rings that spread and fade, over the dark of their shut eyes.</summary>
public sealed class WGVigilRippleOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private const int Rings = 2;
    private const float StartRadius = 0.15f;
    private const float Spread = 0.7f;
    private const float Alpha = 0.55f;

    private static readonly Color RunningColor = Color.FromHex("#F2D59B");
    private static readonly Color VoiceColor = Color.FromHex("#9BD8F2");
    private static readonly Color MachineColor = Color.FromHex("#8C93A3");

    private readonly IEntityManager _entMan;
    private readonly IPlayerManager _player;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;
    private readonly WGVigilRippleSystem _ripples;

    public WGVigilRippleOverlay(IEntityManager entMan, IPlayerManager player, IGameTiming timing, WGVigilRippleSystem ripples)
    {
        _entMan = entMan;
        _player = player;
        _timing = timing;
        _ripples = ripples;
        _transform = entMan.System<SharedTransformSystem>();

        // Blindness blacks out the view in this same space, so it has to come first.
        ZIndex = 10;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _ripples.Ripples.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } player || !_entMan.TryGetComponent(player, out TransformComponent? xform) || xform.MapID != args.MapId)
            return;

        var handle = args.WorldHandle;
        var here = _transform.GetWorldPosition(xform);
        var floor = xform.ParentUid.IsValid() ? _transform.GetWorldRotation(xform.ParentUid) : Angle.Zero;
        var life = (float) WGVigilRippleSystem.Life.TotalSeconds;
        foreach (var (contact, start) in _ripples.Ripples)
        {
            var age = (float) (_timing.RealTime - start).TotalSeconds / life;
            if (age >= 1f)
                continue;

            var center = here + floor.RotateVec(contact.Offset);
            var color = ColorOf(contact.Kind);
            for (var i = 0; i < Rings; i++)
            {
                var ring = age - i * 0.2f;
                if (ring > 0f)
                    handle.DrawCircle(center, StartRadius + Spread * ring, color.WithAlpha(Alpha * (1f - ring)), false);
            }
        }
    }

    private static Color ColorOf(WGVigilSounds kind)
    {
        return kind switch
        {
            WGVigilSounds.Running => RunningColor,
            WGVigilSounds.Voices => VoiceColor,
            _ => MachineColor,
        };
    }
}
