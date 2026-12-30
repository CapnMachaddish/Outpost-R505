using Content.Shared.APC;
using Content.Shared.Atmos.Monitor.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Hands;
using Content.Shared.Holopad;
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
    [Dependency] private SharedUserInterfaceSystem _windows = default!;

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
        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnWindowMessage);
    }

    /// <summary>
    /// Whether a plugged-in body may click this: doors, holopads, air alarms and APCs, and no other machine. Air alarms and APCs are
    /// told by their windows, which the client knows too: a client that allows more opens a window that the server shuts at once.
    /// </summary>
    protected bool MayTouch(EntityUid target)
    {
        return (HasComp<DoorComponent>(target)
                || HasComp<HolopadComponent>(target) && !HasComp<StationAiCoreComponent>(target)
                || _windows.HasUi(target, SharedAirAlarmInterfaceKey.Key)
                || _windows.HasUi(target, ApcUiKey.Key))
               && !(TryComp<StationAiWhitelistComponent>(target, out var wire) && !wire.Enabled);
    }

    /// <summary>
    /// The windows it opens are a holopad's, an air alarm's, which checks its card itself, and an APC's, which it can only read. Opening
    /// a window is a message too, so an APC takes that one for its power window and no other. Closing one is never asked about.
    /// </summary>
    private void OnWindowMessage(ref BoundUserInterfaceMessageAttempt args)
    {
        if (!HasComp<WGHelmLinkComponent>(args.Actor))
            return;

        var allowed = MayTouch(args.Target);
        if (HasComp<HolopadComponent>(args.Target))
            allowed &= args.UiKey is HolopadUiKey.InteractionWindow;
        else if (_windows.HasUi(args.Target, ApcUiKey.Key))
            allowed &= args.Message is OpenBoundInterfaceMessage && args.UiKey is ApcUiKey;

        if (!allowed)
            args.Cancel();
    }

    private void OnInteractionAttempt(Entity<WGHelmLinkComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is not { } target || !MayTouch(target))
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
