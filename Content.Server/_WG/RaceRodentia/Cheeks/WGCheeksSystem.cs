using System.Linq;
using Content.Server._NF.CryoSleep;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Damage.Components;
using Content.Server.Speech.Components;
using Content.Shared._WG.RaceRodentia.Cheeks;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Temperature;
using Content.Shared.Weapons.Melee;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server._WG.RaceRodentia.Cheeks;

/// <summary>
/// Cheek pouches: a small storage inside the body. Full ones show, make speech a mumble and leave no room to eat. A
/// search through the strip window empties them, and so does anything that would take the body's owner off their feet or
/// away.
/// </summary>
public sealed partial class WGCheeksSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGRodentiaBodySystem _body = default!;

    /// <summary>How far away someone can stand while going through the cheeks: as far as the strip window reaches.</summary>
    private const float SearchRange = 2f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCheeksComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGCheeksComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGCheeksComponent, WGCheeksActionEvent>(OnAction);
        SubscribeLocalEvent<WGCheeksComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCheeksComponent, IngestionAttemptEvent>(OnIngest);

        SubscribeLocalEvent<WGCheeksComponent, WGCheeksSearchMessage>(OnSearchMessage);
        SubscribeLocalEvent<WGCheeksComponent, WGCheeksSearchDoAfterEvent>(OnSearched);

        SubscribeLocalEvent<WGCheeksComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<WGCheeksComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<WGCheeksComponent, DisarmedEvent>(OnDisarmed);
        SubscribeLocalEvent<WGCheeksComponent, CuffedStateChangeEvent>(OnCuffed);
        SubscribeLocalEvent<WGCheeksComponent, EntGotInsertedIntoContainerMessage>(OnPutAway);
        SubscribeLocalEvent<WGCheeksComponent, CryosleepBeforeMindRemovedEvent>(OnCryo);
        SubscribeLocalEvent<WGCheeksComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGCheeksComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGCheeksComponent, EntityTerminatingEvent>(OnTerminating);

        SubscribeLocalEvent<WGCheekPouchComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGCheekPouchComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGCheekPouchComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnMapInit(Entity<WGCheeksComponent> ent, ref MapInitEvent args)
    {
        _containers.EnsureContainer<ContainerSlot>(ent, WGCheeksComponent.ContainerId);
        if (TrySpawnInContainer(ent.Comp.PouchPrototype, ent, WGCheeksComponent.ContainerId, out var pouch))
        {
            ent.Comp.Pouch = pouch;
            if (TryComp<WGCheekPouchComponent>(pouch, out var comp))
                comp.Body = ent;
        }

        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGCheeksComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        Spill(ent);
        QueueDel(ent.Comp.Pouch);
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    #region Stuffing them

    private void OnAction(Entity<WGCheeksComponent> ent, ref WGCheeksActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryOpen(ent);
    }

    /// <summary>Opens the cheeks for their owner, or closes them again.</summary>
    public bool TryOpen(Entity<WGCheeksComponent> ent)
    {
        if (ent.Comp.Pouch is not { } pouch || !TryComp<StorageComponent>(pouch, out var storage))
            return false;

        if (_ui.IsUiOpen(pouch, StorageComponent.StorageUiKey.Key, ent.Owner))
        {
            _ui.CloseUi(pouch, StorageComponent.StorageUiKey.Key, ent.Owner);
            return true;
        }

        if (!_body.CanAct(ent, mouth: true))
            return false;

        // Flat under a table there are no hands free for it.
        if (!_blocker.CanInteract(ent, pouch))
        {
            _popup.PopupEntity(Loc.GetString("wg-rodentia-refuse-hands"), ent, ent);
            return false;
        }

        _storage.OpenStorageUI(pouch, ent, storage, false);
        return true;
    }

    /// <summary>The last word on what goes in, whichever way it comes. The storage has checked its size.</summary>
    private void OnInsertAttempt(Entity<WGCheekPouchComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Cancelled || args.Container.ID != StorageComponent.ContainerId)
            return;

        if (!_body.CanAct(ent.Comp.Body, mouth: true))
        {
            args.Cancel();
            return;
        }

        if (CanHold(ent, args.EntityUid))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-rodentia-cheeks-refuse", ("item", args.EntityUid)), ent.Comp.Body, ent.Comp.Body);
    }

    /// <summary>
    /// Whether cheeks take a thing: blunt, cold, switched off, nobody, and nothing on the list. What is inside it counts
    /// too.
    /// </summary>
    public bool CanHold(Entity<WGCheekPouchComponent> ent, EntityUid item)
    {
        // Anything that could hold a mind is left out, played or not, so that nobody learns which it is.
        if (_whitelist.IsBlacklistPass(ent.Comp.Blacklist, item) || HasComp<MobStateComponent>(item) || HasComp<MindContainerComponent>(item))
            return false;

        var swung = CompOrNull<MeleeWeaponComponent>(item)?.Damage;
        var thrown = CompOrNull<DamageOtherOnHitComponent>(item)?.Damage;
        if (swung != null && swung.GetTotal() > ent.Comp.MaxDamage || thrown != null && thrown.GetTotal() > ent.Comp.MaxDamage
            || TryComp<ItemToggleComponent>(item, out var toggle) && toggle.Activated)
            return false;

        var hot = new IsHotEvent();
        RaiseLocalEvent(item, hot);
        if (hot.IsHot)
            return false;

        var children = Transform(item).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!CanHold(ent, child))
                return false;
        }

        return true;
    }

    private void OnInserted(Entity<WGCheekPouchComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        Refresh(ent.Comp.Body);
    }

    private void OnRemoved(Entity<WGCheekPouchComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        Refresh(ent.Comp.Body);
    }

    /// <summary>Starts or ends the mumble as the cheeks fill or empty.</summary>
    private void Refresh(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<WGCheeksComponent>(uid, out var cheeks))
            return;

        var full = Contents((uid, cheeks))?.ContainedEntities.Count > 0;
        if (full == cheeks.Full)
            return;

        cheeks.Full = full;
        if (full)
        {
            cheeks.Mumbles = !HasComp<MumbleAccentComponent>(uid);
            if (cheeks.Mumbles)
                EnsureComp<MumbleAccentComponent>(uid);
        }
        else if (cheeks.Mumbles)
        {
            RemComp<MumbleAccentComponent>(uid);
        }
    }

    /// <summary>What is in the cheeks.</summary>
    public BaseContainer? Contents(Entity<WGCheeksComponent> ent)
    {
        return TryComp<StorageComponent>(ent.Comp.Pouch, out var storage) ? storage.Container : null;
    }

    private void OnExamined(Entity<WGCheeksComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Full && args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-rodentia-cheeks-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    private void OnIngest(Entity<WGCheeksComponent> ent, ref IngestionAttemptEvent args)
    {
        if (args.Cancelled || !ent.Comp.Full)
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-rodentia-cheeks-full"), ent, ent);
    }

    #endregion

    #region Being searched

    private void OnSearchMessage(Entity<WGCheeksComponent> ent, ref WGCheeksSearchMessage args)
    {
        StartSearch(ent, args.Actor);
    }

    /// <summary>Has someone feel through these cheeks. It takes as long whether there is anything in them or not.</summary>
    public bool StartSearch(Entity<WGCheeksComponent> ent, EntityUid user)
    {
        if (user == ent.Owner || !_blocker.CanInteract(user, ent) || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user,
                ent.Comp.SearchDelay, new WGCheeksSearchDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                DistanceThreshold = SearchRange,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-rodentia-cheeks-search-start", ("user", Identity.Entity(user, EntityManager))), ent, ent,
            PopupType.Medium);
        return true;
    }

    private void OnSearched(Entity<WGCheeksComponent> ent, ref WGCheeksSearchDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var found = Contents(ent)?.ContainedEntities.Count ?? 0;
        _adminLog.Add(LogType.Stripping, LogImpact.Low,
            $"{ToPrettyString(args.User):actor} searched the cheeks of {ToPrettyString(ent.Owner):target} and found {found} items");

        if (!Spill(ent))
            _popup.PopupEntity(Loc.GetString("wg-rodentia-cheeks-search-nothing", ("target", Identity.Entity(ent, EntityManager))), ent, args.User);
    }

    #endregion

    #region Spitting it out

    /// <summary>Everything comes out, at the body's feet or beside something else. Returns whether there was anything.</summary>
    public bool Spill(Entity<WGCheeksComponent> ent, EntityUid? beside = null, bool show = true)
    {
        if (Contents(ent) is not { } contents || contents.ContainedEntities.Count == 0)
            return false;

        var where = _transform.GetMoverCoordinates(beside ?? ent.Owner);
        foreach (var item in contents.ContainedEntities.ToArray())
        {
            _containers.Remove(item, contents, force: true, destination: where);
        }

        if (show)
        {
            _audio.PlayPvs(ent.Comp.SpitSound, ent);
            _popup.PopupEntity(Loc.GetString("wg-rodentia-cheeks-spill", ("user", Identity.Entity(ent, EntityManager))), ent);
        }

        return true;
    }

    private void OnHit(Entity<WGCheeksComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (args.Damage >= ent.Comp.HardBlow)
            Spill(ent);
    }

    private void OnDowned(Entity<WGCheeksComponent> ent, ref DownedEvent args)
    {
        Spill(ent);
    }

    private void OnDisarmed(Entity<WGCheeksComponent> ent, ref DisarmedEvent args)
    {
        Spill(ent);
    }

    private void OnCuffed(Entity<WGCheeksComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (TryComp<CuffableComponent>(ent, out var cuffs) && !cuffs.CanStillInteract)
            Spill(ent);
    }

    /// <summary>A locker, a bag, a cryopod, a mech or anything else the body is put into.</summary>
    private void OnPutAway(Entity<WGCheeksComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        Spill(ent, args.Container.Owner);
    }

    private void OnCryo(Entity<WGCheeksComponent> ent, ref CryosleepBeforeMindRemovedEvent args)
    {
        Spill(ent, args.Cryopod, show: false);
    }

    private void OnGibbed(Entity<WGCheeksComponent> ent, ref BeforeGibbedEvent args)
    {
        Spill(ent, show: false);
    }

    /// <summary>The old body is off the map by now, so everything goes to where the new one stands.</summary>
    private void OnPolymorphed(Entity<WGCheeksComponent> ent, ref PolymorphedEvent args)
    {
        Spill(ent, args.NewEntity, show: false);
    }

    /// <summary>The body alone is deleted. With its ship or its map, everything goes.</summary>
    private void OnTerminating(Entity<WGCheeksComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            Spill(ent, show: false);
    }

    #endregion
}
