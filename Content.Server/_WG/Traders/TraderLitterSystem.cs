using System.Linq;
using System.Numerics;
using Content.Server._NF.Shipyard.Components;
using Content.Server._WG.Contracts;
using Content.Server._WG.Cyborgs;
using Content.Server.Access.Components;
using Content.Server.Chat.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Traders;
using Content.Shared.Access.Components;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Clothing.Components;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Content.Shared.Store.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Traders;

/// <summary>
/// Clears what customers leave lying by a trader: receipts, and the ID cards and PDAs of NPCs. An NPC's card dropped
/// anywhere else goes once no player has been near it for a while. Only marked items that lie loose are looked at.
/// </summary>
public sealed partial class TraderLitterSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGBorgIdCardServerSystem _borgCards = default!;

    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(10);

    /// <summary>Least time between two of a trader's clearing emotes.</summary>
    private static readonly TimeSpan EmoteInterval = TimeSpan.FromMinutes(1);

    /// <summary>Tiles from a trader that count as his counter.</summary>
    private const float CounterRange = 3f;

    /// <summary>Tiles a player sees a dropped card from.</summary>
    private const float SightRange = 16f;

    private static readonly SoundSpecifier ClearSound = new SoundPathSpecifier("/Audio/Effects/trashbag1.ogg",
        AudioParams.Default.WithVolume(-6f));

    /// <summary>Has the syndicate's access, so it is never treated as litter.</summary>
    private static readonly EntProtoId SyndicateCard = "SyndicateIDCard";

    /// <summary>Marked items lying about, outside any container.</summary>
    private readonly HashSet<EntityUid> _loose = new();

    private readonly List<(EntityUid Uid, MapCoordinates Position)> _traders = new();
    private readonly List<MapCoordinates> _players = new();
    private readonly HashSet<EntityUid> _warning = new();
    private readonly HashSet<EntityUid> _clearing = new();
    private readonly Dictionary<EntityUid, TimeSpan> _nextWarning = new();
    private readonly Dictionary<EntityUid, TimeSpan> _nextEmote = new();

    private TimeSpan _nextSweep;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LoadoutComponent, StartingGearEquippedEvent>(OnGearEquipped);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGBorgIdCardComponent, EntGotRemovedFromContainerMessage>(OnBorgCardRemoved);
        SubscribeLocalEvent<ShuttleDeedComponent, ComponentShutdown>(OnDeedShutdown);

        SubscribeLocalEvent<TraderLitterComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<TraderLitterComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<TraderLitterComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<TraderLitterComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TraderComponent, ComponentRemove>(OnTraderRemoved);
    }

    #region Marking

    /// <summary>Marks a receipt a trader has just printed.</summary>
    public void MarkReceipt(EntityUid receipt)
    {
        var litter = EnsureComp<TraderLitterComponent>(receipt);
        litter.Kind = TraderLitterKind.Receipt;
        PutDown((receipt, litter));
    }

    /// <summary>Marks the ID cards and PDAs an NPC wears or holds as made for it.</summary>
    public void MarkGear(EntityUid npc)
    {
        if (HasComp<ActorComponent>(npc))
            return;

        foreach (var item in _inventory.GetHandOrInventoryEntities(npc).ToList())
        {
            if (TryComp<PdaComponent>(item, out var pda))
            {
                var litter = Mark(item, npc, TraderLitterKind.NpcPda);
                litter.Stock.Clear();
                foreach (var content in Contents(item))
                    litter.Stock.Add(content);

                if (pda.ContainedId is { } contained)
                    MarkCard(contained, npc);
            }
            else
            {
                MarkCard(item, npc);
            }
        }
    }

    private void MarkCard(EntityUid card, EntityUid npc)
    {
        if (HasComp<IdCardComponent>(card) && !HasComp<AgentIDCardComponent>(card) && Prototype(card)?.ID != SyndicateCard.Id)
            Mark(card, npc, TraderLitterKind.NpcCard);
    }

    private TraderLitterComponent Mark(EntityUid item, EntityUid npc, TraderLitterKind kind)
    {
        var litter = EnsureComp<TraderLitterComponent>(item);
        litter.Kind = kind;
        litter.Wearer = npc;
        if (!_container.IsEntityInContainer(item))
            PutDown((item, litter));

        return litter;
    }

    /// <summary>Mobs dressed by their prototype are NPCs and corpses; a player's body gets its gear another way.</summary>
    private void OnGearEquipped(Entity<LoadoutComponent> ent, ref StartingGearEquippedEvent args)
    {
        MarkGear(ent);
    }

    /// <summary>
    /// Marks an unused cyborg card that leaves a hand, module or chassis. It is litter only once the module it came with is
    /// gone, as after its cyborg was sold with a ship.
    /// </summary>
    private void OnBorgCardRemoved(Entity<WGBorgIdCardComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (TerminatingOrDeleted(ent) || HasComp<TraderLitterComponent>(ent) || !_borgCards.IsBlank(ent))
            return;

        var litter = EnsureComp<TraderLitterComponent>(ent);
        litter.Kind = TraderLitterKind.NpcCard;
        PutDown((ent.Owner, litter));
    }

    /// <summary>A player who takes a body over, as a ghost role does, owns the card it was made with.</summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(args.Entity).ToList())
        {
            if (TryComp<PdaComponent>(item, out var pda) && pda.ContainedId is { } contained)
                Release(contained, args.Entity);

            Release(item, args.Entity);
        }
    }

    private void Release(EntityUid item, EntityUid wearer)
    {
        if (TryComp<TraderLitterComponent>(item, out var litter) && litter.Wearer == wearer)
            RemComp(item, litter);
    }

    /// <summary>A card that has held a ship's deed is a player's from then on.</summary>
    private void OnDeedShutdown(Entity<ShuttleDeedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<TraderLitterComponent>(ent);
    }

    #endregion

    #region Tracking

    private void OnInserted(Entity<TraderLitterComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        _loose.Remove(ent);
    }

    private void OnRemoved(Entity<TraderLitterComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (!TerminatingOrDeleted(ent))
            PutDown(ent);
    }

    /// <summary>A loose item that changes grid, as when the ship it lay on is sold, starts its time again.</summary>
    private void OnParentChanged(Entity<TraderLitterComponent> ent, ref EntParentChangedMessage args)
    {
        if (_loose.Contains(ent) && !TerminatingOrDeleted(ent))
            PutDown(ent);
    }

    private void OnShutdown(Entity<TraderLitterComponent> ent, ref ComponentShutdown args)
    {
        _loose.Remove(ent);
    }

    private void OnTraderRemoved(Entity<TraderComponent> ent, ref ComponentRemove args)
    {
        _nextWarning.Remove(ent);
        _nextEmote.Remove(ent);
    }

    private void PutDown(Entity<TraderLitterComponent> ent)
    {
        var litter = ent.Comp;
        litter.LooseSince = _timing.CurTime;
        litter.Trader = null;
        _loose.Add(ent);

        if (litter.Issued || !TryComp<IdCardComponent>(ent, out var card))
            return;

        litter.Issued = true;
        litter.IssuedName = card.FullName;
        litter.IssuedJob = card.LocalizedJobTitle;
    }

    #endregion

    #region Clearing

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextSweep)
            return;

        _nextSweep = _timing.CurTime + SweepInterval;
        Sweep();
    }

    /// <summary>Goes through the loose items once and clears those whose time is up.</summary>
    public void Sweep()
    {
        if (_loose.Count == 0)
            return;

        var now = _timing.CurTime;
        var litterTime = TimeSpan.FromSeconds(_cfg.GetCVar(TraderCVars.LitterTime));
        var cardTime = TimeSpan.FromSeconds(_cfg.GetCVar(TraderCVars.NpcCardTime));
        FindPeople();

        foreach (var uid in _loose.ToList())
        {
            if (!TryComp<TraderLitterComponent>(uid, out var litter) || _container.IsEntityInContainer(uid))
            {
                _loose.Remove(uid);
                continue;
            }

            if (Paused(uid) || EntityManager.IsQueuedForDeletion(uid) || !IsLitter((uid, litter)))
                continue;

            var position = _transform.GetMapCoordinates(uid);
            if (NearestTrader(position) is { } trader)
            {
                if (litterTime <= TimeSpan.Zero)
                    continue;

                // It was brought here some other way than by hand, or he walked up to it.
                if (litter.Trader != trader)
                {
                    litter.Trader = trader;
                    if (now - litter.LooseSince > SweepInterval)
                        litter.LooseSince = now;
                }

                if (litter.Kind != TraderLitterKind.Receipt && !litter.Warned)
                {
                    litter.Warned = true;
                    _warning.Add(trader);
                }

                if (now - litter.LooseSince < litterTime)
                    continue;

                _clearing.Add(trader);
                QueueDel(uid);
                continue;
            }

            litter.Trader = null;
            if (litter.Kind != TraderLitterKind.NpcCard || cardTime <= TimeSpan.Zero)
                continue;

            if (_players.Any(player => InRange(player, position, SightRange)))
                litter.LooseSince = now;
            else if (now - litter.LooseSince >= cardTime)
                QueueDel(uid);
        }

        foreach (var trader in _warning)
        {
            if (_nextWarning.TryGetValue(trader, out var next) && now < next)
                continue;

            _nextWarning[trader] = now + litterTime;
            _chat.TrySendInGameICMessage(trader, Loc.GetString("trader-litter-card-warning"), InGameICChatType.Speak, false);
        }

        foreach (var trader in _clearing)
        {
            _audio.PlayPvs(ClearSound, trader);
            if (_nextEmote.TryGetValue(trader, out var next) && now < next)
                continue;

            _nextEmote[trader] = now + EmoteInterval;
            _chat.TrySendInGameICMessage(trader, Loc.GetString("trader-litter-clear-emote"), InGameICChatType.Emote, true);
        }

        _warning.Clear();
        _clearing.Clear();
    }

    /// <summary>Notes where the traders on their feet and the living players are.</summary>
    private void FindPeople()
    {
        _traders.Clear();
        var traders = EntityQueryEnumerator<TraderComponent>();
        while (traders.MoveNext(out var uid, out var trader))
        {
            if (!trader.Killable || !_mobState.IsIncapacitated(uid))
                _traders.Add((uid, _transform.GetMapCoordinates(uid)));
        }

        _players.Clear();
        var players = EntityQueryEnumerator<ActorComponent>();
        while (players.MoveNext(out var uid, out _))
        {
            if (!HasComp<GhostComponent>(uid))
                _players.Add(_transform.GetMapCoordinates(uid));
        }
    }

    private EntityUid? NearestTrader(MapCoordinates position)
    {
        EntityUid? nearest = null;
        var best = CounterRange * CounterRange;
        foreach (var (uid, at) in _traders)
        {
            if (at.MapId != position.MapId)
                continue;

            var distance = Vector2.DistanceSquared(at.Position, position.Position);
            if (distance > best)
                continue;

            best = distance;
            nearest = uid;
        }

        return nearest;
    }

    private static bool InRange(MapCoordinates a, MapCoordinates b, float range)
    {
        return a.MapId == b.MapId && Vector2.DistanceSquared(a.Position, b.Position) <= range * range;
    }

    /// <summary>Whether nobody can miss a marked item.</summary>
    private bool IsLitter(Entity<TraderLitterComponent> ent)
    {
        return ent.Comp.Kind switch
        {
            TraderLitterKind.Receipt => true,
            TraderLitterKind.NpcCard => IsSpareCard(ent),
            _ => IsSparePda(ent),
        };
    }

    /// <summary>An NPC's card that no player has claimed, renamed or put anything on.</summary>
    private bool IsSpareCard(EntityUid uid)
    {
        if (!TryComp<TraderLitterComponent>(uid, out var litter) || litter.Kind != TraderLitterKind.NpcCard
            || !TryComp<IdCardComponent>(uid, out var card))
            return false;

        if (HasComp<IdCardOwnerComponent>(uid) || HasComp<ShuttleDeedComponent>(uid) || HasComp<ShipyardVoucherComponent>(uid)
            || HasComp<WGContractItemComponent>(uid)
            || HasComp<WGBorgIdCardComponent>(uid) && !_borgCards.IsAbandonedBlank(uid))
            return false;

        return !litter.Issued || card.FullName == litter.IssuedName && card.LocalizedJobTitle == litter.IssuedJob;
    }

    /// <summary>An NPC's PDA with nothing in it but what it was made with, and nothing left to spend.</summary>
    private bool IsSparePda(Entity<TraderLitterComponent> ent)
    {
        if (HasComp<WGContractItemComponent>(ent)
            || TryComp<StoreComponent>(ent, out var store) && store.Balance.Values.Any(amount => amount > 0))
            return false;

        foreach (var content in Contents(ent))
        {
            if (HasComp<IdCardComponent>(content) ? !IsSpareCard(content) : !ent.Comp.Stock.Contains(content))
                return false;
        }

        return true;
    }

    /// <summary>Everything directly inside a PDA except its actions.</summary>
    private IEnumerable<EntityUid> Contents(EntityUid pda)
    {
        foreach (var container in _container.GetAllContainers(pda))
        {
            if (container.ID == ActionsContainerComponent.ContainerId)
                continue;

            foreach (var content in container.ContainedEntities)
                yield return content;
        }
    }

    #endregion
}
