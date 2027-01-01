using Content.Shared._WG.RaceOni.HoldDoor;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Content.Shared.Interaction.Events;
using Content.Shared.Pulling.Events;

namespace Content.Shared._WG.RaceOni;

/// <summary>Keeps someone with a crate on their shoulder or a door on their back from punching, shoving or grabbing anyone.</summary>
public sealed partial class WGBothHandsSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderingComponent, AttackAttemptEvent>(OnCarrierAttack);
        SubscribeLocalEvent<WGShoulderingComponent, StartPullAttemptEvent>(OnCarrierPull);
        SubscribeLocalEvent<WGHoldingDoorComponent, AttackAttemptEvent>(OnHolderAttack);
        SubscribeLocalEvent<WGHoldingDoorComponent, StartPullAttemptEvent>(OnHolderPull);
    }

    private void OnCarrierAttack(Entity<WGShoulderingComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnCarrierPull(Entity<WGShoulderingComponent> ent, ref StartPullAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnHolderAttack(Entity<WGHoldingDoorComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnHolderPull(Entity<WGHoldingDoorComponent> ent, ref StartPullAttemptEvent args)
    {
        args.Cancel();
    }
}
