using Content.Shared._WG.AdminObserver;
using Content.Shared.Movement.Events;
using Robust.Shared.Player;

namespace Content.Server._WG.AdminObserver;

/// <summary>
/// The rest key on a manifested avatar that has a rest pose: it lies down and gets up again, and gets up when its
/// admin moves. Only what is drawn changes.
/// </summary>
public sealed partial class WGAvatarRestSystem : SharedWGAvatarRestSystem
{
    [Dependency] private WGAdminObserverStore _store = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAvatarToggleRestEvent>((_, args) => TryToggle(args.SenderSession));
        SubscribeLocalEvent<WGManifestedComponent, MoveInputEvent>(OnMoveInput);
    }

    /// <summary>Lies an admin's manifested avatar down, or gets it up. False when it has no rest pose.</summary>
    public bool TryToggle(ICommonSession player)
    {
        if (!_store.IsAllowed(player)
            || player.AttachedEntity is not { } uid
            || !TryComp<WGManifestedComponent>(uid, out var manifested)
            || !TryGetRest(manifested, out _))
        {
            return false;
        }

        SetResting((uid, manifested), !manifested.Resting);
        return true;
    }

    private void OnMoveInput(Entity<WGManifestedComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement)
            SetResting(ent, false);
    }

    private void SetResting(Entity<WGManifestedComponent> ent, bool resting)
    {
        if (ent.Comp.Resting == resting)
            return;

        ent.Comp.Resting = resting;
        Dirty(ent);
    }
}
