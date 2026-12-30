using System.Numerics;
using Content.Shared._WG.AiCockpit;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.AiCockpit;

/// <summary>Keeps the last refusals and the last trail for as long as they are drawn.</summary>
public sealed partial class WGAiAnswerSystem : SharedWGAiAnswerSystem
{
    /// <summary>How long a refusal stays above a thing, and how long a trail takes to fade.</summary>
    public static readonly TimeSpan RefusalLife = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan TrailLife = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    /// <summary>By what was clicked, so clicking again doesn't stack the words.</summary>
    private readonly Dictionary<EntityUid, (WGAiRefusal Reason, TimeSpan At)> _refusals = new();

    public IReadOnlyDictionary<EntityUid, (WGAiRefusal Reason, TimeSpan At)> Refusals => _refusals;

    public (EntityUid Ship, Vector2 From, Vector2 To, TimeSpan At)? Trail { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAiRefusalEvent>(OnRefusal);
        SubscribeNetworkEvent<WGAiTrailEvent>(OnTrail);
        _overlays.AddOverlay(new WGAiCockpitOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGAiCockpitOverlay>();
    }

    private void OnRefusal(WGAiRefusalEvent args)
    {
        if (!TryGetEntity(args.Target, out var target))
            return;

        var now = _timing.RealTime;
        foreach (var old in new List<EntityUid>(_refusals.Keys))
        {
            if (now - _refusals[old].At > RefusalLife)
                _refusals.Remove(old);
        }

        _refusals[target.Value] = (args.Reason, now);
    }

    private void OnTrail(WGAiTrailEvent args)
    {
        if (TryGetEntity(args.Ship, out var ship))
            Trail = (ship.Value, args.From, args.To, _timing.RealTime);
    }
}
