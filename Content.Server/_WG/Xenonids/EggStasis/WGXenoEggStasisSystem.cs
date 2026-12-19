using Content.Server.PowerCell;
using Content.Shared._WG.Xenonids.Egg;
using Content.Shared._WG.Xenonids.EggStasis;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids.EggStasis;

/// <summary>Seals dormant eggs into stasis cases, keeps them asleep on cell power and hatches them when it fails.</summary>
public sealed partial class WGXenoEggStasisSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string CellSlot = "cell_slot";

    public override void Initialize()
    {
        SubscribeLocalEvent<WGXenoEggStasisCaseComponent, AfterInteractEvent>(OnCaseAfterInteract);
        SubscribeLocalEvent<WGXenoEggStasisCaseComponent, WGXenoEggSealDoAfterEvent>(OnSealDoAfter);
        SubscribeLocalEvent<WGXenoEggStasisComponent, MapInitEvent>(OnSealedMapInit);
        SubscribeLocalEvent<WGXenoEggStasisComponent, ExaminedEvent>(OnSealedExamined);
        SubscribeLocalEvent<WGXenoEggStasisComponent, GetVerbsEvent<AlternativeVerb>>(OnSealedVerbs);
    }

    private void OnCaseAfterInteract(Entity<WGXenoEggStasisCaseComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target
            || !TryComp<XenoEggComponent>(target, out var egg))
            return;

        args.Handled = true;
        if (egg.State != XenoEggState.Grown)
        {
            _popup.PopupEntity(Loc.GetString("wg-xeno-egg-stasis-not-dormant"), target, args.User);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.SealTime, new WGXenoEggSealDoAfterEvent(),
            ent, target, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        };
        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("wg-xeno-egg-stasis-sealing"), target, args.User);
    }

    private void OnSealDoAfter(Entity<WGXenoEggStasisCaseComponent> ent, ref WGXenoEggSealDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = Seal(ent, target, args.User) != null;
    }

    /// <summary>Seals a dormant egg into the case, which becomes a sealed case in the user's hand.</summary>
    public EntityUid? Seal(Entity<WGXenoEggStasisCaseComponent> ent, EntityUid egg, EntityUid user)
    {
        // Two seals finishing in one tick must not both take the egg or the case.
        if (!TryComp<XenoEggComponent>(egg, out var eggComp) || eggComp.State != XenoEggState.Grown
            || EntityManager.IsQueuedForDeletion(egg) || EntityManager.IsQueuedForDeletion(ent))
            return null;

        var parasite = eggComp.Spawn;
        var coords = _transform.GetMapCoordinates(user);
        QueueDel(egg);
        // Out of the hand now, so the sealed case can take its place.
        if (_container.TryGetContainingContainer(ent.Owner, out var holder))
            _container.Remove(ent.Owner, holder);
        QueueDel(ent);

        var sealedCase = Spawn(ent.Comp.Sealed, coords);
        Comp<WGXenoEggStasisComponent>(sealedCase).Parasite = parasite;
        _hands.PickupOrDrop(user, sealedCase);
        _popup.PopupEntity(Loc.GetString("wg-xeno-egg-stasis-sealed"), user, user);
        return sealedCase;
    }

    private void OnSealedMapInit(Entity<WGXenoEggStasisComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextDraw = _timing.CurTime + TimeSpan.FromSeconds(1);
    }

    private void OnSealedExamined(Entity<WGXenoEggStasisComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.HatchAt == null
            ? "wg-xeno-egg-stasis-examine-dormant"
            : "wg-xeno-egg-stasis-examine-failing"));
    }

    private void OnSealedVerbs(Entity<WGXenoEggStasisComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-xeno-egg-stasis-verb-break"),
            Act = () => Hatch(ent),
        });
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGXenoEggStasisComponent>();
        while (query.MoveNext(out var uid, out var stasis))
        {
            if (now < stasis.NextDraw)
                continue;

            stasis.NextDraw = now + TimeSpan.FromSeconds(1);
            if (_cell.TryUseCharge(uid, stasis.DrawRate))
            {
                if (stasis.HatchAt != null)
                {
                    stasis.HatchAt = null;
                    _popup.PopupEntity(Loc.GetString("wg-xeno-egg-stasis-restored"), uid);
                }

                continue;
            }

            if (stasis.HatchAt == null)
            {
                stasis.HatchAt = now + stasis.Grace;
                _popup.PopupEntity(Loc.GetString("wg-xeno-egg-stasis-failing"), uid, PopupType.LargeCaution);
            }
            else if (now >= stasis.HatchAt)
            {
                Hatch((uid, stasis));
            }
        }
    }

    /// <summary>Opens the case: the parasite comes out, the cell drops and an empty case is left.</summary>
    public void Hatch(Entity<WGXenoEggStasisComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        var coords = _transform.GetMapCoordinates(ent);
        if (_container.TryGetContainer(ent, CellSlot, out var cell))
            _container.EmptyContainer(cell, destination: _transform.ToCoordinates(coords));

        _popup.PopupCoordinates(Loc.GetString("wg-xeno-egg-stasis-hatched"), _transform.ToCoordinates(coords),
            PopupType.LargeCaution);
        Spawn(ent.Comp.Empty, coords);
        Spawn(ent.Comp.Parasite, coords);
        QueueDel(ent);
    }
}
