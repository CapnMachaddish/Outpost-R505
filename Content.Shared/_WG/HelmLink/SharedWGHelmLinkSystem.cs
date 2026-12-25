using Content.Shared.Doors.Components;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Pulling.Events;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.HelmLink;

/// <summary>Keeps a plugged-in body from doing anything, except what it does as the ship. Runs on both sides.</summary>
public abstract partial class SharedWGHelmLinkSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHelmLinkComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, DropAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, StartPullAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, ShotAttemptedEvent>(OnShotAttempt);
    }

    /// <summary>
    /// Whether a plugged-in body may click this. The client only knows doors and what an AI could click; the server
    /// decides (its own list is shorter).
    /// </summary>
    protected virtual bool MayTouch(EntityUid pilot, EntityUid target)
    {
        return HasComp<DoorComponent>(target) || HasComp<StationAiWhitelistComponent>(target);
    }

    private void OnInteractionAttempt(Entity<WGHelmLinkComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is not { } target || !MayTouch(ent, target))
            args.Cancelled = true;
    }

    /// <summary>With nothing usable in hand, every click is one with an empty hand.</summary>
    private void OnAttempt(Entity<WGHelmLinkComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelmLinkComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelmLinkComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelmLinkComponent> ent, ref DropAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelmLinkComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelmLinkComponent> ent, ref StartPullAttemptEvent args) => args.Cancel();

    private void OnShotAttempt(Entity<WGHelmLinkComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }
}
