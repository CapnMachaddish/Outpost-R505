using Content.Shared._WG.RaceReptilian;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceReptilian;

/// <summary>Hangs a shed skin on a wall and takes it down again, keeping its colour.</summary>
public sealed partial class WGHungSkinSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> Wall = "Wall";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHangableSkinComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGHangableSkinComponent, WGHangSkinDoAfterEvent>(OnHung);
        SubscribeLocalEvent<WGHungSkinComponent, InteractHandEvent>(OnTakeDown);
    }

    private void OnAfterInteract(Entity<WGHangableSkinComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !_tags.HasTag(wall, Wall))
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
            args.User,
            ent.Comp.HangTime,
            new WGHangSkinDoAfterEvent(),
            ent,
            wall,
            ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnHung(Entity<WGHangableSkinComponent> ent, ref WGHangSkinDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Args.Target is not { } wall || TerminatingOrDeleted(wall) ||
            TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        Swap(ent, SpawnAtPosition(ent.Comp.Hung, Transform(wall).Coordinates));
    }

    private void OnTakeDown(Entity<WGHungSkinComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        var item = SpawnAtPosition(ent.Comp.Item, Transform(args.User).Coordinates);
        Swap(ent, item);
        _hands.PickupOrDrop(args.User, item);
    }

    /// <summary>Replaces one form of the skin with the other in the same colour.</summary>
    private void Swap(EntityUid old, EntityUid replacement)
    {
        if (TryComp<WGSkinTintComponent>(old, out var from))
        {
            var to = EnsureComp<WGSkinTintComponent>(replacement);
            to.Color = from.Color;
            Dirty(replacement, to);
        }

        QueueDel(old);
    }
}
