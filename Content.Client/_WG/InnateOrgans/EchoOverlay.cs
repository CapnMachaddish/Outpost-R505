using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.InnateOrgans;

/// <summary>Draws what an echo found: a ring that runs outwards, and a mark on each creature it came back from.</summary>
public sealed class EchoOverlay : Overlay
{
    private const float RingSeconds = 0.6f;
    private const float FadeSeconds = 3f;
    private const float MarkRadius = 0.3f;

    private static readonly Color Mark = Color.FromHex("#9FE8FF");

    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;

    private EntityCoordinates _origin;
    private float _range;
    private TimeSpan _start;
    private List<EntityCoordinates> _found = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    /// <summary>True with reduced motion: the marks show at once, without the ring.</summary>
    public bool Still;

    /// <summary>How many marks are showing.</summary>
    public int Showing => Age > FadeSeconds ? 0 : _found.Count;

    private float Age => (float) (_timing.RealTime - _start).TotalSeconds;

    public EchoOverlay(IGameTiming timing, SharedTransformSystem transform)
    {
        _timing = timing;
        _transform = transform;
    }

    public void Show(EntityCoordinates origin, float range, List<EntityCoordinates> found)
    {
        _origin = origin;
        _range = range;
        _found = found;
        _start = _timing.RealTime;
    }

    public void Clear() => _found = new List<EntityCoordinates>();

    protected override bool BeforeDraw(in OverlayDrawArgs args) => _range > 0f && Age <= FadeSeconds;

    protected override void Draw(in OverlayDrawArgs args)
    {
        var centre = _transform.ToMapCoordinates(_origin, false);
        if (centre.MapId != args.MapId)
            return;

        var age = Age;
        var handle = args.WorldHandle;
        var reach = Still ? _range : _range * Math.Min(1f, age / RingSeconds);
        if (!Still && age < RingSeconds)
            handle.DrawCircle(centre.Position, reach, Mark.WithAlpha(0.35f * (1f - age / RingSeconds)), false);

        var alpha = 0.8f * (1f - age / FadeSeconds);
        foreach (var found in _found)
        {
            var at = _transform.ToMapCoordinates(found, false);
            if (at.MapId != args.MapId || Vector2.Distance(at.Position, centre.Position) > reach + MarkRadius)
                continue;

            handle.DrawCircle(at.Position, MarkRadius, Mark.WithAlpha(alpha * 0.5f));
            handle.DrawCircle(at.Position, MarkRadius, Mark.WithAlpha(alpha), false);
        }
    }
}
