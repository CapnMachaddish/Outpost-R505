using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Shared._Rat.Overwatch;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Movement.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.Player;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Keeps an AI core and its client in step with the eye it looks through: a new eye when the old one is deleted with
/// the ship or drone it was over, the movement relay sent again when the player comes back to the eye, and the eye no
/// longer sent once the player has left.
/// </summary>
public sealed partial class WGAiEyeSystem : EntitySystem
{
    [Dependency] private SharedEyeSystem _eyes = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private ViewSubscriberSystem _viewSubscriber = default!;

    private readonly HashSet<EntityUid> _lost = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGAiEyeComponent, EntityTerminatingEvent>(OnEyeTerminating);
        SubscribeLocalEvent<WGAiEyeComponent, ViewSubscriberAddedEvent>(OnEyeViewed);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
    }

    /// <summary>
    /// Stops sending an AI's eye to a player who left the AI. The engine takes the actor off before it says so, so the eye
    /// system's own unsubscribe finds nobody, and what a player is subscribed to is sent and drawn whatever its layer.
    /// </summary>
    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (TryComp<EyeComponent>(args.Entity, out var view) && view.Target is { } eye && HasComp<WGAiEyeComponent>(eye))
            _viewSubscriber.RemoveViewSubscriber(eye, args.Player);
    }

    private void OnEyeTerminating(Entity<WGAiEyeComponent> ent, ref EntityTerminatingEvent args)
    {
        // Whoever still looks through it, or their next state names an entity that is gone. It happens a few times a round.
        var viewers = AllEntityQuery<EyeComponent>();
        while (viewers.MoveNext(out var uid, out var view))
        {
            if (view.Target == ent.Owner)
                _eyes.SetTarget(uid, null, view);
        }
        // An eye the core replaced itself is already off it.
        if (TerminatingOrDeleted(ent.Comp.Core)
            || !TryComp<StationAiCoreComponent>(ent.Comp.Core, out var core)
            || core.RemoteEntity != ent.Owner)
            return;

        _stationAi.WGForgetEye((ent.Comp.Core, core));
        _lost.Add(ent.Comp.Core);
    }

    /// <summary>
    /// A client is told to delete an eye it hasn't been sent for some minutes, such as during a long camera feed. The
    /// eye comes back as a new entity there, and nothing else sends the client the relay that names it, so it stopped
    /// predicting the eye's movement.
    /// </summary>
    private void OnEyeViewed(Entity<WGAiEyeComponent> ent, ref ViewSubscriberAddedEvent args)
    {
        if (args.Subscriber.AttachedEntity is not { } ai
            || !TryComp<RelayInputMoverComponent>(ai, out var relay)
            || relay.RelayEntity != ent.Owner)
            return;

        Dirty(ai, relay);
        if (TryComp<StationAiCoreComponent>(ent.Comp.Core, out var core))
            Dirty(ent.Comp.Core, core);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_lost.Count == 0)
            return;

        var lost = _lost.ToArray();
        _lost.Clear();
        foreach (var uid in lost)
        {
            // A core without power has no eye; it gets one when the power is back.
            if (TerminatingOrDeleted(uid)
                || !TryComp<StationAiCoreComponent>(uid, out var core)
                || this.IsPowered(uid, EntityManager) && !_stationAi.WGRestoreEye((uid, core)))
                continue;

            // A feed that was up ends with the old eye, whether or not a new one has taken the view.
            if (_stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(uid, core), out var ai))
                RemComp<RatOverwatchWatchingComponent>(ai);
        }
    }
}
