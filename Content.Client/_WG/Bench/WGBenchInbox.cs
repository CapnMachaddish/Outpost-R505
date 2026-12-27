using Content.Shared._WG.Bench;
using Robust.Client.Player;

namespace Content.Client._WG.Bench;

/// <summary>Match a private Bench message to its PDA refresh in either arrival order.</summary>
public sealed partial class WGBenchInbox : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    private readonly Queue<WGBenchPrivateState> _recent = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGBenchPrivateState>(OnState);
    }

    private void OnState(WGBenchPrivateState message)
    {
        if (_recent.Count >= 4)
            _recent.Dequeue();
        _recent.Enqueue(message);
    }

    internal bool Holding(EntityUid loader, EntityUid viewer) =>
        _player.LocalEntity == viewer && Exists(loader) && Transform(loader).ParentUid == viewer;

    internal WGBenchUiState? Read(EntityUid loader, int sequence, out EntityUid viewer)
    {
        viewer = default;
        foreach (var message in _recent)
        {
            if (message.Sequence != sequence || GetEntity(message.Loader) != loader)
                continue;

            viewer = GetEntity(message.Viewer);
            if (Holding(loader, viewer))
                return message.State;
        }

        return null;
    }
}
