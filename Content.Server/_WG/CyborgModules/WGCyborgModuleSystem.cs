using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Augments;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.Shipyard;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Server.Preferences.Managers;
using Content.Server.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.BorgSkins;
using Content.Shared._WG.CyborgModules;
using Content.Shared._WG.ShipAi;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.CyborgModules;

/// <summary>
/// Fits the modules a character bought to the cyborg they spawn as, or that of the ship whose AI they start as, once it has
/// a type, and follows them through the shift. A module sold, destroyed, outside its cyborg at the end or in a dead one is gone from the character. Whoever
/// takes one sells it for half its price, but never owns it.
/// </summary>
public sealed partial class WGCyborgModuleSystem : EntitySystem
{
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private BorgSystem _borg = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WGAugmentSystem _augments = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private WGShipCyborgSystem _shipCyborgs = default!;

    /// <summary>The jobs whose cyborg gets its character's modules.</summary>
    private static readonly ProtoId<JobPrototype>[] Jobs = ["Borg", "TsfBorg", "PdvBorg", "WGViperBorg"];

    /// <summary>A character playing a cyborg or a ship's AI this round, and which of its modules went in.</summary>
    internal sealed class PlayedCyborg(EntityUid body)
    {
        /// <summary>What it spawned as: the cyborg, or the AI's brain.</summary>
        public readonly EntityUid Body = body;

        /// <summary>The cyborg that got its modules, null until one has.</summary>
        public EntityUid? Chassis;

        /// <summary>Whether it is a ship's AI.</summary>
        public bool Ai;

        public readonly HashSet<ProtoId<WGCyborgModulePrototype>> Fitted = new();

        /// <summary>In cryo: saved going in, and back in play only if it wakes.</summary>
        public bool Asleep;

        /// <summary>The modules that were in place when the ship their cyborg stood on was sold, and that cyborg. They don't go with it.</summary>
        public readonly Dictionary<ProtoId<WGCyborgModulePrototype>, EntityUid> Sold = new();
    }

    private readonly Dictionary<WGAugmentOwner, PlayedCyborg> _played = new();

    /// <summary>How often losses that couldn't be saved are tried again.</summary>
    private static readonly TimeSpan RetryEvery = TimeSpan.FromMinutes(1);

    /// <summary>Modules being taken off their character, until that is saved.</summary>
    private readonly HashSet<(WGAugmentOwner Owner, ProtoId<WGCyborgModulePrototype> Module)> _losing = new();

    /// <summary>Lost modules whose save failed. Kept into the next round if need be.</summary>
    private readonly Dictionary<WGAugmentOwner, HashSet<ProtoId<WGCyborgModulePrototype>>> _unsaved = new();

    private TimeSpan _nextRetry;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<WGCyborgModulesComponent, WGBorgSubtypeSelectedEvent>(OnTypeSelected);
        SubscribeLocalEvent<WGCyborgModulesComponent, CryosleepBeforeMindRemovedEvent>(OnCryosleep);
        SubscribeLocalEvent<WGCyborgModulesComponent, CryosleepWakeUpEvent>(OnWakeUp);
        SubscribeLocalEvent<WGCyborgModulePaidComponent, PriceCalculationEvent>(OnPrice);
        SubscribeLocalEvent<WGCyborgModulePaidComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGCyborgModulePaidComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<ShipSoldEvent>(OnShipSold);
        SubscribeLocalEvent<RoundEndedEvent>(_ => SaveAll());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _played.Clear());
    }

    public override void Update(float frameTime)
    {
        if (_unsaved.Count == 0 || _timing.CurTime < _nextRetry)
            return;

        _nextRetry = _timing.CurTime + RetryEvery;
        _ = RetryLosses();
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        var ai = args.JobId == WGShipAiRules.Job;
        // Selection is locked once a player joins, so the selected slot is the one that spawned.
        if (args.JobId is not { } job || !ai && Jobs.All(id => id.Id != job)
            || _preferences.GetPreferencesOrNull(args.Player.UserId) is not { SelectedCharacter: HumanoidCharacterProfile selected } prefs
            || selected.Name != args.Profile.Name)
            return;

        var owner = new WGAugmentOwner(args.Player.UserId, prefs.SelectedCharacterIndex);
        if (ai)
            TrackAi(args.Mob, owner);
        else
            Track(args.Mob, owner);
    }

    /// <summary>
    /// Notes who plays a cyborg, whose modules go in when it picks a type. The character's modules of an earlier cyborg are
    /// deleted wherever they are: it gets them again, and would leave a set behind with every death. Those of an AI stay in
    /// its ship's cyborg, and there is no second set.
    /// </summary>
    internal void Track(EntityUid chassis, WGAugmentOwner owner)
    {
        // After the end of the round nothing would settle them.
        if (_ticker.RunLevel == GameRunLevel.PostRound
            || !TryComp<BorgSwitchableTypeComponent>(chassis, out var type) || type.SelectedBorgType != null
            || HasComp<AiRemoteControllerComponent>(chassis))
            return;

        if (_played.TryGetValue(owner, out var before) && before is { Ai: true, Chassis: not null })
        {
            TellSpent(owner);
            return;
        }

        foreach (var (module, paid) in Marks(owner))
        {
            paid.User = null;
            Del(module);
        }

        _played[owner] = new PlayedCyborg(chassis);
        EnsureComp<WGCyborgModulesComponent>(chassis).Character = owner;
    }

    /// <summary>
    /// Notes who plays a ship's AI. Their modules go into the cyborg of its ship when they pick its type, unless a cyborg got
    /// them this shift already.
    /// </summary>
    internal void TrackAi(EntityUid brain, WGAugmentOwner owner)
    {
        if (_ticker.RunLevel == GameRunLevel.PostRound)
            return;

        if (_played.TryGetValue(owner, out var before) && before.Chassis != null)
        {
            TellSpent(owner);
            return;
        }

        _played[owner] = new PlayedCyborg(brain) { Ai = true };
        EnsureComp<WGCyborgModulesComponent>(brain).Character = owner;
    }

    private void TellSpent(WGAugmentOwner owner)
    {
        if (Cached(owner) is { CyborgModulesFitted.Count: > 0 })
            Tell(owner, Loc.GetString("wg-cyborg-modules-spent"));
    }

    // Raised once the type's own modules, slots and rules are set.
    private void OnTypeSelected(Entity<WGCyborgModulesComponent> ent, ref WGBorgSubtypeSelectedEvent args)
    {
        if (_played.TryGetValue(ent.Comp.Character, out var played) && played.Body == ent.Owner)
            Fill(ent, ent.Comp.Character, played);
    }

    /// <summary>
    /// Puts the modules of the player who started as a ship's AI into the ship's cyborg, whose type that AI has just picked.
    /// They add nothing to what the ship sells for.
    /// </summary>
    public void FillShipCyborg(EntityUid chassis)
    {
        if (CompOrNull<AiRemoteControllerComponent>(chassis)?.AiHolder is not { } brain
            || !TryComp<WGCyborgModulesComponent>(brain, out var comp)
            || !_played.TryGetValue(comp.Character, out var played) || played.Body != brain)
            return;

        Fill(chassis, comp.Character, played);
        if (played.Chassis != chassis)
            return;

        // The cyborg may go into cryo with its AI in it.
        EnsureComp<WGCyborgModulesComponent>(chassis).Character = comp.Character;
        foreach (var (module, _) in Marks(comp.Character))
            _shipCyborgs.Unprice(module, chassis);
    }

    /// <summary>Puts a character's modules in a cyborg that has a type, once.</summary>
    private void Fill(EntityUid uid, WGAugmentOwner owner, PlayedCyborg played)
    {
        if (played.Chassis != null || !TryComp<BorgChassisComponent>(uid, out var chassis)
            || !_proto.TryIndex(CompOrNull<BorgSwitchableTypeComponent>(uid)?.SelectedBorgType, out var type)
            || Cached(owner) is not { CyborgModulesFitted.Count: > 0 } profile)
            return;

        played.Chassis = uid;
        var left = new List<string>();
        var going = profile.CyborgModulesFitted.Where(id => !IsLosing(owner, id)).ToList();
        foreach (var (module, fit) in WGCyborgModuleRules.Evaluate(type, going, _proto, _factory))
        {
            var reason = fit;
            if (fit == WGCyborgModuleFit.Fits)
            {
                if (Put((uid, chassis), module) is { } fitted)
                {
                    var paid = EnsureComp<WGCyborgModulePaidComponent>(fitted);
                    paid.Module = module.ID;
                    paid.User = owner.User;
                    paid.Slot = owner.Slot;
                    paid.Chassis = uid;
                    paid.Free = profile.CyborgModulesFree.Contains(module.ID);
                    played.Fitted.Add(module.ID);
                    continue;
                }

                reason = WGCyborgModuleFit.WrongType;
            }

            left.Add(Loc.GetString("wg-cyborg-modules-left-entry",
                ("module", Loc.GetString(module.Name)),
                ("reason", Reason(reason))));
        }

        if (left.Count > 0)
            Tell(owner, Loc.GetString("wg-cyborg-modules-left", ("modules", string.Join(", ", left))));
    }

    /// <summary>Why a module doesn't fit, in a word or two.</summary>
    public string Reason(WGCyborgModuleFit fit)
    {
        return Loc.GetString("wg-cyborg-modules-fit-" + fit.ToString().ToLowerInvariant());
    }

    /// <summary>Puts a new module in a cyborg, in place of the standard one it replaces; null if the cyborg refuses it.</summary>
    private EntityUid? Put(Entity<BorgChassisComponent> chassis, WGCyborgModulePrototype module)
    {
        EntityUid? replaced = null;
        foreach (var installed in chassis.Comp.ModuleContainer.ContainedEntities)
        {
            if (module.Replaces is { } old && Prototype(installed)?.ID == old.Id && !HasComp<WGCyborgModulePaidComponent>(installed))
                replaced = installed;
        }

        if (replaced is { } removed)
            _containers.Remove(removed, chassis.Comp.ModuleContainer, force: true);

        var added = SpawnAtPosition(module.Module, Transform(chassis).Coordinates);
        if (_borg.CanInsertModule(chassis, added, chassis.Comp))
        {
            _borg.InsertModule(chassis, added);
            if (replaced is { } spare)
                Del(spare);
            return added;
        }

        Log.Warning($"{ToPrettyString(chassis)} refused the start module {module.ID}.");
        Del(added);
        if (replaced is { } kept)
            _borg.InsertModule(chassis, kept);
        return null;
    }

    /// <summary>Whether a bought module is in the cyborg it was fitted to, or in one its owner plays.</summary>
    private bool IsHome(EntityUid module, WGCyborgModulePaidComponent paid, out EntityUid chassis)
    {
        chassis = default;
        if (!_containers.TryGetContainingContainer((module, null, null), out var container)
            || !TryComp<BorgChassisComponent>(container.Owner, out var borg)
            || container.ID != borg.ModuleContainerId)
            return false;

        chassis = container.Owner;
        if (chassis == paid.Chassis)
            return true;
        if (paid.User is not { } user)
            return false;

        // An AI plays every cyborg it has driven, also from its core.
        return _mind.TryGetMind(chassis, out _, out var mind) && mind.UserId == user
               || CompOrNull<WGAiRemoteLinkComponent>(chassis)?.Ai is { } ai
               && CompOrNull<WGCyborgModulesComponent>(ai)?.Character == new WGAugmentOwner(user, paid.Slot);
    }

    /// <summary>
    /// Whether a bought module is where its character keeps it: in its cyborg, which is alive and has nobody else in it.
    /// </summary>
    private bool IsSafe(EntityUid module, WGCyborgModulePaidComponent paid)
    {
        return IsHome(module, paid, out var chassis) && !TerminatingOrDeleted(chassis) && !_mobState.IsDead(chassis)
               && (!_mind.TryGetMind(chassis, out _, out var mind) || mind.UserId == paid.User);
    }

    /// <summary>
    /// A bought module outside its cyborg sells for half its price on top of what any module is worth, unless it was free or
    /// its character has been saved as owning it.
    /// </summary>
    private void OnPrice(Entity<WGCyborgModulePaidComponent> ent, ref PriceCalculationEvent args)
    {
        if (!ent.Comp.Free && !ent.Comp.Settled && !IsHome(ent, ent.Comp, out _) && _proto.TryIndex(ent.Comp.Module, out var module))
            args.Price += WGCyborgModuleRules.Refund(module);
    }

    private void OnRemoved(Entity<WGCyborgModulePaidComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (ent.Comp.User is not { } user || ent.Comp.Settled || _ticker.RunLevel != GameRunLevel.InRound || TerminatingOrDeleted(ent)
            || TerminatingOrDeleted(args.Container.Owner)
            || !TryComp<BorgChassisComponent>(args.Container.Owner, out var chassis)
            || args.Container.ID != chassis.ModuleContainerId)
            return;

        Tell(new WGAugmentOwner(user, ent.Comp.Slot), Loc.GetString("wg-cyborg-modules-removed", ("module", ModuleName(ent.Comp.Module))));
    }

    /// <summary>
    /// A module sold or destroyed outside its cyborg is lost at once. One that goes with its cyborg is settled at the end
    /// of the shift, and the end of the round deletes everything.
    /// </summary>
    private void OnTerminating(Entity<WGCyborgModulePaidComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_ticker.RunLevel == GameRunLevel.InRound)
            LoseDestroyed(ent);
    }

    /// <returns>The profile save, or null if the module was nobody's or goes with its cyborg.</returns>
    internal Task? LoseDestroyed(Entity<WGCyborgModulePaidComponent> ent)
    {
        if (ent.Comp.User is not { } user || ent.Comp.Settled || IsHome(ent, ent.Comp, out _))
            return null;

        ent.Comp.User = null;
        return Lose(new WGAugmentOwner(user, ent.Comp.Slot), [ent.Comp.Module], "wg-cyborg-modules-destroyed");
    }

    private void OnCryosleep(Entity<WGCyborgModulesComponent> ent, ref CryosleepBeforeMindRemovedEvent args)
    {
        if (!_played.TryGetValue(ent.Comp.Character, out var played) || played.Chassis != ent.Owner && played.Body != ent.Owner || played.Asleep)
            return;

        Save(ent.Comp.Character, played);
        played.Asleep = true;
    }

    private void OnWakeUp(Entity<WGCyborgModulesComponent> ent, ref CryosleepWakeUpEvent args)
    {
        if (_played.TryGetValue(ent.Comp.Character, out var played) && (played.Chassis == ent.Owner || played.Body == ent.Owner))
        {
            // Back in play, so what happens to its modules counts again.
            played.Asleep = false;
            foreach (var (_, paid) in Marks(ent.Comp.Character))
                paid.Settled = false;
        }
    }

    /// <summary>
    /// A sold ship takes a cyborg nobody is in with it. The modules in it aren't paid for, so its character keeps them, and
    /// what is taken out before the hull is gone is no loot.
    /// </summary>
    private void OnShipSold(ref ShipSoldEvent args)
    {
        foreach (var (owner, played) in _played)
        {
            if (played.Asleep)
                continue;

            foreach (var (module, paid) in Marks(owner))
            {
                // An AI may have put it in another cyborg of its own than the one it was fitted to.
                if (Transform(module).GridUid != args.Shuttle || !IsSafe(module, paid) || !IsHome(module, paid, out var chassis))
                    continue;

                played.Sold[paid.Module] = chassis;
                paid.Settled = true;
            }
        }
    }

    /// <summary>Whether a module went with a sold ship, whose character keeps it.</summary>
    private bool WentWithShip(PlayedCyborg played, ProtoId<WGCyborgModulePrototype> id)
    {
        return played.Sold.TryGetValue(id, out var chassis) && TerminatingOrDeleted(chassis);
    }

    /// <summary>Settles every cyborg in play at the end of the round. One asleep in cryo was saved going in.</summary>
    internal Task SaveAll()
    {
        var saves = new List<Task> { RetryLosses() };
        foreach (var (owner, played) in _played.ToList())
        {
            if (!played.Asleep && Save(owner, played) is { } save)
                saves.Add(save);
        }

        _played.Clear();
        return Task.WhenAll(saves);
    }

    /// <summary>
    /// Takes the modules off a character that aren't in its living cyborg now, or that are in somebody else's hands with it.
    /// One it bought or switched on after the cyborg got its modules was never there to lose.
    /// </summary>
    /// <returns>The profile save, or null if nothing was lost.</returns>
    internal Task? Save(WGAugmentOwner owner, PlayedCyborg played)
    {
        var lost = played.Fitted.ToHashSet();
        foreach (var (module, paid) in Marks(owner))
        {
            if (IsSafe(module, paid))
            {
                lost.Remove(paid.Module);
                paid.Settled = true;
            }
            else
            {
                paid.User = null;
            }
        }

        lost.RemoveWhere(id => WentWithShip(played, id));
        return lost.Count == 0 ? null : Lose(owner, lost, "wg-cyborg-modules-lost");
    }

    /// <summary>
    /// Whether a module can be sold in the creator; its hardware is an ordinary module then. One that is outside its cyborg,
    /// in a dead one or gone can't be this shift, and its player is told so.
    /// </summary>
    internal bool TrySell(WGAugmentOwner owner, ProtoId<WGCyborgModulePrototype> id)
    {
        var played = _played.GetValueOrDefault(owner);
        // One in cryo was saved going in. One that never went into a cyborg this round has no hardware.
        var free = !IsLosing(owner, id) && (played == null || played.Asleep || !played.Fitted.Contains(id) || WentWithShip(played, id));
        foreach (var (module, paid) in Marks(owner))
        {
            free |= paid.Module == id && !IsLosing(owner, id) && IsSafe(module, paid);
        }

        if (!free)
        {
            Tell(owner, Loc.GetString("wg-cyborg-modules-not-sold", ("module", ModuleName(id))));
            return false;
        }

        Forget(owner, id);
        return true;
    }

    /// <summary>The modules in the world that are marked as a character's.</summary>
    private List<(EntityUid Module, WGCyborgModulePaidComponent Paid)> Marks(WGAugmentOwner owner)
    {
        var marks = new List<(EntityUid, WGCyborgModulePaidComponent)>();
        var query = AllEntityQuery<WGCyborgModulePaidComponent>();
        while (query.MoveNext(out var uid, out var paid))
        {
            if (paid.User == owner.User && paid.Slot == owner.Slot)
                marks.Add((uid, paid));
        }

        return marks;
    }

    /// <summary>
    /// Whether a module is being taken off its character. Until that is saved it can't be sold, bought again or fitted.
    /// </summary>
    internal bool IsLosing(WGAugmentOwner owner, ProtoId<WGCyborgModulePrototype> id)
    {
        return _losing.Contains((owner, id));
    }

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    /// <summary>Takes modules off a character, online or not, and tells its player. If that can't be saved, it is tried again.</summary>
    /// <param name="again">Whether an earlier try failed.</param>
    internal async Task Lose(WGAugmentOwner owner, IReadOnlyCollection<ProtoId<WGCyborgModulePrototype>> modules, LocId message, bool again = false)
    {
        if (_played.TryGetValue(owner, out var played))
            played.Fitted.ExceptWith(modules);

        // What becomes of a module on a side server is over with the round.
        if (_side.IsSide)
            return;

        // The write may have to wait for others, and nobody may sell them meanwhile.
        var losing = modules.Select(module => (owner, module)).ToList();
        _losing.UnionWith(losing);
        var lost = new List<ProtoId<WGCyborgModulePrototype>>();
        var name = string.Empty;
        var saved = await Edit(owner, profile =>
        {
            name = profile.Name;
            lost = profile.CyborgModules.Intersect(modules).ToList();
            if (lost.Count > 0)
                return profile.WithCyborgModules(profile.CyborgModules.Except(lost), profile.CyborgModulesFitted);

            // Gone from the profile in use already, but the failed save may have left it in the stored one.
            return again ? new HumanoidCharacterProfile(profile) : null;
        });

        if (saved == WGCyborgModuleSave.Failed)
        {
            if (!_unsaved.TryGetValue(owner, out var unsaved))
                _unsaved[owner] = unsaved = new();

            unsaved.UnionWith(modules);
            _nextRetry = _timing.CurTime + RetryEvery;
            return;
        }

        _losing.ExceptWith(losing);
        if (lost.Count == 0)
            return;

        Log.Info($"{name} of user {owner.User} lost cyborg modules ({message}): {string.Join(", ", lost)}.");
        Tell(owner, Loc.GetString(message, ("name", name), ("modules", string.Join(", ", lost.Select(ModuleName)))));
    }

    /// <summary>Tries the losses again that couldn't be saved. One that fails again is kept for the next time.</summary>
    private Task RetryLosses()
    {
        var unsaved = _unsaved.ToList();
        _unsaved.Clear();
        return Task.WhenAll(unsaved.Select(entry => Lose(entry.Key, entry.Value, "wg-cyborg-modules-lost", again: true)).ToList());
    }

    /// <summary>
    /// Changes a character's profile, online or not, after the writes the augments queued for its player. The change is
    /// made to the profile as it is when its turn comes, so none is lost to another; null leaves it alone.
    /// </summary>
    private async Task<WGCyborgModuleSave> Edit(WGAugmentOwner owner, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        var saved = WGCyborgModuleSave.Failed;
        await _augments.QueueProfileWrite(owner.User, async () => saved = await _preferences.EditCyborgModules(owner.User, owner.Slot, edit));
        return saved;
    }

    private HumanoidCharacterProfile? Cached(WGAugmentOwner owner)
    {
        return _preferences.GetPreferencesOrNull(owner.User)?.Characters.GetValueOrDefault(owner.Slot) as HumanoidCharacterProfile;
    }

    private string ModuleName(ProtoId<WGCyborgModulePrototype> id)
    {
        return _proto.TryIndex(id, out var module) ? Loc.GetString(module.Name) : id.Id;
    }

    private void Tell(WGAugmentOwner owner, string message)
    {
        if (_players.TryGetSessionById(owner.User, out var session))
            _chat.DispatchServerMessage(session, message);
    }
}
