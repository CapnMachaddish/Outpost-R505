using System.Linq;
using System.Threading.Tasks;
using Content.Server._Mono.MonoCoins;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Hands.Systems;
using Content.Server.Popups;
using Content.Server.Preferences.Managers;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._WG.ShipCommand;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.ShipCommand;
using Content.Shared._WG.SafetyDepositBox.BUI;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Database;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Labels.Components;
using Content.Shared.Labels.EntitySystems;
using Content.Shared.Preferences;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.EntitySerialization.Systems;

namespace Content.Server._WG.SafetyDepositBox;

/// <summary>
/// Buys, stores and returns safety deposit boxes. Every operation takes the console it runs at, or none when the
/// shift-end panel runs it from afar: no console means base prices, no ship rules, no sounds and no console UI.
/// </summary>
public sealed partial class SafetyDepositBoxSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private BankSystem _bankSystem = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IServerDbManager _dbManager = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedLabelSystem _label = default!; // Wicce: LabelSystem -> SharedLabelSystem
    [Dependency] private IServerPreferencesManager _prefsManager = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MonoCoinsManager _coinBase = default!; // I had to.
    [Dependency] private ISharedPlayerManager _playerManager = default!;
    [Dependency] private WGShipServiceSystem _shipServices = default!;
    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    private readonly HashSet<Guid> _pendingBoxes = new();

    /// <summary>Raised with the player once a box of theirs was bought, stored, taken out or reclaimed.</summary>
    public event Action<EntityUid>? BoxesChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SafetyDepositConsoleComponent, ComponentInit>(OnConsoleInit);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, BoundUIOpenedEvent>(OnUIOpen);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, SafetyDepositPurchaseMessage>(OnPurchase);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, SafetyDepositDepositMessage>(OnDeposit);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, SafetyDepositWithdrawMessage>(OnWithdraw);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, SafetyDepositReclaimMessage>(OnReclaim);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, SafetyDepositRenameMessage>(OnRename);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, EntInsertedIntoContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<SafetyDepositConsoleComponent, EntRemovedFromContainerMessage>(OnSlotChanged);
    }

    private void OnConsoleInit(EntityUid uid, SafetyDepositConsoleComponent component, ComponentInit args)
    {
        _itemSlots.AddItemSlot(uid, SafetyDepositConsoleComponent.BoxSlotId, component.BoxSlot);
    }

    private void OnUIOpen(EntityUid uid, SafetyDepositConsoleComponent component, BoundUIOpenedEvent args)
    {
        if (args.Actor is not { Valid: true } player)
            return;

        UpdateUI(uid, component, player);
    }

    /// <summary>
    /// Every box the player's selected character owns, with whether each is stored; null without a player or cached
    /// preferences.
    /// </summary>
    public async Task<List<SafetyDepositBoxInfo>?> GetOwnedBoxesAsync(EntityUid player)
    {
        if (!TryComp<ActorComponent>(player, out var actor))
            return null;

        var userId = actor.PlayerSession.UserId;
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs))
            return null;

        var characterIndex = prefs.SelectedCharacterIndex;

        // Get all boxes owned by this character from database
        var ownedBoxes = await _dbManager.GetPlayerSafetyDepositBoxes(userId.UserId, characterIndex);

        var boxInfoList = new List<SafetyDepositBoxInfo>();
        foreach (var box in ownedBoxes)
        {
            // A box that is out is in the world this round and lost after it. Items it still has are ones that
            // didn't load, so they don't make it stored.
            var isDeposited = !box.LastWithdrawn.HasValue;

            boxInfoList.Add(new (
                box.BoxId,
                box.OwnerName,
                isDeposited,
                box.Nickname,
                box.ProtoId,
                box.LastWithdrawn,
                box.LastWithdrawnRoundId
            ));
        }

        return boxInfoList;
    }

    private async void UpdateUI(EntityUid consoleUid, SafetyDepositConsoleComponent component, EntityUid player)
    {
        if (await GetOwnedBoxesAsync(player) is not { } boxInfoList)
            return;

        var boxInSlot = component.BoxSlot.Item;
        SafetyDepositBoxInfo? boxInSlotInfo = null;

        if (boxInSlot != null && TryComp<SafetyDepositBoxComponent>(boxInSlot, out var boxComp) && boxComp.BoxId.HasValue)
        {
            // Get label if it exists
            string? nickname = null;
            if (TryComp<LabelComponent>(boxInSlot.Value, out var labelComp))
            {
                nickname = Unlabel(labelComp.CurrentLabel);
            }

            if (!TryPrototype(boxInSlot.Value, out var boxProto))
                return;

            boxInSlotInfo = new SafetyDepositBoxInfo(
                boxComp.BoxId.Value,
                boxComp.OwnerName ?? "Unknown",
                false,
                nickname,
                boxProto.ToString(),
                null,
                null
            );
        }

        var state = new SafetyDepositConsoleState(
            boxInfoList,
            0, // No cash display needed anymore
            boxInSlot != null,
            boxInSlotInfo,
            _shipServices.Quote(consoleUid, player, WGShipServiceKind.Deposit, GetBoxCost(component.SmallBoxProto)),
            _shipServices.Quote(consoleUid, player, WGShipServiceKind.Deposit, GetBoxCost(component.MediumBoxProto)),
            _shipServices.Quote(consoleUid, player, WGShipServiceKind.Deposit, GetBoxCost(component.LargeBoxProto)),
            _gameTicker.RoundId
        );

        _uiSystem.SetUiState(consoleUid, SafetyDepositConsoleUiKey.Key, state);
    }

    /// <summary>
    /// True, with a popup and the deny sound, when the console's commanded ship turns the barred away: no new box, and
    /// a box they own stays put, neither taken out, reclaimed nor stored, until they are taken off the list. A side
    /// server turns everybody away.
    /// </summary>
    private bool Refused(Entity<SafetyDepositConsoleComponent>? console, EntityUid player)
    {
        if (_side.IsSide)
        {
            ConsolePopup(player, Loc.GetString("wg-side-only-main"));
            PlayDenySound(console);
            return true;
        }

        if (console is not { } at || !_shipServices.Refuses(at, player, out var refusal))
            return false;

        ConsolePopup(player, refusal);
        PlayDenySound(console);
        return true;
    }

    private void OnPurchase(EntityUid uid, SafetyDepositConsoleComponent component, SafetyDepositPurchaseMessage args)
    {
        if (args.Actor is { Valid: true } player)
            Purchase((uid, component), player, args.BoxProto);
    }

    /// <summary>Buys a box for the player's character from afar, at its base price.</summary>
    public void RemotePurchase(EntityUid player, EntProtoId boxProto)
    {
        Purchase(null, player, boxProto);
    }

    private void Purchase(Entity<SafetyDepositConsoleComponent>? console, EntityUid player, EntProtoId boxProto)
    {
        int baseCost, cost;
        string? rule = null;
        EntityPrototype prototypeId;

        if (!TryComp<ActorComponent>(player, out var actor))
            return;

        if (Refused(console, player))
            return;

        if (_prototypeManager.TryIndex(boxProto, out var proto) && proto.TryComp<SafetyDepositBoxComponent>(out var boxComponent, _componentFactory))
        {
            baseCost = boxComponent.Cost;
            cost = console is { } at ? _shipServices.Quote(at, player, WGShipServiceKind.Deposit, baseCost, out rule) : baseCost;
            prototypeId = proto;
        }
        else
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-invalid-box-size"));
            PlayDenySound(console);
            return;
        }
        var userId = actor.PlayerSession.UserId;

        // Create the box in the database
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs) || !_playerManager.TryGetSessionByEntity(player, out var session) || prefs.SelectedCharacter is not HumanoidCharacterProfile profile)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-no-character-data"));
            PlayDenySound(console);
            return;
        }

        // Check bank account
        if (!TryComp<BankAccountComponent>(player, out var bank))
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-no-bank-account"));
            PlayDenySound(console);
            return;
        }

        long initialBankBalance = bank.Balance;
        initialBankBalance += _coinBase.GetMonoCoinsBalance(userId) ?? 0L;
        var bankBalance = initialBankBalance;
        bankBalance -= cost;

        if (initialBankBalance < cost)
        {
            var inBank = bank.Balance;
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-insufficient-funds",
                ("cost", cost.ToString("N0")), ("bank", inBank.ToString("N0")), ("savings", (initialBankBalance - inBank).ToString("N0"))));
            PlayDenySound(console);
            return;
        }

        // Withdraw from bank
        var paid = cost <= 0;
        if (!paid)
        {
            using (EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Purchase, Loc.GetString("wg-bank-ledger-note-deposit-box")))
                paid = _bankSystem.TryBankWithdraw(session!, prefs!, profile, (int)(initialBankBalance - bankBalance), out _, true);
        }

        if (!paid)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-transaction-failed"));
            PlayDenySound(console);
            return;
        }

        _bankSystem.RefreshBalance(player);
        if (console is { } recordAt)
            _shipServices.Record(recordAt, player, WGShipServiceKind.Deposit, prototypeId.ID, baseCost, cost, rule);

        var characterIndex = prefs.SelectedCharacterIndex;
        var characterName = MetaData(player).EntityName;

        PurchaseBoxAsync(console, player, userId.UserId, characterIndex, characterName, prototypeId, cost);
    }

    // got tired of doing this
    public int GetBoxCost(EntProtoId boxProto)
    {
        if (_prototypeManager.TryIndex(boxProto, out var proto) &&
            proto.TryComp<SafetyDepositBoxComponent>(out var boxComponent, _componentFactory))
            return boxComponent.Cost;
        else
            return 0;
    }

    private async void PurchaseBoxAsync(
        Entity<SafetyDepositConsoleComponent>? console,
        EntityUid player,
        Guid userId,
        int characterIndex,
        string characterName,
        EntityPrototype prototypeId,
        int cost)
    {
        // Create box in database
        var box = await _dbManager.PurchaseSafetyDepositBox(userId, characterIndex, characterName, prototypeId.ID);

        // Spawn the physical box
        var boxEntity = SpawnAttachedTo(prototypeId.ID, Transform(player).Coordinates);
        var boxComp = EnsureComp<SafetyDepositBoxComponent>(boxEntity);

        boxComp.BoxId = box.BoxId;
        boxComp.OwnerId = userId;
        boxComp.CharacterIndex = characterIndex;
        boxComp.OwnerName = characterName;
        Dirty(boxEntity, boxComp);

        var held = GiveBox(player, boxEntity);

        // Mark the box as withdrawn so it shows "In World" in the UI
        await _dbManager.ClearSafetyDepositBoxItems(box.BoxId, _gameTicker.RoundId);

        ConsolePopup(player, BoxPopup(Loc.GetString("safety-deposit-console-purchase-success", ("id", box.BoxId.ToString()[..8])), held));
        PlayConfirmSound(console);

        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(player):actor} purchased safety deposit box {box.BoxId} for {cost} credits");

        Changed(console, player);
    }

    private void OnDeposit(EntityUid uid, SafetyDepositConsoleComponent component, SafetyDepositDepositMessage args)
    {
        if (args.Actor is not { Valid: true } player)
            return;

        // Check if there's a box in the slot
        if (component.BoxSlot.Item is not { } boxEntity)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-no-box-in-slot"));
            PlayDenySound((uid, component));
            return;
        }

        Deposit((uid, component), player, boxEntity);
    }

    /// <summary>Stores a box the player holds from afar.</summary>
    public void RemoteDeposit(EntityUid player, EntityUid box)
    {
        Deposit(null, player, box);
    }

    private void Deposit(Entity<SafetyDepositConsoleComponent>? console, EntityUid player, EntityUid boxEntity)
    {
        if (!TryComp<ActorComponent>(player, out var actor) || Refused(console, player))
            return;

        if (!TryComp<SafetyDepositBoxComponent>(boxEntity, out var boxComp) || !boxComp.BoxId.HasValue)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-invalid-box"));
            PlayDenySound(console);
            return;
        }

        // Verify ownership
        var userId = actor.PlayerSession.UserId;
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs))
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-no-character-data"));
            PlayDenySound(console);
            return;
        }

        var characterIndex = prefs.SelectedCharacterIndex;
        if (boxComp.OwnerId != userId.UserId || boxComp.CharacterIndex != characterIndex)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-not-owner"));
            PlayDenySound(console);
            return;
        }

        // Serialize the contents
        if (!TryComp<StorageComponent>(boxEntity, out var storageComp))
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-no-storage"));
            PlayDenySound(console);
            return;
        }

        DepositBoxAsync(console, player, boxEntity, boxComp, storageComp);
    }

    private async void DepositBoxAsync(
        Entity<SafetyDepositConsoleComponent>? console,
        EntityUid player,
        EntityUid boxEntity,
        SafetyDepositBoxComponent boxComp,
        StorageComponent storageComp)
    {
        var boxId = boxComp.BoxId!.Value;
        if (!_pendingBoxes.Add(boxId))
            return; // already being processed

        try
        {
            await StoreBoxAsync(console, player, boxEntity, boxComp, storageComp);
        }
        finally
        {
            _pendingBoxes.Remove(boxId);
        }
    }

    private async Task StoreBoxAsync(
        Entity<SafetyDepositConsoleComponent>? console,
        EntityUid player,
        EntityUid boxEntity,
        SafetyDepositBoxComponent boxComp,
        StorageComponent storageComp)
    {
        var entityDataList = new List<string>();
        var handedBack = new List<string>();
        if (EjectNestedRefused(player, boxEntity, storageComp, handedBack) is { } stuck)
        {
            // Something the box refuses can't be taken out, so it isn't stored with that in it.
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-save-item", ("item", stuck)));
            PlayDenySound(console);
            return;
        }

        Log.Info($"DepositBoxAsync: Box has {storageComp.Container.ContainedEntities.Count} items");

        // Serialize each item in the box - store prototype + component data
        foreach (var item in storageComp.Container.ContainedEntities)
        {
            try
            {
                Log.Info($"Serializing item: {ToPrettyString(item)}");
                if (SaveStoredItem(item, storageComp) is { } data)
                {
                    entityDataList.Add(data);
                    continue;
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to serialize item {ToPrettyString(item)} in safety deposit box {boxComp.BoxId}: {ex}");
            }

            // The physical box is still in place. Never replace its contents with a partial save.
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-save-item", ("item", item)));
            PlayDenySound(console);
            return;
        }

        Log.Info($"Saving {entityDataList.Count} items to database for box {boxComp.BoxId}");

        // Get nickname from label if it exists
        string? nickname = null;
        if (TryComp<LabelComponent>(boxEntity, out var boxLabel) && !string.IsNullOrEmpty(boxLabel.CurrentLabel))
        {
            nickname = Unlabel(boxLabel.CurrentLabel);
            Log.Info($"Saving box nickname: {nickname}");
        }

        // Out of everyone's reach while the database writes, so nothing can be taken out of a box already saved.
        if (console is { } at)
            _itemSlots.TryEject(at, at.Comp.BoxSlot, null, out _);
        if (_container.TryGetContainingContainer(boxEntity, out var holder))
            _container.Remove(boxEntity, holder, force: true);
        _transform.DetachEntity(boxEntity, Transform(boxEntity));

        try
        {
            // Save to database
            await _dbManager.DepositSafetyDepositBoxItems(boxComp.BoxId!.Value, entityDataList);
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to save safety deposit box {boxComp.BoxId}: {ex}");

            // Nothing was stored, so the box goes back to the player as it was.
            if (!TerminatingOrDeleted(boxEntity))
            {
                _transform.SetCoordinates(boxEntity, Transform(player).Coordinates);
                GiveBox(player, boxEntity);
            }

            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-transaction-failed"));
            PlayDenySound(console);
            return;
        }

        // The contents are stored now, so the box is gone whatever happens to its label.
        if (nickname != null)
        {
            try
            {
                await _dbManager.UpdateSafetyDepositBoxNickname(boxComp.BoxId!.Value, nickname);
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to save the nickname of safety deposit box {boxComp.BoxId}: {ex}");
            }
        }

        // Delete the physical box
        QueueDel(boxEntity);

        ConsolePopup(player, DepositPopup(handedBack));
        PlayConfirmSound(console);

        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(player):actor} deposited safety deposit box {boxComp.BoxId} with {storageComp.Container.ContainedEntities.Count} items");

        Changed(console, player);
    }

    private void OnWithdraw(EntityUid uid, SafetyDepositConsoleComponent component, SafetyDepositWithdrawMessage args)
    {
        if (args.Actor is { Valid: true } player)
            Withdraw((uid, component), player, args.BoxId);
    }

    /// <summary>Takes a stored box out into the player's hands from afar.</summary>
    public void RemoteWithdraw(EntityUid player, Guid boxId)
    {
        Withdraw(null, player, boxId);
    }

    private void Withdraw(Entity<SafetyDepositConsoleComponent>? console, EntityUid player, Guid boxId)
    {
        if (!TryComp<ActorComponent>(player, out var actor) || Refused(console, player))
            return;

        var userId = actor.PlayerSession.UserId;
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs))
            return;

        var characterIndex = prefs.SelectedCharacterIndex;

        WithdrawBoxAsync(console, player, userId.UserId, characterIndex, boxId);
    }

    private void OnReclaim(EntityUid uid, SafetyDepositConsoleComponent component, SafetyDepositReclaimMessage args)
    {
        if (args.Actor is { Valid: true } player)
            Reclaim((uid, component), player, args.BoxId);
    }

    /// <summary>Replaces a lost box with an empty one in the player's hands from afar.</summary>
    public void RemoteReclaim(EntityUid player, Guid boxId)
    {
        Reclaim(null, player, boxId);
    }

    private void Reclaim(Entity<SafetyDepositConsoleComponent>? console, EntityUid player, Guid boxId)
    {
        if (!TryComp<ActorComponent>(player, out var actor) || Refused(console, player))
            return;

        var userId = actor.PlayerSession.UserId;
        if (!_prefsManager.TryGetCachedPreferences(userId, out var prefs))
            return;

        var characterIndex = prefs.SelectedCharacterIndex;

        ReclaimBoxAsync(console, player, userId.UserId, characterIndex, boxId);
    }

    private async void ReclaimBoxAsync(
        Entity<SafetyDepositConsoleComponent>? console,
        EntityUid player,
        Guid userId,
        int characterIndex,
        Guid boxId)
    {
        if (!_pendingBoxes.Add(boxId))
            return; // already being processed

        try
        {
            await ReissueBoxAsync(console, player, userId, characterIndex, boxId);
        }
        finally
        {
            _pendingBoxes.Remove(boxId);
        }
    }

    private async Task ReissueBoxAsync(
        Entity<SafetyDepositConsoleComponent>? console,
        EntityUid player,
        Guid userId,
        int characterIndex,
        Guid boxId)
    {
        // Get box from database
        var box = await _dbManager.GetSafetyDepositBox(boxId);

        if (box == null)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-box-not-found"));
            PlayDenySound(console);
            return;
        }

        // Verify ownership
        if (box.OwnerUserId != userId || box.CharacterIndex != characterIndex)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-not-owner"));
            PlayDenySound(console);
            return;
        }

        // Verify box is actually lost (withdrawn in previous round). Items it still has are ones that didn't load.
        bool isLost = box.LastWithdrawn.HasValue &&
                      box.LastWithdrawnRoundId.HasValue &&
                      box.LastWithdrawnRoundId.Value != _gameTicker.RoundId;

        if (!isLost)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-not-lost"));
            PlayDenySound(console);
            return;
        }

        // The record gets a new ID and is out in this round again, along with any items that didn't load
        var newBox = await _dbManager.ReissueSafetyDepositBox(boxId, MetaData(player).EntityName, _gameTicker.RoundId);
        if (newBox == null)
        {
            ConsolePopup(player, Loc.GetString("safety-deposit-console-error-not-lost"));
            PlayDenySound(console);
            return;
        }

        // Spawn a new empty physical box
        string prototypeId = box.ProtoId;

        var boxEntity = SpawnAttachedTo(prototypeId, Transform(player).Coordinates);
        var boxComp = EnsureComp<SafetyDepositBoxComponent>(boxEntity);
        boxComp.BoxId = newBox.BoxId;
        boxComp.OwnerId = userId;
        boxComp.CharacterIndex = characterIndex;
        boxComp.OwnerName = MetaData(player).EntityName;
        Dirty(boxEntity, boxComp);

        // Restore nickname if one was saved
        if (!string.IsNullOrEmpty(box.Nickname))
        {
            _label.Label(boxEntity, box.Nickname);
        }

        var held = GiveBox(player, boxEntity);

        ConsolePopup(player, BoxPopup(Loc.GetString("safety-deposit-console-reclaim-success"), held));
        PlayConfirmSound(console);

        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(player):actor} reclaimed lost safety deposit box {boxId}");

        Changed(console, player);
    }

    private async void WithdrawBoxAsync(
        Entity<SafetyDepositConsoleComponent>? console,
        EntityUid player,
        Guid userId,
        int characterIndex,
        Guid boxId)
    {
        // Get box from database
        if (!_pendingBoxes.Add(boxId))
            return; // already being processed
        try
        {
            var box = await _dbManager.GetSafetyDepositBox(boxId);

            if (box == null)
            {
                ConsolePopup(player, Loc.GetString("safety-deposit-console-error-box-not-found"));
                PlayDenySound(console);
                return;
            }

            if (box.LastWithdrawn != null) // Check to make sure it isn't already deposited.
            {
                ConsolePopup(player, Loc.GetString("safety-deposit-console-error-already-withdrawn"));
                PlayDenySound(console);
                return;
            }

            Log.Info($"WithdrawBoxAsync: Retrieved box {boxId} with {box.Items.Count} items from database");

            // Verify ownership
            if (box.OwnerUserId != userId || box.CharacterIndex != characterIndex)
            {
                ConsolePopup(player, Loc.GetString("safety-deposit-console-error-not-owner"));
                PlayDenySound(console);
                return;
            }

            // Filled first and kept out of everyone's reach until the database has let go of what is in it. If that
            // fails, or the server goes down before it, the database still has everything and nothing came out.
            var coordinates = Transform(player).Coordinates;
            var boxEntity = SpawnAttachedTo(box.ProtoId, coordinates);
            var loaded = new List<EntityUid>();
            var taken = new List<int>();
            var refused = new List<EntityUid>();
            int failed;

            try
            {
                var boxComp = EnsureComp<SafetyDepositBoxComponent>(boxEntity);
                boxComp.BoxId = box.BoxId;
                boxComp.OwnerId = userId;
                boxComp.CharacterIndex = characterIndex;
                // Use current character name instead of stored name in case they changed it
                boxComp.OwnerName = MetaData(player).EntityName;
                Dirty(boxEntity, boxComp);

                // Restore nickname if one was saved
                if (!string.IsNullOrEmpty(box.Nickname))
                {
                    _label.Label(boxEntity, box.Nickname);
                    Log.Info($"Restored box nickname: {box.Nickname}");
                }

                if (!TryComp<StorageComponent>(boxEntity, out var storageComp))
                    throw new InvalidOperationException($"{ToPrettyString(boxEntity)} has no storage.");

                failed = LoadStoredItems(box, loaded, taken);
                PutBackStoredItems(boxEntity, storageComp, loaded, refused);
                _transform.DetachEntity(boxEntity, Transform(boxEntity));

                if (!await _dbManager.WithdrawSafetyDepositBoxItems(boxId, taken, _gameTicker.RoundId))
                {
                    DiscardWithdrawal(boxEntity, loaded.Concat(refused));
                    ConsolePopup(player, Loc.GetString("safety-deposit-console-error-already-withdrawn"));
                    PlayDenySound(console);
                    return;
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to withdraw safety deposit box {boxId}: {ex}");
                DiscardWithdrawal(boxEntity, loaded.Concat(refused));
                ConsolePopup(player, Loc.GetString("safety-deposit-console-error-transaction-failed"));
                PlayDenySound(console);
                return;
            }

            // The player may have gone while the database worked; the box is theirs either way.
            if (!TerminatingOrDeleted(player))
                coordinates = Transform(player).Coordinates;

            if (TerminatingOrDeleted(boxEntity) || !coordinates.IsValid(EntityManager))
            {
                Log.Error($"Safety deposit box {boxId} was withdrawn, but the place it was to come out at is gone.");
                return;
            }

            _transform.SetCoordinates(boxEntity, coordinates);
            foreach (var item in refused)
                DropRefusedItem(player, boxId, boxEntity, item);

            var held = GiveBox(player, boxEntity);

            ConsolePopup(player, BoxPopup(WithdrawPopup(refused, failed), held));
            PlayConfirmSound(console);

            var kept = box.Items.Count - loaded.Count;
            _adminLogger.Add(LogType.Action, LogImpact.Medium,
                $"{ToPrettyString(player):actor} withdrew safety deposit box {boxId} with {loaded.Count} items; {kept} stayed stored");

            Changed(console, player);
        }
        finally
        {
            _pendingBoxes.Remove(boxId); // Cleanup processing box
        }
    }

    private void OnSlotChanged(EntityUid uid, SafetyDepositConsoleComponent component, ContainerModifiedMessage args)
    {
        // Update UI for anyone who has this console's UI open
        foreach (var actor in _uiSystem.GetActors(uid, SafetyDepositConsoleUiKey.Key))
        {
            UpdateUI(uid, component, actor);
        }
    }

    /// <summary>Refreshes the console the player used, if any, and tells listeners the player's boxes changed.</summary>
    private void Changed(Entity<SafetyDepositConsoleComponent>? console, EntityUid player)
    {
        if (console is { } at && !TerminatingOrDeleted(at))
            UpdateUI(at, at.Comp, player);

        BoxesChanged?.Invoke(player);
    }

    private void PlayDenySound(Entity<SafetyDepositConsoleComponent>? console)
    {
        if (console is { } at)
            _audio.PlayPvs(at.Comp.ErrorSound, at);
    }

    private void PlayConfirmSound(Entity<SafetyDepositConsoleComponent>? console)
    {
        if (console is { } at)
            _audio.PlayPvs(at.Comp.ConfirmSound, at);
    }

    private void ConsolePopup(EntityUid actor, string text)
    {
        if (TerminatingOrDeleted(actor))
            return;

        _popup.PopupEntity(text, actor, actor);
    }
}
