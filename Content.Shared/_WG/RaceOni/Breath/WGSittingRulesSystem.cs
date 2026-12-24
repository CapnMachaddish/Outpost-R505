using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;

namespace Content.Shared._WG.RaceOni.Breath;

/// <summary>What someone sitting still can't do. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGSittingRulesSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSittingStillComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGSittingStillComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<WGSittingStillComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGSittingStillComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGSittingStillComponent, DropAttemptEvent>(OnDrop);
        SubscribeLocalEvent<WGSittingStillComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGSittingStillComponent, StartPullAttemptEvent>(OnPull);
    }

    private void OnInteract(Entity<WGSittingStillComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnUse(Entity<WGSittingStillComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnAttack(Entity<WGSittingStillComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnPickup(Entity<WGSittingStillComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    private void OnDrop(Entity<WGSittingStillComponent> ent, ref DropAttemptEvent args) => args.Cancel();

    private void OnThrow(Entity<WGSittingStillComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    /// <summary>Raised on both ends of a pull. Someone else can still drag them off.</summary>
    private void OnPull(Entity<WGSittingStillComponent> ent, ref StartPullAttemptEvent args)
    {
        if (args.Puller == ent.Owner)
            args.Cancel();
    }
}
