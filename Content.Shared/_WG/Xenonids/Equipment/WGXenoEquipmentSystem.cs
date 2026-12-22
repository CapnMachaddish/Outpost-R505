using Content.Shared.Strip.Components;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Xenonids.Equipment;

/// <summary>
/// Keeps xenonids off everything people built except what <see cref="WGXenoEquipmentComponent"/> lists. Clicks, verbs and
/// dragging something onto a machine ask through <c>SharedInteractionSystem.WgMayUse</c>, and windows are checked here.
/// </summary>
public sealed partial class WGXenoEquipmentSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private XenoSystem _xeno = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGXenoEquipmentComponent, WGEquipmentUseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<WGXenoEquipmentComponent, UserOpenActivatableUIAttemptEvent>(OnOpenWindow);
        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnWindowMessage);
    }

    /// <summary>Whether a xenonid may work the controls of something: only its own and the hive's.</summary>
    public bool CanOperate(Entity<WGXenoEquipmentComponent> xeno, EntityUid target)
    {
        return target == xeno.Owner || _whitelist.IsValid(xeno.Comp.Hive, target);
    }

    /// <summary>Whether a xenonid may lay hands on something.</summary>
    public bool CanHandle(Entity<WGXenoEquipmentComponent> xeno, EntityUid target)
    {
        return CanOperate(xeno, target)
            || _whitelist.IsValid(xeno.Comp.Handled, target)
            || xeno.Comp.Furniture is { } furniture && _whitelist.CheckBoth(target, xeno.Comp.Machines, furniture)
            // It pats out anything that burns, and can work its way out of whatever it is in.
            || _xeno.IsOnFire(target)
            || _containers.TryGetContainingContainer((xeno.Owner, null, null), out var container) && container.Owner == target;
    }

    private void OnUseAttempt(Entity<WGXenoEquipmentComponent> xeno, ref WGEquipmentUseAttemptEvent args)
    {
        if (!(args.Operate ? CanOperate(xeno, args.Target) : CanHandle(xeno, args.Target)))
            args.Cancelled = true;
    }

    private void OnOpenWindow(Entity<WGXenoEquipmentComponent> xeno, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (!CanOperate(xeno, args.Target))
            args.Cancel();
    }

    /// <summary>Also covers windows a click opens without an <c>ActivatableUI</c>, such as an air alarm's.</summary>
    private void OnWindowMessage(ref BoundUserInterfaceMessageAttempt args)
    {
        if (!TryComp(args.Actor, out WGXenoEquipmentComponent? comp) || CanOperate((args.Actor, comp), args.Target))
            return;

        // Taking gear off a host is handling the host.
        if (args.UiKey is StrippingUiKey && CanHandle((args.Actor, comp), args.Target))
            return;

        args.Cancel();
    }
}
