using Content.Shared._WG.SsdIndicator;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.SsdIndicator;

/// <summary>Notes on a player's body when they disconnect, so close examine can say roughly how long ago (#1321).</summary>
public sealed partial class WGSsdSinceSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected
            || !TryComp<MindComponent>(args.Session.ContentData()?.Mind, out var mind)
            || mind.OwnedEntity is not { } body)
            return;

        EnsureComp<WGSsdSinceComponent>(body).Since = _timing.CurTime;
    }
}
