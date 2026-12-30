using Content.Shared._WG.QuickSignals;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.QuickSignals;

public sealed partial class WGQuickSignalClientSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    /// <summary>The icon over each body that signalled lately, and when it went up.</summary>
    private readonly Dictionary<EntityUid, (WGQuickSignalPrototype Signal, TimeSpan Start)> _heads = new();

    private readonly List<EntityUid> _gone = new();

    /// <summary>Icons over heads now, by body.</summary>
    public IReadOnlyDictionary<EntityUid, (WGQuickSignalPrototype Signal, TimeSpan Start)> Heads => _heads;

    private void InitializeHeads()
    {
        _overlays.AddOverlay(new WGQuickSignalHeadOverlay(EntityManager));
    }

    private void ShutdownHeads()
    {
        _overlays.RemoveOverlay<WGQuickSignalHeadOverlay>();
        _heads.Clear();
    }

    /// <summary>Pops the signal's icon over the sender, in place of any icon already there.</summary>
    private void PopUp(WGQuickSignalEvent notice, WGQuickSignalPrototype signal)
    {
        if (signal.Icon != null && TryGetEntity(notice.Body, out var body))
            _heads[body.Value] = (signal, _timing.CurTime);
    }

    private void UpdateHeads()
    {
        foreach (var (body, head) in _heads)
        {
            if (_timing.CurTime - head.Start > WGQuickSignalHeadOverlay.Duration || TerminatingOrDeleted(body))
                _gone.Add(body);
        }

        foreach (var body in _gone)
        {
            _heads.Remove(body);
        }

        _gone.Clear();
    }
}
