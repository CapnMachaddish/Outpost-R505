using System.Linq;
using Content.Server._Common.Consent;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Augments;
using Content.Shared._Common.Consent;
using Content.Shared._NF.Bank.Components;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._WG.Augments;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Access.Components;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Body.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Keeps what is a player's own out of the hands of someone who plays their character. Most of the game reads the account of whoever
/// is attached to a body, so a borrower would pay their own bank and fill their own boxes with the owner's things. The account goes off the
/// body, consoles and papers that act for a person stay shut, nothing is saved, and the body consents to what both players do.
/// </summary>
public sealed partial class WGBorrowedBodySystem : EntitySystem
{
    [Dependency] private ConsentSystem _consent = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IServerConsentManager _consents = default!;
    [Dependency] private SharedBodySystem _bodies = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBorrowedBodyComponent, UserOpenActivatableUIAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<WGBorrowedBodyComponent, ContainerGettingInsertedAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGBorrowedBodyComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<WGBorrowedBodyComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGBorrowedBodyComponent, PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<WGBorrowedBodyComponent, IsUnequippingAttemptEvent>(OnUnequipping);
        SubscribeLocalEvent<WGBorrowedBodyComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGBorrowedBodyComponent, WGOperationAttemptEvent>(OnOperation);
        SubscribeLocalEvent<IdCardComponent, ItemSlotEjectAttemptEvent>(OnEjectCard);
        _consents.OnConsentUpdated += OnConsentUpdated;
        _players.PlayerStatusChanged += OnPlayerStatus;
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _consents.OnConsentUpdated -= OnConsentUpdated;
        _players.PlayerStatusChanged -= OnPlayerStatus;
    }

    /// <summary>Whether a body is this player's character, though someone else plays it.</summary>
    public bool BelongsTo(EntityUid body, NetUserId user)
    {
        return TryComp<WGBorrowedBodyComponent>(body, out var borrowed) && borrowed.OwnerUser == user.ToString();
    }

    /// <summary>Marks a body as played by someone else than its owner. The first owner stays the owner.</summary>
    public void Lend(EntityUid body, NetUserId owner)
    {
        _ui.CloseUserUis(body);
        if (HasComp<WGBorrowedBodyComponent>(body))
            return;

        var borrowed = EnsureComp<WGBorrowedBodyComponent>(body);
        borrowed.OwnerUser = owner.ToString();
        borrowed.HadBank = RemComp<BankAccountComponent>(body);
    }

    /// <summary>The body is its owner's again. Call it once they are attached: the account reads its balance from them.</summary>
    public void GiveBack(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<WGBorrowedBodyComponent>(body, out var borrowed))
            return;

        _ui.CloseUserUis(body);
        var hadBank = borrowed.HadBank;
        RemComp<WGBorrowedBodyComponent>(body);
        if (hadBank)
            EnsureComp<BankAccountComponent>(body);
    }

    /// <summary>The player whose character a body is, if it has ever been handed to another.</summary>
    public NetUserId? OwnerOf(EntityUid body)
    {
        if (TryComp<WGBorrowedBodyComponent>(body, out var borrowed) && Guid.TryParse(borrowed.OwnerUser, out var owner))
            return new NetUserId(owner);

        return CompOrNull<WGCouncilComponent>(body)?.OwnerUser;
    }

    /// <summary>Works out again what the body consents to, after another player has come to it.</summary>
    public void RefreshConsent(EntityUid body)
    {
        if (TerminatingOrDeleted(body))
            return;

        var settings = _mind.TryGetMind(body, out _, out var mind) && mind.UserId is { } user ? _consents.GetPlayerConsentSettings(user) : new PlayerConsentSettings();
        _consent.WgRefresh(body, settings);
    }

    /// <summary>One of the players of a body has changed what they consent to, left or come back, wherever they are attached.</summary>
    private void RefreshFor(NetUserId user)
    {
        var bodies = new HashSet<EntityUid>();
        var councils = AllEntityQuery<WGCouncilComponent>();
        while (councils.MoveNext(out var uid, out var council))
        {
            if (council.OwnerUser != null)
                bodies.Add(uid);
        }

        var clones = AllEntityQuery<WGBorrowedBodyComponent>();
        while (clones.MoveNext(out var uid, out _))
        {
            bodies.Add(uid);
        }

        foreach (var body in bodies)
        {
            if (PlayersOf(body).Contains(user))
                RefreshConsent(body);
        }
    }

    /// <summary>Everyone a body answers to: whose character it is, whose mind it has, and who is in it now.</summary>
    private HashSet<NetUserId> PlayersOf(EntityUid body)
    {
        var users = new HashSet<NetUserId>();
        if (OwnerOf(body) is { } owner)
            users.Add(owner);
        if (_mind.TryGetMind(body, out _, out var mind) && mind.UserId is { } minded)
            users.Add(minded);
        if (TryComp<ActorComponent>(body, out var actor))
            users.Add(actor.PlayerSession.UserId);
        return users;
    }

    /// <summary>
    /// What a body consents to while more than one player has a part in it: what all of them do. It doesn't matter whether its owner's things
    /// are shut: an owner who borrows their own body back is still in someone else's hands. A player who isn't here consents to
    /// nothing, and neither does a borrowed body that nobody is in. Any other body has the settings it was given.
    /// </summary>
    public PlayerConsentSettings Strictest(EntityUid body, PlayerConsentSettings settings)
    {
        var users = PlayersOf(body);
        var borrowed = HasComp<WGBorrowedBodyComponent>(body);
        if (!borrowed && (OwnerOf(body) == null || users.Count < 2))
            return settings;

        var here = !borrowed || HasComp<ActorComponent>(body);
        here &= users.All(user => _players.TryGetSessionById(user, out var session) && session.Status != SessionStatus.Disconnected);
        var strict = new PlayerConsentSettings { Freetext = settings.Freetext };
        foreach (var toggle in _prototypes.EnumeratePrototypes<ConsentTogglePrototype>())
        {
            // Every toggle allows something, so one no is a no, and it is written down: a toggle left out takes its default.
            var id = new ProtoId<ConsentTogglePrototype>(toggle.ID);
            var on = here && users.All(user => _consents.GetPlayerConsentSettings(user).Toggles.GetValueOrDefault(id, toggle.DefaultState) == "on");
            strict.Toggles[id] = on ? "on" : "off";
        }

        return strict;
    }

    private void OnConsentUpdated(ICommonSession session, PlayerConsentSettings settings)
    {
        RefreshFor(session.UserId);
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus is SessionStatus.Disconnected or SessionStatus.InGame)
            RefreshFor(args.Session.UserId);
    }

    private void OnPlayerAttached(Entity<WGBorrowedBodyComponent> ent, ref PlayerAttachedEvent args)
    {
        RefreshConsent(ent);
    }

    /// <summary>A mind that leaves a body does so before its player does, and until then the body looks played.</summary>
    private void OnPlayerDetached(Entity<WGBorrowedBodyComponent> ent, ref PlayerDetachedEvent args)
    {
        RefreshConsent(ent);
    }

    /// <summary>Its own player has come to a body that carries the mark, such as a clone or a reformed one: everything is theirs again.</summary>
    private void OnMindAdded(Entity<WGBorrowedBodyComponent> ent, ref MindAddedMessage args)
    {
        if (args.Mind.Comp.UserId is not { } user || !BelongsTo(ent, user))
            return;

        GiveBack(ent);
        RefreshConsent(ent);
    }

    #region What stays on the body

    /// <summary>Whether a thing stands for its owner: an ID card, a PDA, a deposit box.</summary>
    public bool IsPersonal(EntityUid item)
    {
        return HasComp<IdCardComponent>(item) || HasComp<PdaComponent>(item) || HasComp<SafetyDepositBoxComponent>(item);
    }

    /// <summary>Whether a thing is one of those, or a bag with one in it.</summary>
    public bool Carries(EntityUid item)
    {
        return IsPersonal(item) || TryComp<ContainerManagerComponent>(item, out var containers)
            && containers.Containers.Values.Any(container => container.ContainedEntities.Any(Carries));
    }

    /// <summary>Only for whoever plays the body. Others strip it as they would any.</summary>
    private void OnUnequipping(Entity<WGBorrowedBodyComponent> ent, ref IsUnequippingAttemptEvent args)
    {
        if (args.UnEquipTarget != ent.Owner || args.Unequipee != ent.Owner)
            return;

        // What hangs on a jumpsuit comes off with it.
        var slot = args.Slot;
        var refused = Carries(args.Equipment) || _inventory.TryGetSlots(ent, out var slots)
            && slots.Any(other => other.DependsOn == slot && _inventory.TryGetSlotEntity(ent, other.Name, out var worn) && Carries(worn.Value));
        if (!refused)
            return;

        args.Reason = "wg-diona-borrowed-refuse-item";
        args.Cancel();
    }

    private void OnPickup(Entity<WGBorrowedBodyComponent> ent, ref PickupAttemptEvent args)
    {
        if (!Carries(args.Item))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-item"), ent, ent);
    }

    /// <summary>The card doesn't come out of the PDA either.</summary>
    private void OnEjectCard(Entity<IdCardComponent> ent, ref ItemSlotEjectAttemptEvent args)
    {
        if (args.User is not { } user || !HasComp<WGBorrowedBodyComponent>(user))
            return;

        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-item"), user, user);
    }

    /// <summary>Nobody has augments its owner paid for cut out of the body while someone else answers for it.</summary>
    private void OnOperation(Entity<WGBorrowedBodyComponent> ent, ref WGOperationAttemptEvent args)
    {
        if (args.Step is { } step && !HasComp<SurgeryRemovePartStepComponent>(step) && !HasComp<SurgeryRemoveOrganStepComponent>(step)
            && !HasComp<WGAugmentExtractStepComponent>(step))
            return;

        if (HasComp<WGAugmentPaidComponent>(args.Part) || _bodies.GetBodyPartChildren(args.Part).Any(part =>
                HasComp<WGAugmentPaidComponent>(part.Id) || _bodies.GetPartOrgans(part.Id, part.Component).Any(organ => HasComp<WGAugmentPaidComponent>(organ.Id))))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("wg-diona-refuse-operation"), ent, args.User);
        }
    }

    #endregion

    private void OnOpenAttempt(Entity<WGBorrowedBodyComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (args.Cancelled || !TryComp<WGCouncilComponent>(ent, out var council) || council.Personal == null
            || _whitelist.IsWhitelistFail(council.Personal, args.Target))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-console"), ent, ent);
    }

    /// <summary>Whether something puts people away in cryosleep.</summary>
    public bool IsCryo(EntityUid uid)
    {
        return HasComp<CryoSleepComponent>(uid) || HasComp<CryostorageComponent>(uid);
    }

    /// <summary>Cryosleep takes a character out of the round, which is for its own player to decide.</summary>
    private void OnInsertAttempt(Entity<WGBorrowedBodyComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!IsCryo(args.Container.Owner))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-cryo"), ent, ent);
    }
}
