using System.Globalization;
using System.Linq;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Encounters;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Mobs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Bonuses, twists, rival buyers and sighting-based searches.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Share of a search circle's radius the target may lie from its middle.</summary>
    private const float ClueSpread = 0.6f;

    /// <summary>Metres from the target at which the crew has found it, whatever the search circle says.</summary>
    private const float ClueFoundRange = 1500f;

    /// <summary>Contracts a crew signs after a complication fired on one of theirs before another can roll.</summary>
    private const int TwistRest = 3;

    /// <summary>How many more contracts each player's crew signs before a complication can roll again.</summary>
    private readonly Dictionary<NetUserId, int> _twistRest = new();

    /// <summary>Sets up what a contract carries once taken: rolls its complication, finds its rival's station and starts its search.</summary>
    private void StartDepth(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        // No complications back to back: a crew that just had one gets a rest, counted down by whichever of them signs.
        // Any member resting counts, so one who joined the crew after the complication rests with it too.
        var crew = contract.User is { } signer ? _crews.CrewMembers(signer) : Array.Empty<NetUserId>();
        var resting = crew.Any(m => _twistRest.TryGetValue(m, out var rest) && rest > 0);
        if (resting)
        {
            foreach (var member in crew)
            {
                if (_twistRest.TryGetValue(member, out var left) && --left > 0)
                    _twistRest[member] = left;
                else
                    _twistRest.Remove(member);
            }
        }

        for (var i = 0; i < proto.Twists.Count && !resting; i++)
        {
            if (!_random.Prob(Math.Clamp(proto.Twists[i].Chance, 0f, 1f)))
                continue;

            contract.Twist = i;
            break;
        }

        // A crewmate already dead when the work began does not cost the crew its no-deaths bonus.
        contract.CrewDied = false;
        contract.DeadAtStart.Clear();
        contract.DeadAtStart.UnionWith(CrewMembers(contract).Where(b => _mobState.IsDead(b)));
        StartStageDepth(contract);
    }

    /// <summary>What each stage starts afresh: the rival's station for its delivery, and the search for its target.</summary>
    private void StartStageDepth(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        // Not for world hand-ins, and only on a staged contract's last stage.
        if (proto.Rival is { } rival && !StagesLeft(contract) && SingleDelivery(contract) && TurnInWorld(contract) == null
            && ContractorHomes().TryGetValue(rival.Contractor, out var station) && station != contract.Destination)
            contract.RivalStation = station;

        if (proto.Clues is { } clues && Objective(contract) is WGContractBounty or WGContractPicket or WGContractRecovery
            && TrueSpot(contract) is { } target)
        {
            contract.ClueRadius = clues.Radius;
            contract.ClueCentre = Around(target, clues.Radius);
            contract.NextClue = _timing.CurTime + TimeSpan.FromMinutes(clues.Every);
        }
    }

    /// <summary>Whether its cargo is one delivery, which can go to the rival whole: one crate, one parcel or one recovered item.</summary>
    private bool SingleDelivery(WGContract contract)
    {
        return Objective(contract) switch
        {
            WGContractSupply => true,
            WGContractCourier => contract.Count == 1,
            WGContractRecovery => contract.Items.Count == 1,
            _ => false,
        };
    }

    /// <summary>Every check while it runs: bonuses lost, its complication's trigger, the next sighting and a sale to the rival.</summary>
    private void CheckDepth(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        if (proto.Bonuses.Count > 0)
            TrackBonuses(contract, proto);

        if (contract.Twist is { } twist && !contract.TwistFired && twist < proto.Twists.Count)
            TryTwist(contract, proto, proto.Twists[twist]);

        if (contract.ClueCentre != null && proto.Clues is { } clues)
            NextSighting(contract, clues);

        if (contract.RivalStation != null)
            TrySellToRival(contract, proto);
    }

    /// <summary>Lets the ships of a fired ambush go once the contract is over, as a picket's raiders do.</summary>
    private void CleanupDepth(WGContract contract)
    {
        if (contract.TwistEncounter is { } ambush && !TerminatingOrDeleted(ambush))
            _encounters.Resolve(ambush, WGEncounterResolution.Completed);

        contract.TwistEncounter = null;
    }

    #region Bonuses

    /// <summary>A crew death loses the no-deaths bonus at once; one dead at the start counts from revival.</summary>
    private void OnCrewDied(MobStateChangedEvent ev)
    {
        if (ev.NewMobState != MobState.Dead)
        {
            if (ev.OldMobState == MobState.Dead)
            {
                foreach (var contract in _contracts.Values)
                {
                    contract.DeadAtStart.Remove(ev.Target);
                }
            }

            return;
        }

        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGContractStatus.Active || contract.CrewDied || contract.DeadAtStart.Contains(ev.Target)
                || !_proto.Index(contract.Prototype).Bonuses.Any(b => b is WGContractBonusNoDeaths)
                || !CrewMembers(contract).Contains(ev.Target))
                continue;

            contract.CrewDied = true;
            _dirty = true;
        }
    }

    /// <summary>Marks the no-deaths and intact-cargo bonuses lost once a crew member is dead or the cargo damaged.</summary>
    private void TrackBonuses(WGContract contract, WGContractPrototype proto)
    {
        if (!contract.CrewDied && proto.Bonuses.Any(b => b is WGContractBonusNoDeaths)
            && CrewMembers(contract).Any(b => !contract.DeadAtStart.Contains(b) && _mobState.IsDead(b)))
        {
            contract.CrewDied = true;
            _dirty = true;
        }

        if (!contract.CargoDamaged && proto.Bonuses.Any(b => b is WGContractBonusIntact)
            && contract.Items.Any(i => !TerminatingOrDeleted(i) && TryComp<DamageableComponent>(i, out var damage) && damage.TotalDamage > 0))
        {
            contract.CargoDamaged = true;
            _dirty = true;
        }
    }

    /// <summary>The bodies of the holder's crew in the round, the dead among them.</summary>
    private List<EntityUid> CrewMembers(WGContract contract)
    {
        if (contract.User is not { } user)
            return new List<EntityUid>();

        var bodies = _crews.CrewInRound(user).Select(m => m.Body).ToList();
        if (MobOf(new WGContractHolder(user, contract.Character)) is { } holder && !bodies.Contains(holder))
            bodies.Add(holder);

        return bodies.Where(b => !TerminatingOrDeleted(b)).ToList();
    }

    /// <summary>Whether a bonus can no longer be met.</summary>
    private bool BonusLost(WGContract contract, WGContractBonus bonus)
    {
        return bonus switch
        {
            WGContractBonusFast fast => _timing.CurTime - contract.Accepted > contract.Duration * fast.Share,
            WGContractBonusNoDeaths => contract.CrewDied,
            WGContractBonusIntact => contract.CargoDamaged,
            _ => true,
        };
    }

    /// <summary>Settles a completed contract's bonuses and complication: the share of the reward they add.</summary>
    private float SettleDepth(WGContract contract, WGContractPrototype proto)
    {
        TrackBonuses(contract, proto);
        var share = 0f;
        for (var i = 0; i < proto.Bonuses.Count; i++)
        {
            if (BonusLost(contract, proto.Bonuses[i]))
                continue;

            contract.BonusesMet.Add(i);
            share += proto.Bonuses[i].Pay;
        }

        if (contract.TwistFired && contract.Twist is { } twist && twist < proto.Twists.Count)
            share += proto.Twists[twist].Pay;

        return share;
    }

    /// <summary>A bonus as the board and the holder read it: what it asks and what it adds.</summary>
    private string BonusText(WGContract contract, WGContractBonus bonus)
    {
        var percent = Percent(bonus.Pay);
        return bonus switch
        {
            WGContractBonusFast fast => Loc.GetString("wg-contract-bonus-fast",
                ("minutes", (int) Math.Ceiling(contract.Duration.TotalMinutes * fast.Share)), ("percent", percent)),
            WGContractBonusNoDeaths => Loc.GetString("wg-contract-bonus-no-deaths", ("percent", percent)),
            WGContractBonusIntact => Loc.GetString("wg-contract-bonus-intact", ("percent", percent)),
            _ => string.Empty,
        };
    }

    /// <summary>What the holder is told of the bonuses met at completion, or null if none were.</summary>
    private string? BonusSummary(WGContract contract, WGContractPrototype proto)
    {
        var met = contract.BonusesMet.Where(i => i < proto.Bonuses.Count).Select(i => BonusText(contract, proto.Bonuses[i])).ToList();
        if (met.Count == 0)
            return null;

        return Loc.GetString("wg-contract-bonuses-met", ("title", Title(contract)), ("list", string.Join("; ", met)));
    }

    private static int Percent(float share) => (int) Math.Round(share * 100f);

    #endregion

    #region Twists

    /// <summary>Fires a contract's complication once its trigger is met: an ambush near its place, a trap aboard its wreck.</summary>
    private void TryTwist(WGContract contract, WGContractPrototype proto, WGContractTwist twist)
    {
        switch (twist)
        {
            case WGContractTwistAmbush ambush:
            {
                if (AmbushPlace(contract, ambush) is not { } place)
                    return;

                // The ambush ignores crew already aboard a station.
                var crew = CrewBodies(contract);
                if (crew.FirstOrDefault(b => Near(b, place, ambush.Range) && !AboardStation(b, contract)) is not { Valid: true } near)
                    return;

                if (!_proto.TryIndex(ambush.Encounter, out var encounterProto))
                {
                    contract.Twist = null;
                    return;
                }

                for (var attempt = 0; attempt < 8; attempt++)
                {
                    var from = place.Position + _random.NextAngle().ToVec() * ambush.Distance;
                    // Clear of reality anchors too, as every other fight in open space is, and of players not in the crew.
                    var at = new MapCoordinates(from, place.MapId);
                    if (!_scheduler.IsClearSpace(place.MapId, from, RaiderClearance, 0f) || _lattice.NearAnchor(place.MapId, from, AnchorClearance)
                        || BystanderNear(at, crew)
                        || !_encounters.TrySpawn(encounterProto, at, out var encounter, offBudget: true, tier: proto.Tier))
                        continue;

                    contract.TwistEncounter = encounter;
                    // The target's friends fly in its formation and share its fights; other ships the twist names are strangers to it.
                    if (ambush.Friends && contract.EncounterEntity is { } target && !TerminatingOrDeleted(target))
                        _encounters.Ally(encounter, target);
                    SendRaiders(encounter, place, near);
                    FireTwist(contract, twist);
                    return;
                }

                // Nowhere clear to come in from this time; it tries again at the next check.
                return;
            }
            case WGContractTwistTrap trap:
            {
                if (contract.WreckGrid is not { } wreck || TerminatingOrDeleted(wreck) || !TryComp<MapGridComponent>(wreck, out var grid)
                    || !CrewBodies(contract).Any(b => Transform(b).GridUid == wreck))
                    return;

                Infest(contract, (wreck, grid), trap.Spawns);
                FireTwist(contract, twist);
                return;
            }
        }
    }

    /// <summary>Whether a body stands aboard a contract's drop-off or a contractor's station.</summary>
    private bool AboardStation(EntityUid body, WGContract contract)
    {
        return Transform(body).GridUid is { } grid && _station.GetOwningStation(grid) is { } station
                                                   && (station == contract.Destination || ContractorHomes().ContainsValue(station));
    }

    /// <summary>Where an ambush waits: the work's own site, or the station the cargo goes to.</summary>
    private MapCoordinates? AmbushPlace(WGContract contract, WGContractTwistAmbush ambush)
    {
        if (ambush.At == WGContractTwistPlace.Site)
            return TrueSpot(contract);

        return contract.Destination is { } destination && _station.GetLargestGrid(destination) is { } grid
            ? _transform.GetMapCoordinates(grid)
            : null;
    }

    /// <summary>Marks a complication fired and tells the holder what it adds to the pay.</summary>
    private void FireTwist(WGContract contract, WGContractTwist twist)
    {
        contract.TwistFired = true;
        _dirty = true;
        if (contract.User is not { } user)
            return;

        // The whole crew was in the fight, so the whole crew rests.
        foreach (var member in _crews.CrewMembers(user))
        {
            _twistRest[member] = TwistRest;
        }

        Tell(new WGContractHolder(user, contract.Character), Loc.GetString(twist.Message, ("title", Title(contract)), ("percent", Percent(twist.Pay))));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"Contract #{contract.Id} {contract.Prototype}: its complication {twist.GetType().Name} fired");
    }

    #endregion

    #region Rival buyer

    /// <summary>Whether the cargo was set down at the rival's station. Cargo still in hand or a bag doesn't count.</summary>
    private void TrySellToRival(WGContract contract, WGContractPrototype proto)
    {
        if (proto.Rival is not { } rival || contract.RivalStation is not { } station || contract.Status != WGContractStatus.Active
            || contract.Items.Any(i => !TerminatingOrDeleted(i) && OnStation(i, station) && _containers.IsEntityOrParentInContainer(i)))
            return;

        var client = contract.Destination;
        var factor = contract.PayFactor;
        contract.Destination = station;
        contract.SoldToRival = true;
        // The client's raise was the client's to give; the rival pays its own price on the rest.
        contract.PayFactor = factor / contract.RaiseFactor * rival.Pay;
        CheckObjective(contract);
        if (contract.Status != WGContractStatus.Active)
            return;

        contract.Destination = client;
        contract.SoldToRival = false;
        contract.PayFactor = factor;
    }

    #endregion

    #region Clues

    /// <summary>A point a random way from another, within a share of a radius, so a circle that size round it holds the target.</summary>
    private MapCoordinates Around(MapCoordinates target, float radius)
    {
        return new MapCoordinates(target.Position + _random.NextAngle().ToVec() * _random.NextFloat(0f, radius * ClueSpread), target.MapId);
    }

    /// <summary>Narrows the search with each sighting, until the target is pinned down or the crew finds it.</summary>
    private void NextSighting(WGContract contract, WGContractClues clues)
    {
        if (TrueSpot(contract) is not { } target)
            return;

        if (CrewBodies(contract).Any(b => Near(b, target, ClueFoundRange)))
        {
            Pin(contract);
            return;
        }

        if (_timing.CurTime < contract.NextClue)
            return;

        contract.NextClue = _timing.CurTime + TimeSpan.FromMinutes(clues.Every);
        contract.ClueRadius *= Math.Clamp(clues.Shrink, 0.1f, 0.95f);
        if (contract.ClueRadius <= clues.Exact)
        {
            Pin(contract);
            return;
        }

        contract.ClueCentre = Around(target, contract.ClueRadius);
        _dirty = true;
        if (contract.User is { } user)
        {
            Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-clue-sighting", ("title", Title(contract)),
                ("km", (contract.ClueRadius / 1000f).ToString("0.#", CultureInfo.InvariantCulture))));
        }
    }

    /// <summary>The target pinned down: the search circle goes and its waypoint is given.</summary>
    private void Pin(WGContract contract)
    {
        contract.ClueCentre = null;
        _dirty = true;
        if (contract.User is { } user)
            Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-clue-pinned", ("title", Title(contract))));
    }

    /// <summary>Where the crew's waypoint goes while the target is still being searched for: the middle of the search circle.</summary>
    private MapCoordinates? ClueSpot(WGContract contract)
    {
        return contract.Status == WGContractStatus.Active ? contract.ClueCentre : null;
    }

    #endregion

    /// <summary>The bonuses, complication, rival and search as the board shows them.</summary>
    private void ViewDepth(WGContract contract, WGContractPrototype proto, WGContractView view)
    {
        for (var i = 0; i < proto.Bonuses.Count; i++)
        {
            var bonus = proto.Bonuses[i];
            var state = contract.Status switch
            {
                WGContractStatus.Offered => WGContractBonusState.Open,
                WGContractStatus.Active => BonusLost(contract, bonus) ? WGContractBonusState.Lost : WGContractBonusState.Open,
                WGContractStatus.Completed => contract.BonusesMet.Contains(i) ? WGContractBonusState.Met : WGContractBonusState.Lost,
                _ => WGContractBonusState.Lost,
            };
            view.Bonuses.Add(new WGContractBonusView(BonusText(contract, bonus), state));
        }

        view.Twist = proto.Twists.Count > 0;
        if (contract.TwistFired && contract.Twist is { } twist && twist < proto.Twists.Count)
            view.TwistNote = Loc.GetString("wg-contract-twist-fired", ("percent", Percent(proto.Twists[twist].Pay)));

        // Only offer a rival where one could apply.
        EntityUid? offeredTo = null;
        if (proto.Rival is { } offered && contract.Status == WGContractStatus.Offered && !StagesLeft(contract) && SingleDeliveryOffer(contract)
            && TurnInWorld(contract) == null && ContractorHomes().TryGetValue(offered.Contractor, out var home)
            && home != contract.Destination)
            offeredTo = home;

        if (proto.Rival is { } rival && (contract.RivalStation ?? offeredTo) is { } station)
        {
            view.Rival = Loc.GetString(contract.SoldToRival ? "wg-contract-rival-sold" : "wg-contract-rival-offer",
                ("buyer", Loc.GetString(_proto.Index(rival.Contractor).Name)), ("station", StationName(station)),
                ("percent", Percent(rival.Pay - 1f)), ("cost", rival.Cost));
        }

        if (proto.Clues is not { } clues)
            return;

        if (contract.Status == WGContractStatus.Offered)
        {
            view.Clues = Loc.GetString("wg-contract-clues-offer");
            // The posted area would tell more than the first sighting does: the board shows a search as wide as that.
            if (view.Map is { Centre: not null } shown)
                shown.Radius = Math.Max(shown.Radius, clues.Radius);
            return;
        }

        if (ClueSpot(contract) is not { } centre)
            return;

        view.Clues = Loc.GetString("wg-contract-clues-active", ("km", (contract.ClueRadius / 1000f).ToString("0.#", CultureInfo.InvariantCulture)));
        view.Coordinates = null;
        view.Map ??= new WGContractMapView();
        view.Map.Centre = centre.Position;
        view.Map.Radius = contract.ClueRadius;
    }

    /// <summary>Whether an offer's cargo will be one delivery, before it is taken and its packages are counted.</summary>
    private bool SingleDeliveryOffer(WGContract contract)
    {
        return Objective(contract) switch
        {
            WGContractSupply => true,
            WGContractCourier courier => courier.Count.Y <= 1,
            WGContractRecovery => true,
            _ => false,
        };
    }
}
