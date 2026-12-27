using Content.Server._NF.SectorServices;
using Content.Server._WG.Companies;
using Content.Server._WG.Traders;
using Content.Server.Silicons.Borgs;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.NanoChat;
using Content.Shared._WG.Traders;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.StationRecords;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Issues a crew cyborg its ID card, gives the card a crew record, the key ship doors, allow lists and crews
/// admit a card by, and stamps it with its player so traders take it.
/// </summary>
public sealed partial class WGBorgIdCardServerSystem : EntitySystem
{
    /// <summary>The job a cyborg's record is filed under.</summary>
    private static readonly ProtoId<JobPrototype> RecordJob = "Borg";

    /// <summary>The card a crew cyborg is issued.</summary>
    private static readonly EntProtoId IssuedCard = "WGBorgIdCard";

    [Dependency] private BorgSystem _borg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAccessSystem _access = default!;
    [Dependency] private DroppableBorgModuleSystem _modules = default!;
    [Dependency] private HandPlaceholderSystem _placeholder = default!;
    [Dependency] private IdCardOwnerSystem _idOwner = default!;
    [Dependency] private SectorServiceSystem _sectorService = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private StationRecordKeyStorageSystem _keyStorage = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private WGBorgIdCardSystem _cards = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgChassisComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGBorgIdCardComponent, GotEquippedHandEvent>(OnCardEquipped);
        SubscribeLocalEvent<DroppableBorgModuleComponent, EntGotInsertedIntoContainerMessage>(OnModuleInserted);
        // Before the company marks the spawned member's card.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete, before: new[] { typeof(WGCompanySystem) });
        // Before the borg system selects the module and puts its items in hand.
        SubscribeLocalEvent<DroppableBorgModuleComponent, BorgModuleInstalledEvent>(OnModuleInstalled, before: new[] { typeof(BorgSystem) });
    }

    private void OnPlayerAttached(Entity<BorgChassisComponent> ent, ref PlayerAttachedEvent args)
    {
        if (!_cards.TryGetCard(ent, out var card) || !TryClaim(ent, card))
            return;

        EnsureRecord(ent, card);
        // Overwritten: the card follows whoever runs the chassis now, such as after a brain swap.
        _idOwner.Stamp(card, ent, overwrite: true);
    }

    /// <summary>
    /// Issues a cyborg that spawned into a job its card in the chassis, since it has no gripper module to carry one
    /// until it picks a type. The card takes the job's access, so a faction cyborg can buy its faction's ships.
    /// </summary>
    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (!TryIssue(args.Mob, out var card))
            return;

        if (args.JobId != null && _proto.TryIndex<JobPrototype>(args.JobId, out var job))
            _access.SetAccessToJob(card, job, extended: false);

        EnsureRecord(args.Mob, card);
        _idOwner.Stamp(card, args.Mob);
    }

    /// <summary>
    /// Puts a blank card in the chassis of a cyborg that has none, for its gripper module to take over. It is filed once a
    /// player takes the cyborg.
    /// </summary>
    public bool TryIssue(EntityUid borg, out EntityUid card)
    {
        card = default;
        if (!HasComp<BorgChassisComponent>(borg) || _cards.TryGetCard(borg, out _))
            return false;

        _container.EnsureContainer<Container>(borg, WGBorgIdCardSystem.ContainerId);
        if (!TrySpawnInContainer(IssuedCard, borg, WGBorgIdCardSystem.ContainerId, out var issued))
            return false;

        card = issued.Value;
        return true;
    }

    /// <summary>
    /// Files the card a module brings to a cyborg that already has a player, as one built in robotics gets it. With the
    /// module first, <see cref="OnPlayerAttached"/> does.
    /// </summary>
    private void OnModuleInserted(Entity<DroppableBorgModuleComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        var borg = args.Container.Owner;
        if (!HasComp<ActorComponent>(borg) || !TryComp<BorgChassisComponent>(borg, out var chassis)
            || args.Container.ID != chassis.ModuleContainerId
            // A card issued at spawn is filed already, and takes the blank one's place once the module is installed.
            || _container.TryGetContainer(borg, WGBorgIdCardSystem.ContainerId, out var own) && own.ContainedEntities.Count > 0
            || !_container.TryGetContainer(ent, ent.Comp.ContainerId, out var stowed))
            return;

        foreach (var card in stowed.ContainedEntities)
        {
            if (!TryClaim(borg, card))
                continue;

            EnsureRecord(borg, card);
            _idOwner.Stamp(card, borg);
        }
    }

    /// <summary>
    /// Gives a cyborg a used card in place of its unused one, which is deleted. The new card takes over the crew record,
    /// so ships that let the cyborg in still do. False if the card is unused, or the cyborg's own card isn't.
    /// </summary>
    public bool TryTakeOver(EntityUid borg, EntityUid card)
    {
        if (!TryComp<BorgChassisComponent>(borg, out var chassis) || !HasComp<WGBorgIdCardComponent>(card) || !IsUsed(card)
            || !_cards.TryGetCard(borg, out var unused) || IsUsed(unused) || !IsOwnCard(borg, unused))
            return false;

        // Put away first, so both cards are swapped in a container and not in a hand.
        var selected = chassis.SelectedModule;
        _borg.UnselectModule(borg, chassis);
        var taken = _container.TryGetContainingContainer((unused, null, null), out var container);
        if (taken)
        {
            if (TryComp<StationRecordKeyStorageComponent>(unused, out var storage) && storage.Key is { } key)
            {
                _keyStorage.AssignKey(card, key);
                _idCard.TryChangeFullName(card, Name(borg));
            }

            ReplaceBlank(card, unused, container!);
            _idOwner.Stamp(card, borg, overwrite: true);
        }

        if (selected is { } module)
            _borg.SelectModule(borg, module, chassis);

        return taken;
    }

    /// <summary>
    /// Keeps a card in the chassis with everything on it, as one issued at spawn is kept, until a gripper module is
    /// installed and takes it. False if this is no cyborg card or the chassis has one already.
    /// </summary>
    public bool TryKeep(EntityUid borg, EntityUid card)
    {
        if (!HasComp<WGBorgIdCardComponent>(card))
            return false;

        var own = _container.EnsureContainer<Container>(borg, WGBorgIdCardSystem.ContainerId);
        if (own.ContainedEntities.Count > 0)
            return false;

        // It leaves the hand it was in for good.
        RemComp<HandPlaceholderRemoveableComponent>(card);
        if (!_container.Insert(card, own, force: true))
            return false;

        // Without a player yet, OnPlayerAttached does this.
        if (HasComp<ActorComponent>(borg))
        {
            EnsureRecord(borg, card);
            _idOwner.Stamp(card, borg, overwrite: true);
        }

        return true;
    }

    /// <summary>
    /// Whether a card is this cyborg's own: the one of its gripper module, also while it lies on a trader's counter, or one
    /// issued to it that is still kept in the chassis. Carrying another cyborg's card doesn't make it its own.
    /// </summary>
    public bool IsOwnCard(EntityUid borg, EntityUid card)
    {
        if (!TryComp<BorgChassisComponent>(borg, out var chassis) || !TryComp<WGBorgIdCardComponent>(card, out var comp))
            return false;

        if (Exists(comp.Module))
            return _container.TryGetContainingContainer((comp.Module.Value, null, null), out var fitted)
                && fitted.Owner == borg && fitted.ID == chassis.ModuleContainerId;

        return _container.TryGetContainingContainer((card, null, null), out var kept)
            && kept.Owner == borg && kept.ID == WGBorgIdCardSystem.ContainerId;
    }

    /// <summary>
    /// Whether a card a cyborg carries is its own, making it so if nobody else's module or name is on it and the cyborg has no
    /// other: its first card from an old save, a reissued one, or a blank after its own was destroyed.
    /// </summary>
    private bool TryClaim(EntityUid borg, EntityUid card)
    {
        if (!TryComp<WGBorgIdCardComponent>(card, out var comp))
            return false;

        if (IsOwnCard(borg, card))
            return true;

        // Another module's, or stamped to someone else. A save doesn't keep whom a card was stamped to.
        if (Exists(comp.Module)
            || TryComp<IdCardOwnerComponent>(card, out var owner) && owner.UserId != default && !_idOwner.IsOwnedBy(card, borg))
            return false;

        var cards = AllEntityQuery<WGBorgIdCardComponent>();
        while (cards.MoveNext(out var other, out _))
        {
            if (other != card && !TerminatingOrDeleted(other) && IsOwnCard(borg, other))
                return false;
        }

        if (CarryingModule(card) is not { } module)
            return false;

        comp.Module = module;
        return true;
    }

    /// <summary>The gripper module a card is stowed in, or whose hand holds it.</summary>
    private EntityUid? CarryingModule(EntityUid card)
    {
        if (_container.TryGetContainingContainer((card, null, null), out var container)
            && HasComp<DroppableBorgModuleComponent>(container.Owner))
            return container.Owner;

        return TryComp<HandPlaceholderRemoveableComponent>(card, out var removeable)
            ? CompOrNull<HandPlaceholderComponent>(removeable.Placeholder)?.Source
            : null;
    }

    /// <summary>Whether a cyborg card was never used: nobody's name, crew record, deed, access or messages are on it.</summary>
    public bool IsBlank(EntityUid card)
    {
        return HasComp<WGBorgIdCardComponent>(card) && !HasComp<IdCardOwnerComponent>(card) && !IsUsed(card)
            && CompOrNull<StationRecordKeyStorageComponent>(card)?.Key == null;
    }

    /// <summary>Whether a card is blank and the module it came with is gone, so that no cyborg misses it.</summary>
    public bool IsAbandonedBlank(EntityUid card)
    {
        return IsBlank(card) && !Exists(CompOrNull<WGBorgIdCardComponent>(card)?.Module);
    }

    /// <summary>Whether a card holds something its player would miss: a deed, access or messages.</summary>
    private bool IsUsed(EntityUid card)
    {
        return HasComp<ShuttleDeedComponent>(card)
            || TryComp<AccessComponent>(card, out var access) && access.Tags.Count > 0
            || TryComp<NanoChatCardComponent>(card, out var chat) && chat.Messages.Count > 0;
    }

    /// <summary>Puts a card in the hand of a stowed blank one.</summary>
    private void ReplaceBlank(EntityUid card, EntityUid blank, BaseContainer stowed)
    {
        // A card kept in the chassis has no hand yet.
        if (TryComp<HandPlaceholderRemoveableComponent>(blank, out var removeable))
        {
            _placeholder.SetPlaceholder(card, removeable.Placeholder);
            _placeholder.SetEnabled(card, false);
        }

        if (HasComp<DroppableBorgModuleComponent>(stowed.Owner))
            Comp<WGBorgIdCardComponent>(card).Module = stowed.Owner;

        _container.Insert(card, stowed, force: true);
        // Deleted now: selecting the module hands out one stowed item per hand.
        Del(blank);
    }

    /// <summary>A gripper module carries the card the chassis was already issued, in place of its own blank one.</summary>
    private void OnModuleInstalled(Entity<DroppableBorgModuleComponent> ent, ref BorgModuleInstalledEvent args)
    {
        if (!_container.TryGetContainer(args.ChassisEnt, WGBorgIdCardSystem.ContainerId, out var own) || own.ContainedEntities.Count == 0)
            return;

        // A module saved before it carried a card gets its blank one now, not when it is first selected.
        _modules.WgRefresh(ent, args.ChassisEnt);
        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out var stowed))
            return;

        var issued = own.ContainedEntities[0];
        foreach (var blank in stowed.ContainedEntities)
        {
            if (!HasComp<WGBorgIdCardComponent>(blank) || !HasComp<HandPlaceholderRemoveableComponent>(blank))
                continue;

            ReplaceBlank(issued, blank, stowed);
            return;
        }
    }

    // Covers a gripper module fitted after the player took the chassis.
    private void OnCardEquipped(Entity<WGBorgIdCardComponent> ent, ref GotEquippedHandEvent args)
    {
        // A card it only picked up stays as it is.
        if (!HasComp<BorgChassisComponent>(args.User) || !TryClaim(args.User, ent))
            return;

        EnsureRecord(args.User, ent);
        // Only a card nobody owns yet, so picking up another cyborg's card doesn't take it over.
        _idOwner.Stamp(ent, args.User);
    }

    /// <summary>
    /// Files the cyborg, or an AI under a job of its own, on the sector records service, as a crew spawn is, and keys a
    /// card that has no record yet to it.
    /// </summary>
    public void EnsureRecord(EntityUid borg, EntityUid card, ProtoId<JobPrototype>? recordJob = null)
    {
        if (!TryComp<StationRecordKeyStorageComponent>(card, out var storage) || storage.Key != null)
            return;

        var service = _sectorService.GetServiceEntity();
        if (!TryComp<StationRecordsComponent>(service, out var records) || !_proto.TryIndex(recordJob ?? RecordJob, out var job))
            return;

        var name = Name(borg);
        // Always a record of its own: one shared by name would let a namesake's card open the same doors.
        var key = _records.AddRecordEntry(service, new GeneralStationRecord
        {
            Name = name,
            JobTitle = job.LocalizedName,
            JobIcon = job.Icon,
            JobPrototype = job.ID,
            DisplayPriority = job.RealDisplayWeight,
        }, records);

        if (!key.IsValid())
            return;

        _keyStorage.AssignKey(card, key, storage);
        _idCard.TryChangeFullName(card, name);
    }
}
