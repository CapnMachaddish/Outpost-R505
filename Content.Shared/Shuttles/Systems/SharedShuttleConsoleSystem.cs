using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Serialization;
using Robust.Shared.Timing; // WOLFGATE(Cyborgs)

namespace Content.Shared.Shuttles.Systems
{
    public abstract partial class SharedShuttleConsoleSystem : EntitySystem
    {
        [Dependency] protected ActionBlockerSystem ActionBlockerSystem = default!;
        [Dependency] private SharedMoverController _mover = default!;
        [Dependency] private IGameTiming _wgTiming = default!; // WOLFGATE(Cyborgs)

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<PilotComponent, UpdateCanMoveEvent>(HandleMovementBlock);
            SubscribeLocalEvent<PilotComponent, ComponentStartup>(OnStartup);
            SubscribeLocalEvent<PilotComponent, ComponentShutdown>(HandlePilotShutdown);
        }

        [Serializable, NetSerializable]
        protected sealed class PilotComponentState(NetEntity? uid) : ComponentState
        {
            public NetEntity? Console { get; } = uid;
        }

        protected virtual void HandlePilotShutdown(EntityUid uid, PilotComponent component, ref ComponentShutdown args) // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
        {
            ActionBlockerSystem.UpdateCanMove(uid);

            if (TryComp<InputMoverComponent>(uid, out var inputMover))
            {
                inputMover.CanMove = true;
                Dirty(uid, inputMover);
            }

            // WOLFGATE(Cyborgs) START: the state that ends the piloting on a client also takes the pause off and sends the relay
            // A pilot that is being deleted, such as an AI at the helm, can take no relay either.
            if (_wgTiming.ApplyingState || TerminatingOrDeleted(uid))
                return;
            // WOLFGATE END

            if (!TryComp<PausedPilotingRelayComponent>(uid, out var pausedRelay))
                return;

            // WOLFGATE(Cyborgs) START: a relay set during the piloting, such as to an AI's new eye, replaces the paused one
            // if (pausedRelay.RelayTarget.IsValid() && Exists(pausedRelay.RelayTarget))
            //     _mover.SetRelay(uid, pausedRelay.RelayTarget);
            // else
            //     RemComp<RelayInputMoverComponent>(uid);
            if (!HasComp<RelayInputMoverComponent>(uid) && !TerminatingOrDeleted(pausedRelay.RelayTarget))
                _mover.SetRelay(uid, pausedRelay.RelayTarget);
            // WOLFGATE END

            RemComp<PausedPilotingRelayComponent>(uid);
        }

        private void OnStartup(EntityUid uid, PilotComponent component, ComponentStartup args)
        {
            ActionBlockerSystem.UpdateCanMove(uid);

            if (TryComp<InputMoverComponent>(uid, out var inputMover))
            {
                inputMover.CanMove = false;
                Dirty(uid, inputMover);
            }

            if (!TryComp<RelayInputMoverComponent>(uid, out var relayCompToPause))
                return;

            var pausedRelay = EnsureComp<PausedPilotingRelayComponent>(uid);
            pausedRelay.RelayTarget = relayCompToPause.RelayEntity;
            Dirty(uid, pausedRelay);

            RemComp<RelayInputMoverComponent>(uid);
        }

        private void HandleMovementBlock(EntityUid uid, PilotComponent component, UpdateCanMoveEvent args)
        {
            if (component.LifeStage > ComponentLifeStage.Running)
                return;
            if (component.Console == null)
                return;

            args.Cancel();
        }
    }
}
