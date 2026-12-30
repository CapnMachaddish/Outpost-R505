using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.ThrowMe;

/// <summary>What someone in the air can't do. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGOniFlightRulesSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniFlownComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGOniFlownComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<WGOniFlownComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGOniFlownComponent, ShotAttemptedEvent>(OnShot);
    }

    private void OnState(Entity<WGOniFlownComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnMove(Entity<WGOniFlownComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Flying && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(Entity<WGOniFlownComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp.Flying)
            args.Cancel();
    }

    /// <summary>Not in the air, and not for a moment after.</summary>
    private void OnShot(Entity<WGOniFlownComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Comp.Flying || _timing.CurTime < ent.Comp.DizzyUntil)
            args.Cancel();
    }
}
