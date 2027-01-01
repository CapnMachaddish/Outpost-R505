using Content.Server.Physics.Controllers;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameStates;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>
/// Lets go of the movement and helm keys of a player whose client goes silent, disconnects or leaves the body. The
/// server only hears of a key press and its release, so without this a lost connection leaves the key down.
/// </summary>
public sealed partial class WGHeldInputReleaseSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerGameStateManager _states = default!;
    [Dependency] private MoverController _mover = default!;

    /// <summary>How long a client may acknowledge no game state before its held keys are let go.</summary>
    public const int SilentSeconds = 2;

    private readonly Dictionary<ICommonSession, GameTick> _lastAck = new();
    private readonly List<ICommonSession> _silent = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PilotComponent, PlayerDetachedEvent>(OnPlayerDetached);
        _states.ClientAck += OnClientAck;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _states.ClientAck -= OnClientAck;
    }

    private void OnPlayerDetached(Entity<PilotComponent> ent, ref PlayerDetachedEvent args)
    {
        ent.Comp.HeldButtons = ShuttleButtons.None;
    }

    private void OnClientAck(ICommonSession session, GameTick tick)
    {
        _lastAck[session] = _timing.CurTick;
    }

    /// <summary>Counted in ticks, so a server hitch doesn't make every client look silent.</summary>
    public override void Update(float frameTime)
    {
        var limit = (uint) (_timing.TickRate * SilentSeconds);
        foreach (var (session, last) in _lastAck)
        {
            if (_timing.CurTick.Value > last.Value + limit)
                _silent.Add(session);
        }

        foreach (var session in _silent)
        {
            // Back on the list with the client's next acknowledgement.
            _lastAck.Remove(session);
            if (session.AttachedEntity is { } entity)
                _mover.WgReleaseHeldInput(entity);
        }

        _silent.Clear();
    }
}