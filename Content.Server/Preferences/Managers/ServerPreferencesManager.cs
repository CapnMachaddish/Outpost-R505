using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.GameTicking; // WOLFGATE(InRoundCreator)
using Content.Server._WG.BodyRig; // WOLFGATE(BodyRig)
using Content.Server._WG.FactionLock; // WOLFGATE(FactionLock)
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Preferences.Managers
{
    /// <summary>
    /// Sends <see cref="MsgPreferencesAndSettings"/> before the client joins the lobby.
    /// Receives <see cref="MsgSelectCharacter"/> and <see cref="MsgUpdateCharacter"/> at any time.
    /// </summary>
    public sealed partial class ServerPreferencesManager : IServerPreferencesManager, IPostInjectInit
    {
        [Dependency] private IServerNetManager _netManager = default!;
        [Dependency] private IConfigurationManager _cfg = default!;
        [Dependency] private IServerDbManager _db = default!;
        [Dependency] private IPlayerManager _playerManager = default!;
        [Dependency] private IDependencyCollection _dependencies = default!;
        [Dependency] private IPrototypeManager _protos = default!;
        [Dependency] private ILogManager _log = default!;
        [Dependency] private UserDbDataManager _userDb = default!;
        [Dependency] private IEntityManager _entityManager = default!;
        [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _wgSide = default!; // WOLFGATE(SideServer)

        // Cache player prefs on the server so we don't need as much async hell related to them.
        private readonly Dictionary<NetUserId, PlayerPrefData> _cachedPlayerPrefs =
            new();

        private ISawmill _sawmill = default!;

        private int MaxCharacterSlots => _cfg.GetCVar(CCVars.GameMaxCharacterSlots);

        // WOLFGATE(InRoundCreator) START: the selected character is fixed for a player who is in the round
        /// <summary>
        /// The bank, deposit boxes and persistence all write to the selected slot, so a client must not move it mid-round.
        /// </summary>
        private bool SelectionLocked(NetUserId userId)
        {
            return _entityManager.System<GameTicker>().UserHasJoinedGame(userId);
        }
        // WOLFGATE END

        public void Init()
        {
            _netManager.RegisterNetMessage<MsgPreferencesAndSettings>();
            _netManager.RegisterNetMessage<MsgSelectCharacter>(HandleSelectCharacterMessage);
            _netManager.RegisterNetMessage<MsgUpdateCharacter>(HandleUpdateCharacterMessage);
            _netManager.RegisterNetMessage<MsgDeleteCharacter>(HandleDeleteCharacterMessage);
            _sawmill = _log.GetSawmill("prefs");
        }

        private async void HandleSelectCharacterMessage(MsgSelectCharacter message)
        {
            var index = message.SelectedCharacterIndex;
            var userId = message.MsgChannel.UserId;

            await WaitForViperPayment(userId); // WOLFGATE(VgContracts): a new character's save waits for the payment, so picking it does too

            if (!_cachedPlayerPrefs.TryGetValue(userId, out var prefsData) || !prefsData.PrefsLoaded)
            {
                Logger.WarningS("prefs", $"User {userId} tried to modify preferences before they loaded.");
                return;
            }

            if (index < 0 || index >= MaxCharacterSlots)
            {
                return;
            }

            var curPrefs = prefsData.Prefs!;

            if (!curPrefs.Characters.ContainsKey(index))
            {
                // Non-existent slot.
                return;
            }

            // WOLFGATE(InRoundCreator): no switching character mid-round
            if (index != curPrefs.SelectedCharacterIndex && SelectionLocked(userId))
                return;

            prefsData.Prefs = new PlayerPreferences(curPrefs.Characters, index, curPrefs.AdminOOCColor);

            if (ShouldStorePrefs(message.MsgChannel.AuthType))
            {
                await _db.SaveSelectedCharacterIndexAsync(message.MsgChannel.UserId, message.SelectedCharacterIndex);
            }
        }

        private async void HandleUpdateCharacterMessage(MsgUpdateCharacter message)
        {
            var userId = message.MsgChannel.UserId;

            // WOLFGATE START: a failed save is logged with its slot
            // This handler is async void, so an exception here used to vanish and the client was never told its
            // character had not saved.
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (message.Profile == null)
            {
                _sawmill.Error($"User {userId} sent a {nameof(MsgUpdateCharacter)} with a null profile in slot {message.Slot}.");
                return;
            }

            try
            {
                await SetProfile(userId, message.Slot, message.Profile, false);
            }
            catch (Exception e)
            {
                _sawmill.Error($"Failed to save character for user {userId} in slot {message.Slot}: {e}");
            }
            // WOLFGATE END
        }

        public async Task SetProfile(NetUserId userId, int slot, ICharacterProfile profile,
            bool authoritative = true) // Mono
        {
            // WOLFGATE(VgContracts) START: serialize character edits with a pending contract payment
            await WaitForViperPayment(userId);
            // WOLFGATE END
            if (!_cachedPlayerPrefs.TryGetValue(userId, out var prefsData) || !prefsData.PrefsLoaded)
            {
                _sawmill.Error($"Tried to modify user {userId} preferences before they loaded.");
                return;
            }

            if (slot < 0 || slot >= MaxCharacterSlots)
                return;

            var curPrefs = prefsData.Prefs!;
            // WOLFGATE(Traits) START: a client can keep a trait its species was barred from later, not add it
            if (!authoritative && profile is HumanoidCharacterProfile wgKeeper)
                profile = Content.Shared._WG.Traits.WGClosedTraits.WithoutNew(wgKeeper, slot, curPrefs.Characters, _protos);
            // WOLFGATE END
            var session = _playerManager.GetSessionById(userId);

            // WOLFGATE(Biotype) START: a client can keep a trait its biotype was barred from later, not add it
            if (!authoritative && profile is HumanoidCharacterProfile wgSent)
                profile = Content.Shared._WG.Biotype.WGBiotypeGates.WithoutNewKeptTraits(wgSent, slot, curPrefs.Characters, _protos);
            // WOLFGATE END

            profile.EnsureValid(session, _dependencies);

            // WOLFGATE(Genitals) START: an unreadable anatomy column is kept only if the server loaded it that way
            // It must be unchanged from the stored one; a client's LoadFailed flag alone keeps nothing.
            if (profile is HumanoidCharacterProfile { Genitals.LoadFailed: true } wgProfile
                && !(curPrefs.Characters.TryGetValue(slot, out var wgOld)
                     && wgOld is HumanoidCharacterProfile { Genitals.LoadFailed: true } wgOldProfile
                     && wgOldProfile.Genitals.MemberwiseEquals(wgProfile.Genitals)))
            {
                profile = wgProfile.WithGenitals(wgProfile.Genitals.WithoutLoadFailed());
            }
            // WOLFGATE END

            var wgSentBalance = (profile as HumanoidCharacterProfile)?.BankBalance; // WOLFGATE(Augments): the balance the client last saw, to tell a stale copy

            // Mono
            if (!authoritative && profile is HumanoidCharacterProfile humanoid)
            {
                if (curPrefs.Characters.TryGetValue(slot, out var oldProfile) && oldProfile is HumanoidCharacterProfile oldHumanoid)
                    profile = humanoid
                        .WithBankBalance(oldHumanoid.BankBalance)
                        .WithPersistentData(oldHumanoid.Flags, oldHumanoid.Components, oldHumanoid.Items); // Mono
                else
                    profile = humanoid
                        .WithBankBalance(HumanoidCharacterProfile.DefaultBalance)
                        .WithPersistentData([Content.Server._WG.Savings.WGStartingMoney.Mark()], [], []); // Mono // WOLFGATE(Savings): a new character is marked until it has been played
            }

            // WOLFGATE(SideServer) START: the purse is the server's to say, and a side server keeps names and what is of value
            if (!authoritative && profile is HumanoidCharacterProfile wgPursed)
                profile = WGSideEdit(wgPursed, curPrefs.Characters.GetValueOrDefault(slot) as HumanoidCharacterProfile);
            // WOLFGATE END

            // WOLFGATE(Augments) START: a client save can't unlock augments; new priced ones are bought from the bank here
            var wgAugmentsSettled = false;
            var wgCharges = new List<WgAugmentCharge>(); // WOLFGATE(BankLedger): what was bought and sold back, for the ledger once it is saved
            if (!authoritative && profile is HumanoidCharacterProfile wgAugmented)
            {
                // WOLFGATE(CyborgModules): modules sold pay for augments too, and modules are bought out of what is left
                var wgModuled = wgAugmented;
                var wgStored = SellCyborgModules(userId, slot, ref wgAugmented,
                    curPrefs.Characters.GetValueOrDefault(slot) as HumanoidCharacterProfile, wgCharges);
                // wgAugmentsSettled = SettleAugments(userId, slot, ref wgAugmented,
                //     curPrefs.Characters.GetValueOrDefault(slot) as HumanoidCharacterProfile, wgSentBalance, wgCharges);
                wgAugmentsSettled = SettleAugments(userId, slot, ref wgAugmented, wgStored, wgSentBalance, wgCharges);
                wgAugmentsSettled |= BuyCyborgModules(userId, slot, wgModuled, ref wgAugmented, wgStored, wgCharges);
                profile = wgAugmented;
            }
            // WOLFGATE END

            var wgUndoRename = _entityManager.System<Content.Server._WG.Contracts.WGContractSystem>().ProfileSaved(userId, slot, curPrefs.Characters, profile); // WOLFGATE(Contracts): standing and stories follow a renamed character
            var profiles = new Dictionary<int, ICharacterProfile>(curPrefs.Characters)

            {
                [slot] = profile
            };

            // WOLFGATE(InRoundCreator) START: saving a character doesn't select it, only the player's own choice does
            // prefsData.Prefs = new PlayerPreferences(profiles, slot, curPrefs.AdminOOCColor);
            prefsData.Prefs = new PlayerPreferences(profiles, curPrefs.SelectedCharacterIndex, curPrefs.AdminOOCColor);
            // WOLFGATE END
            var wgUnrecorded = WgHoldCharges(userId, slot, wgCharges); // WOLFGATE(BankLedger): the cached profile carries these, and those of a save that failed

            // WOLFGATE(BodyRig) START: its custom body is at hand when it spawns
            if (profile is HumanoidCharacterProfile wgBodied)
                _entityManager.System<BodyRigSystem>().Preload(wgBodied, session);
            // WOLFGATE END

            if (ShouldStorePrefs(session.Channel.AuthType))
            {
                // WOLFGATE(BioAugments) START: serialize a concurrent save behind the pending chemical transfer
                if (_chemicalWrites.TryGetValue((userId, slot), out var transfer))
                {
                    await transfer.Task;
                    if (prefsData.Prefs?.Characters.GetValueOrDefault(slot) is not { } latest)
                        return;

                    profile = latest;
                }
                // WOLFGATE END
                // WOLFGATE(Contracts) START: a failed save moves the contract record back to the name the slot keeps
                // await _db.SaveCharacterSlotAsync(userId, profile, slot);
                try
                {
                    await _db.SaveCharacterSlotAsync(userId, profile, slot);
                }
                catch
                {
                    // The cached slot goes back too, or a later save of it would store the new name away from its record.
                    if (wgUndoRename != null && profile.Name == profiles[slot].Name
                        && prefsData.Prefs is { } wgPrefs && wgPrefs.Characters.GetValueOrDefault(slot) == profile)
                    {
                        var previous = curPrefs.Characters[slot];
                        // A chemical transfer, in or out, already committed independently of the rename: keep its balances.
                        if (transfer != null && previous is HumanoidCharacterProfile oldSlot && profile is HumanoidCharacterProfile saved)
                        {
                            foreach (var chemical in Content.Shared._WG.BioAugments.WGBankedChemical.All)
                            {
                                if (chemical.Balance(saved) != chemical.Balance(oldSlot))
                                    oldSlot = chemical.WithBalance(oldSlot, chemical.Balance(saved));
                            }

                            previous = oldSlot;
                        }

                        var wgSlots = new Dictionary<int, ICharacterProfile>(wgPrefs.Characters) { [slot] = previous };
                        prefsData.Prefs = new PlayerPreferences(wgSlots, wgPrefs.SelectedCharacterIndex, wgPrefs.AdminOOCColor);
                        wgUndoRename();
                        WgDropCharges(userId, slot, wgCharges); // WOLFGATE(BankLedger): undone with the rest of the edit
                    }
                    throw;
                }
                // WOLFGATE END
            }

            WgRecordCharges(userId, slot, wgUnrecorded); // WOLFGATE(BankLedger): the balance they led to is saved now
            // WOLFGATE(Augments): the creator shows the balance, unlocks and dropped augments the save left
            if (wgAugmentsSettled)
                ResendPreferences(userId, prefsData.Prefs);
        }

        private async void HandleDeleteCharacterMessage(MsgDeleteCharacter message)
        {
            var slot = message.Slot;
            var userId = message.MsgChannel.UserId;

            if (!_cachedPlayerPrefs.TryGetValue(userId, out var prefsData) || !prefsData.PrefsLoaded)
            {
                Logger.WarningS("prefs", $"User {userId} tried to modify preferences before they loaded.");
                return;
            }

            if (slot < 0 || slot >= MaxCharacterSlots)
            {
                return;
            }

            // WOLFGATE(SideServer) START: a character is deleted on the main server, with all it has there
            if (_wgSide.IsSide)
            {
                WGTellSide(userId, "wg-side-no-delete");
                ResendPreferences(userId);
                return;
            }
            // WOLFGATE END

            // WOLFGATE(VgContracts) START: a live contract stays with its original profile slot
            if (_entityManager.System<Content.Server._WG.VgContracts.WGVgContractSystem>().UsesSlot(userId, slot))
                return;
            // WOLFGATE END

            var curPrefs = prefsData.Prefs!;

            // If they try to delete the slot they have selected then we switch to another one.
            // Of course, that's only if they HAVE another slot.
            int? nextSlot = null;
            if (curPrefs.SelectedCharacterIndex == slot)
            {
                // WOLFGATE(InRoundCreator): deleting the selected character would switch to another one
                if (SelectionLocked(userId))
                    return;

                // That ! on the end is because Rider doesn't like .NET 5.
                var (ns, profile) = curPrefs.Characters.FirstOrDefault(p => p.Key != message.Slot)!;
                if (profile == null)
                {
                    // Only slot left, can't delete.
                    return;
                }

                nextSlot = ns;
            }

            var arr = new Dictionary<int, ICharacterProfile>(curPrefs.Characters);
            arr.Remove(slot);

            prefsData.Prefs = new PlayerPreferences(arr, nextSlot ?? curPrefs.SelectedCharacterIndex, curPrefs.AdminOOCColor);
            var wgUndoForget = _entityManager.System<Content.Server._WG.BankLedger.WGBankLedgerSystem>().Forget(userId.UserId, slot); // WOLFGATE(BankLedger): a new character in the slot starts with an empty ledger
            _entityManager.System<WGFactionLockSystem>().ForgetSlot(userId, slot); // WOLFGATE(FactionLock): the deleted character's lock goes with it
            var wgUndoDelete = _entityManager.System<Content.Server._WG.Contracts.WGContractSystem>().CharacterDeleted(userId, slot, curPrefs.Characters); // WOLFGATE(Contracts): a deleted character's record is set aside, not inherited by a namesake

            if (ShouldStorePrefs(message.MsgChannel.AuthType))
            {
                // WOLFGATE(Contracts) START: a failed deletion moves the contract record back to the character still saved
                try
                {
                // WOLFGATE END
                if (nextSlot != null)
                {
                    await _db.DeleteSlotAndSetSelectedIndex(userId, slot, nextSlot.Value);
                }
                else
                {
                    await _db.SaveCharacterSlotAsync(userId, null, slot);
                }
                // WOLFGATE(Contracts) START: a failed deletion moves the contract record back to the character still saved
                }
                catch
                {
                    // The cache goes back to what is still stored, slot and selection, or a namesake made before
                    // reconnecting would inherit the record and the player would spawn as the next slot.
                    if (prefsData.Prefs is { } wgPrefs && !wgPrefs.Characters.ContainsKey(slot))
                    {
                        var wgSlots = new Dictionary<int, ICharacterProfile>(wgPrefs.Characters) { [slot] = curPrefs.Characters[slot] };
                        prefsData.Prefs = new PlayerPreferences(wgSlots, curPrefs.SelectedCharacterIndex, wgPrefs.AdminOOCColor);
                        wgUndoForget(); // WOLFGATE(BankLedger): the character that stays keeps its waiting rows
                    }

                    wgUndoDelete?.Invoke();
                    throw;
                }
                // WOLFGATE END
            }
        }

        // Should only be called via UserDbDataManager.
        public async Task LoadData(ICommonSession session, CancellationToken cancel)
        {
            if (!ShouldStorePrefs(session.Channel.AuthType))
            {
                // Don't store data for guests.
                var prefsData = new PlayerPrefData
                {
                    PrefsLoaded = true,
                    Prefs = new PlayerPreferences(
                        new[] {new KeyValuePair<int, ICharacterProfile>(0, HumanoidCharacterProfile.Random())},
                        0, Color.Transparent)
                };

                _cachedPlayerPrefs[session.UserId] = prefsData;
            }
            else
            {
                var prefsData = new PlayerPrefData();
                var loadTask = LoadPrefs();
                _cachedPlayerPrefs[session.UserId] = prefsData;

                await loadTask;

                async Task LoadPrefs()
                {
                    await WaitForViperPayment(session.UserId); // WOLFGATE(VgContracts): load a returning crew member after their payment
                    await WaitForChemicalWrites(session.UserId, cancel); // WOLFGATE(BioAugments): load the committed balance on reconnect
                    var prefs = await GetOrCreatePreferencesAsync(session.UserId, cancel);
                    prefsData.Prefs = prefs;
                }
            }
        }

        public void FinishLoad(ICommonSession session)
        {
            // This is a separate step from the actual database load.
            // Sanitizing preferences requires play time info due to loadouts.
            // And play time info is loaded concurrently from the DB with preferences.
            var prefsData = _cachedPlayerPrefs[session.UserId];
            DebugTools.Assert(prefsData.Prefs != null);
            prefsData.Prefs = SanitizePreferences(session, prefsData.Prefs, _dependencies);

            prefsData.PrefsLoaded = true;

            var msg = new MsgPreferencesAndSettings();
            msg.Preferences = prefsData.Prefs;
            msg.Settings = new GameSettings
            {
                MaxCharacterSlots = MaxCharacterSlots
            };
            _netManager.ServerSendMessage(msg, session.Channel);

            // Frontier: notify other entities that your player data is loaded.
            if (session.AttachedEntity != null)
                _entityManager.EventBus.RaiseLocalEvent(session.AttachedEntity.Value, new PreferencesLoadedEvent(session, prefsData.Prefs));
        }

        public void OnClientDisconnected(ICommonSession session)
        {
            _cachedPlayerPrefs.Remove(session.UserId);
            WgDropCharges(session.UserId); // WOLFGATE(BankLedger): what was never saved is gone with the cached profile
        }

        public bool HavePreferencesLoaded(ICommonSession session)
        {
            return _cachedPlayerPrefs.ContainsKey(session.UserId);
        }


        /// <summary>
        /// Tries to get the preferences from the cache
        /// </summary>
        /// <param name="userId">User Id to get preferences for</param>
        /// <param name="playerPreferences">The user preferences if true, otherwise null</param>
        /// <returns>If preferences are not null</returns>
        public bool TryGetCachedPreferences(NetUserId userId,
            [NotNullWhen(true)] out PlayerPreferences? playerPreferences)
        {
            if (_cachedPlayerPrefs.TryGetValue(userId, out var prefs))
            {
                playerPreferences = prefs.Prefs;
                return prefs.Prefs != null;
            }

            playerPreferences = null;
            return false;
        }

        /// <summary>
        /// Retrieves preferences for the given username from storage.
        /// </summary>
        public PlayerPreferences GetPreferences(NetUserId userId)
        {
            var prefs = _cachedPlayerPrefs[userId].Prefs;
            if (prefs == null)
            {
                throw new InvalidOperationException("Preferences for this player have not loaded yet.");
            }

            return prefs;
        }

        /// <summary>
        /// Retrieves preferences for the given username from storage or returns null.
        /// </summary>
        public PlayerPreferences? GetPreferencesOrNull(NetUserId? userId)
        {
            if (userId == null)
                return null;

            if (_cachedPlayerPrefs.TryGetValue(userId.Value, out var pref))
                return pref.Prefs;
            return null;
        }

        private async Task<PlayerPreferences> GetOrCreatePreferencesAsync(NetUserId userId, CancellationToken cancel)
        {
            var prefs = await _db.GetPlayerPreferencesAsync(userId, cancel);
            if (prefs is null)
            {
                // WOLFGATE(Savings) START: the character a new account starts with is marked too
                // return await _db.InitPrefsAsync(userId, HumanoidCharacterProfile.Random(), cancel);
                var first = HumanoidCharacterProfile.Random().WithPersistentData([Content.Server._WG.Savings.WGStartingMoney.Mark()], [], []);
                // WOLFGATE END
                // WOLFGATE(SideServer) START: read back, as the balance may be one of another purse
                var wgFirst = await _db.InitPrefsAsync(userId, first, cancel);
                return _wgSide.IsSide ? await _db.GetPlayerPreferencesAsync(userId, cancel) ?? wgFirst : wgFirst;
                // WOLFGATE END
            }

            return prefs;
        }

        public async Task RefreshPreferencesAsync(ICommonSession session, CancellationToken cancel)
        {
            if (!_cachedPlayerPrefs.TryGetValue(session.UserId, out var prefsData))
                return;

            var loadTask = LoadPrefs();
            _cachedPlayerPrefs[session.UserId] = prefsData;

            await loadTask;
            return;

            async Task LoadPrefs()
            {
                // WOLFGATE(BioAugments) START: wait for transfers and discard reads overtaken by a newer profile
                await WaitForChemicalWrites(session.UserId, cancel);
                // WOLFGATE(SideServer): a balance still on its way to its old purse is read after it got there
                if (_wgSide.Active)
                    await _db.WaitForProfileSaves(session.UserId);
                var beforeRead = prefsData.Prefs;
                // WOLFGATE END
                var prefs = await _db.GetPlayerPreferencesAsync(session.UserId, cancel);
                // WOLFGATE(BioAugments) START: preserve a balance committed during the read
                // WOLFGATE(SideServer): unless what it has is a balance of the last round's money, which has to go
                if (!ReferenceEquals(beforeRead, prefsData.Prefs))
                {
                    if (WGHasOldMoney(prefsData.Prefs) && ReferenceEquals(_cachedPlayerPrefs.GetValueOrDefault(session.UserId), prefsData))
                        await LoadPrefs();
                    return;
                }
                // WOLFGATE END

                // WOLFGATE START: a player who left during the read, or hasn't loaded yet, has no play time to validate against
                // Nothing awaits this task, so the throw only ever reached the log. FinishLoad sends prefs when they do load.
                if (!_dependencies.Resolve<Content.Server.Players.PlayTimeTracking.PlayTimeTrackingManager>().TryGetTrackerTimes(session, out _))
                    return;
                // WOLFGATE END

                if (prefs != null)
                {
                    // WOLFGATE: sanitized here like FinishLoad does on login
                    // This path read the database straight into the client, so anything this build no longer has -
                    // a species from a branch that is not deployed, a removed job - reached the lobby raw and threw
                    // there.
                    prefs = SanitizePreferences(session, prefs, _dependencies);

                    prefsData.Prefs = prefs;
                    prefsData.WgReloads++; // WOLFGATE(LiveFixes): a failed bank change is no longer in what was read
                    prefsData.PrefsLoaded = true;

                    var msg = new MsgPreferencesAndSettings
                    {
                        Preferences = prefs,
                        Settings = new GameSettings
                        {
                            MaxCharacterSlots = MaxCharacterSlots
                        }
                    };

                    _netManager.ServerSendMessage(msg, session.Channel);
                }
            }
        }


        private PlayerPreferences SanitizePreferences(ICommonSession session, PlayerPreferences prefs, IDependencyCollection collection)
        {
            // Clean up preferences in case of changes to the game,
            // such as removed jobs still being selected.

            return new PlayerPreferences(prefs.Characters.Select(p =>
            {
                return new KeyValuePair<int, ICharacterProfile>(p.Key, p.Value.Validated(session, collection));
            }), prefs.SelectedCharacterIndex, prefs.AdminOOCColor);
        }

        public IEnumerable<KeyValuePair<NetUserId, ICharacterProfile>> GetSelectedProfilesForPlayers(
            List<NetUserId> usernames)
        {
            return usernames
                .Select(p => (_cachedPlayerPrefs[p].Prefs, p))
                .Where(p => p.Prefs != null)
                .Select(p => new KeyValuePair<NetUserId, ICharacterProfile>(p.p, p.Prefs!.SelectedCharacter));
        }

        internal static bool ShouldStorePrefs(LoginType loginType)
        {
            return loginType.HasStaticUserId();
        }

        private sealed class PlayerPrefData
        {
            public int WgReloads; // WOLFGATE(LiveFixes): how often the cache was read from the database again
            public bool PrefsLoaded;
            public PlayerPreferences? Prefs;
        }

        void IPostInjectInit.PostInject()
        {
            _userDb.AddOnLoadPlayer(LoadData);
            _userDb.AddOnFinishLoad(FinishLoad);
            _userDb.AddOnPlayerDisconnect(OnClientDisconnected);
        }
    }

    // Frontier: event for notifying that preferences for a particular player have loaded in.
    public sealed class PreferencesLoadedEvent : EntityEventArgs
    {
        public readonly ICommonSession Session;
        public readonly PlayerPreferences Prefs;

        public PreferencesLoadedEvent(ICommonSession session, PlayerPreferences prefs)
        {
            Session = session;
            Prefs = prefs;
        }
    }
    // End Frontier
}
