using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;

namespace Content.Shared._WG.RaceOni.Horns;

/// <summary>What someone charging, or stuck in a wall by the horns, can't do. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGHornsRulesSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChargingComponent, ComponentStartup>(OnChargeStart);
        SubscribeLocalEvent<WGChargingComponent, ComponentShutdown>(OnChargeEnd);
        SubscribeLocalEvent<WGChargingComponent, UpdateCanMoveEvent>(OnChargeMove);
        SubscribeLocalEvent<WGChargingComponent, ChangeDirectionAttemptEvent>(OnChargeTurn);
        SubscribeLocalEvent<WGChargingComponent, AttackAttemptEvent>(OnChargeAttack);
        SubscribeLocalEvent<WGHornsStuckComponent, ComponentStartup>(OnStuckStart);
        SubscribeLocalEvent<WGHornsStuckComponent, ComponentShutdown>(OnStuckEnd);
        SubscribeLocalEvent<WGHornsStuckComponent, UpdateCanMoveEvent>(OnStuckMove);
        SubscribeLocalEvent<WGHornsStuckComponent, ChangeDirectionAttemptEvent>(OnStuckTurn);
        SubscribeLocalEvent<WGHornsStuckComponent, AttackAttemptEvent>(OnStuckAttack);
    }

    private void OnChargeStart(Entity<WGChargingComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnChargeEnd(Entity<WGChargingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnChargeMove(Entity<WGChargingComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnChargeTurn(Entity<WGChargingComponent> ent, ref ChangeDirectionAttemptEvent args) => args.Cancel();

    /// <summary>Neither blows nor shots: a gun asks this too.</summary>
    private void OnChargeAttack(Entity<WGChargingComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnStuckStart(Entity<WGHornsStuckComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnStuckEnd(Entity<WGHornsStuckComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnStuckMove(Entity<WGHornsStuckComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnStuckTurn(Entity<WGHornsStuckComponent> ent, ref ChangeDirectionAttemptEvent args) => args.Cancel();

    private void OnStuckAttack(Entity<WGHornsStuckComponent> ent, ref AttackAttemptEvent args) => args.Cancel();
}
