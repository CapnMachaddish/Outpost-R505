using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Photography;
using Content.Server._WG.PlayerAsk;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.Chronicle;

/// <summary>
/// Gives a Skrell the book they have kept over the rounds. Its pages are read from the database when they arrive and
/// written there as they are added, never waited on by the game thread. They belong to the saved character: a guest
/// has no book, and one that is lost comes back next round.
/// </summary>
public sealed partial class WGChronicleSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly EntProtoId Book = "WGSkrellChronicle";

    /// <summary>Each character's pages this round, by profile.</summary>
    private readonly Dictionary<int, WGChronicle> _chronicles = new();

    /// <summary>Pages staff removed this round, which a load that began before may still bring.</summary>
    private readonly HashSet<int> _removed = new();

    /// <summary>Whether a keeper has said anything since this was last cleared.</summary>
    private bool _spoke;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _chronicles.Clear();
            _removed.Clear();
        });
        SubscribeLocalEvent<WGChronicleKeeperComponent, EntitySpokeEvent>((_, _, _) => _spoke = true);
        SubscribeLocalEvent<WGChronicleComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGChronicleKeeperComponent, WGAskAcceptedEvent>(OnSignAccepted);
        Subs.BuiEvents<WGChronicleComponent>(WGChronicleUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<WGChronicleReadyMessage>(OnReady);
            subs.Event<WGChronicleWriteMessage>(OnWrite);
            subs.Event<WGChronicleReadMessage>(OnReadAloud);
        });
    }

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        if (HasComp<WGChronicleKeeperComponent>(args.Mob))
            _ = GiveBook(args);
    }

    /// <summary>Loads the pages of the character that arrived and hands over the book. A guest's character has no saved profile.</summary>
    private async Task GiveBook(PlayerSpawnCompleteEvent args)
    {
        var user = args.Player.UserId;
        if (!_preferences.TryGetCachedPreferences(user, out var preferences)
            || !PhotoAlbumSystem.TryFindSlot(preferences, args.Profile, out var slot))
            return;

        try
        {
            var profiles = await _db.GetProfileIdsAsync(user.UserId);
            if (!profiles.TryGetValue(slot, out var profile))
                return;

            var pages = await _db.GetChronicleAsync(profile);
            if (!TerminatingOrDeleted(args.Mob))
                Give(args.Mob, user, profile, pages);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load the chronicle of {args.Player.Name}: {e}");
            TellFailure(user, args.Mob, "wg-chronicle-load-failed");
        }
    }

    /// <summary>
    /// Puts a character's book in their bag, unless it is already somewhere in the round. Pages already known this round
    /// are kept over the ones given.
    /// </summary>
    public EntityUid? Give(EntityUid mob, NetUserId user, int profile, List<WolfgateChronicleEntry> pages)
    {
        if (!_chronicles.ContainsKey(profile))
        {
            var today = pages.FirstOrDefault(page => page.RoundId == _ticker.RoundId);
            _chronicles[profile] = new WGChronicle(profile, user)
            {
                Pages = ToPages(pages),
                Today = today?.Id,
                Written = today != null,
            };
        }

        var keeper = EnsureComp<WGChronicleKeeperComponent>(mob);
        keeper.ProfileId = profile;
        if (FindBook(profile) is { } existing)
        {
            SetBook((mob, keeper), existing);
            return null;
        }

        var book = SpawnNextToOrDrop(Book, mob);
        EnsureComp<WGChronicleComponent>(book).ProfileId = profile;
        SetBook((mob, keeper), book);
        if (!_inventory.TryGetSlotEntity(mob, "back", out var back) || !_storage.Insert(back.Value, book, out _, playSound: false))
            _hands.PickupOrDrop(mob, book, checkActionBlocker: false, dropNear: true);

        return book;
    }

    /// <summary>This round's copy of a character's chronicle, or null for a blank book.</summary>
    public WGChronicle? GetChronicle(Entity<WGChronicleComponent?> book)
    {
        return Resolve(book, ref book.Comp, false) ? _chronicles.GetValueOrDefault(book.Comp.ProfileId) : null;
    }

    private void SetBook(Entity<WGChronicleKeeperComponent> keeper, EntityUid book)
    {
        keeper.Comp.Book = book;
        Dirty(keeper);
    }

    private EntityUid? FindBook(int profile)
    {
        var books = EntityQueryEnumerator<WGChronicleComponent>();
        while (books.MoveNext(out var uid, out var book))
        {
            if (book.ProfileId == profile && !TerminatingOrDeleted(uid))
                return uid;
        }

        return null;
    }

    /// <summary>Whether this body is the keeper of the book: the same player, as the same saved character.</summary>
    private bool IsKeeper(EntityUid uid, Entity<WGChronicleComponent> book, WGChronicle chronicle)
    {
        return TryComp<WGChronicleKeeperComponent>(uid, out var keeper)
               && TryComp<ActorComponent>(uid, out var actor)
               && actor.PlayerSession.UserId == chronicle.Keeper
               && keeper.ProfileId == book.Comp.ProfileId;
    }

    private void OnOpened(Entity<WGChronicleComponent> ent, ref BoundUIOpenedEvent args)
    {
        // A keeper in a new body has no mark for the client to show the writing part by.
        if (GetChronicle(ent.AsNullable()) is { } chronicle && IsKeeper(args.Actor, ent, chronicle)
            && TryComp<WGChronicleKeeperComponent>(args.Actor, out var keeper) && keeper.Book != ent.Owner)
            SetBook((args.Actor, keeper), ent);

        ent.Comp.Answered.Remove(args.Actor);
        _ui.ServerSendUiMessage(ent.Owner, WGChronicleUiKey.Key, MakePages(ent), args.Actor);
    }

    private void OnClosed(Entity<WGChronicleComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.Answered.Remove(args.Actor);
    }

    // Someone who comes back to a body gets a new window for a book that was open all the while, and it asks again.
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        var books = EntityQueryEnumerator<WGChronicleComponent>();
        while (books.MoveNext(out var book))
        {
            book.Answered.Remove(args.Entity);
        }
    }

    // The pages sent at the opening can arrive before a window that the server opened.
    private void OnReady(Entity<WGChronicleComponent> ent, ref WGChronicleReadyMessage args)
    {
        if (ent.Comp.Answered.Add(args.Actor))
            _ui.ServerSendUiMessage(ent.Owner, WGChronicleUiKey.Key, MakePages(ent), args.Actor);
    }

    private WGChroniclePagesMessage MakePages(Entity<WGChronicleComponent> book)
    {
        return GetChronicle(book.AsNullable()) is { } chronicle
            ? new WGChroniclePagesMessage(chronicle.Pages.ToList(), false, chronicle.Written, chronicle.Saving, chronicle.Refused)
            : new WGChroniclePagesMessage(new List<WGChroniclePage>(), true, false, false, false);
    }

    /// <summary>Shows a change to everyone who has the book open, and to nobody else.</summary>
    private void UpdateUi(Entity<WGChronicleComponent> book)
    {
        _ui.ServerSendUiMessage(book.Owner, WGChronicleUiKey.Key, MakePages(book));
    }

    /// <summary>Shows a change in the book, wherever it is now.</summary>
    private void Refresh(WGChronicle chronicle)
    {
        if (FindBook(chronicle.ProfileId) is { } book && TryComp<WGChronicleComponent>(book, out var comp))
            UpdateUi((book, comp));
    }

    /// <summary>Tells a player in chat, and over their body if it is still theirs, that the database let them down.</summary>
    private void TellFailure(NetUserId user, EntityUid body, LocId text)
    {
        if (!_players.TryGetSessionById(user, out var session) || session.Status == SessionStatus.Disconnected)
            return;

        var message = Loc.GetString(text);
        _chatManager.DispatchServerMessage(session, message, true);
        if (session.AttachedEntity == body && !TerminatingOrDeleted(body))
            _popup.PopupEntity(message, body, body, PopupType.MediumCaution);
    }

    private void Tell(EntityUid user, LocId text)
    {
        _popup.PopupEntity(Loc.GetString(text), user, user);
    }

    /// <summary>What the database gave, without the pages that were removed since.</summary>
    private List<WGChroniclePage> ToPages(List<WolfgateChronicleEntry> entries)
    {
        return entries.Where(entry => !_removed.Contains(entry.Id)).Select(ToPage).ToList();
    }

    private static WGChroniclePage ToPage(WolfgateChronicleEntry entry)
    {
        var names = entry.Signatures.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        return new WGChroniclePage(entry.Id, entry.RoundId, entry.Time, entry.Text, names);
    }
}
