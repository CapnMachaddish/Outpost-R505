using System.Linq;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Favours a contractor owes: earned by ranks, runs and some work; lost at low standing; spent on offers, time, let-offs and words.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Favours owed per character and contractor, as stored.</summary>
    private readonly Dictionary<WGContractHolder, Dictionary<string, int>> _favours = new();

    /// <summary>The highest standing each character has held with each contractor, as stored.</summary>
    private readonly Dictionary<WGContractHolder, Dictionary<string, int>> _peaks = new();

    /// <summary>Each contractor's rivals: those its work harms or sells out to, and those whose work harms it.</summary>
    private Dictionary<string, HashSet<string>>? _rivals;

    private void InitializeFavours()
    {
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _rivals = null);
    }

    /// <summary>How many favours a contractor owes a character.</summary>
    public int Favours(WGContractHolder holder, string contractor)
    {
        return _favours.TryGetValue(holder, out var favours) ? favours.GetValueOrDefault(contractor) : 0;
    }

    private int Peak(WGContractHolder holder, string contractor)
    {
        return _peaks.TryGetValue(holder, out var peaks) ? peaks.GetValueOrDefault(contractor) : 0;
    }

    /// <summary>Has a contractor owe a character one more favour, up to the most they may hold, and tells them why.</summary>
    private void GrantFavour(WGContractHolder holder, string contractor, string why)
    {
        var table = Table;
        var name = Loc.GetString(_proto.Index<WGContractorPrototype>(contractor).Name);
        var favours = _favours.GetOrNew(holder);
        var held = favours.GetValueOrDefault(contractor);
        if (held >= table.MaxFavours)
        {
            Tell(holder, Loc.GetString("wg-contract-favour-full", ("contractor", name), ("why", why), ("max", table.MaxFavours)));
            return;
        }

        favours[contractor] = held + 1;
        Tell(holder, Loc.GetString("wg-contract-favour-earned", ("contractor", name), ("why", why), ("count", held + 1)));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{holder.Character} ({holder.User}) is owed a favour by {contractor}: {why}");
        _dirty = true;
        SaveStanding(holder, contractor);
    }

    /// <summary>After standing moves: grants favours for new ranks, or clears them below the floor.</summary>
    private void SettleFavours(WGContractHolder holder, string contractor, int points)
    {
        var table = Table;
        if (points < table.FavoursFrom && _favours.TryGetValue(holder, out var favours) && favours.Remove(contractor, out var lost) && lost > 0)
        {
            Tell(holder, Loc.GetString("wg-contract-favour-lost", ("contractor", Loc.GetString(_proto.Index<WGContractorPrototype>(contractor).Name)),
                ("count", lost)));
        }

        var peak = Peak(holder, contractor);
        if (points <= peak)
            return;

        _peaks.GetOrNew(holder)[contractor] = points;
        foreach (var rank in table.Ranks)
        {
            if (rank.From > Math.Max(peak, 0) && rank.From <= points)
                GrantFavour(holder, contractor, Loc.GetString("wg-contract-favour-why-rank", ("rank", Loc.GetString(rank.Name))));
        }
    }

    /// <summary>Spends a favour for the character a mob plays. Returns why not, or null once it is spent.</summary>
    public string? TryFavour(EntityUid mob, WGContractFavour favour, int id, string? contractor = null, string? target = null, EntityUid? board = null)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        if (HolderOf(mob) is not { } holder)
            return Loc.GetString("wg-contract-locked-no-character");

        if (favour == WGContractFavour.Word)
            return TryWord(holder, mob, contractor, target);

        if (favour == WGContractFavour.Repairs)
            return TryTakeRepairs(mob, id);

        if (!_contracts.TryGetValue(id, out var contract))
            return Loc.GetString("wg-contract-error-gone");

        if (Objective(contract) is WGContractResponse)
            return Loc.GetString("wg-contract-favour-not-open");

        var client = _proto.Index(contract.Prototype).Contractor.Id;
        if (client == Fixer && contract.Status == WGContractStatus.Offered
            && (!IsIndependent(mob) || board == null || !AtLedger(mob, board.Value, contract.Home)))
            return Loc.GetString("wg-hollow-in-person");

        if (Favours(holder, client) <= 0)
            return Loc.GetString("wg-contract-favour-none", ("contractor", Loc.GetString(_proto.Index<WGContractorPrototype>(client).Name)));

        var title = Title(contract);
        var error = favour switch
        {
            WGContractFavour.Reroll => Reroll(holder, contract, mob, out title),
            WGContractFavour.Hold => Hold(holder, contract, mob),
            WGContractFavour.Extend => Extend(holder, contract),
            WGContractFavour.LetOff => LetOff(holder, contract),
            _ => Loc.GetString("wg-contract-error-gone"),
        };
        if (error != null)
            return error;

        SpendFavour(holder, client, $"{favour} on contract #{id} {contract.Prototype}");
        Tell(holder, Loc.GetString($"wg-contract-favour-spent-{favour.ToString().ToLowerInvariant()}", ("title", title),
            ("old", Title(contract)), ("minutes", favour == WGContractFavour.Hold ? Table.HoldMinutes : Table.ExtendMinutes)));
        return null;
    }

    private void SpendFavour(WGContractHolder holder, string contractor, string what, int count = 1)
    {
        var favours = _favours.GetOrNew(holder);
        favours[contractor] = Math.Max(0, favours.GetValueOrDefault(contractor) - count);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{holder.Character} ({holder.User}) called in a favour with {contractor}: {what}");
        _dirty = true;
        SaveStanding(holder, contractor);
    }

    /// <summary>Whether an offer may be swapped or held: posted to the whole board, not a chapter or a follow-up.</summary>
    private string? OpenOffer(WGContractHolder holder, WGContract contract)
    {
        if (contract.Status != WGContractStatus.Offered || !OfferedTo(contract, holder))
            return Loc.GetString("wg-contract-error-gone");

        if (contract.ReservedFor != null || contract.Story != null || Objective(contract) is WGContractResponse)
            return Loc.GetString("wg-contract-favour-not-open");

        return HeldElsewhere(holder, contract);
    }

    /// <summary>Why someone else's favour keeps a character off an offer, or null when it doesn't.</summary>
    private string? HeldElsewhere(WGContractHolder holder, WGContract contract)
    {
        return contract.HeldFor is { } held && held != holder && _timing.CurTime < contract.HeldUntil
            ? Loc.GetString("wg-contract-locked-held", ("name", ShownName(held.Character)))
            : null;
    }

    /// <summary>Swaps an offer for a new one of its contractor's, of another kind where it has one.</summary>
    private string? Reroll(WGContractHolder holder, WGContract contract, EntityUid mob, out string title)
    {
        title = Title(contract);
        if (OpenOffer(holder, contract) is { } closed)
            return closed;

        // An admin's event offer stays up for whoever takes it.
        if (contract.AdminPosted)
            return Loc.GetString("wg-contract-favour-not-open");

        if (BoardStation() is not { } board)
            return Loc.GetString("wg-contract-favour-no-reroll");

        // Only work the caller could take: not another company's, above their rank, or held for a first look.
        var proto = _proto.Index(contract.Prototype);
        var contractor = _proto.Index(proto.Contractor);
        if (contractor.Companies.Count > 0 && (CompOrNull<Content.Shared._Mono.Company.CompanyComponent>(mob)?.CompanyName.Id is not { } company
                                               || !contractor.Companies.Any(c => c.Id == company)))
            return Loc.GetString("wg-contract-locked-company", ("contractor", Loc.GetString(contractor.Name)));

        if (RankOf(Standing(holder, proto.Contractor)) < RankForTier(proto.Tier) || HeldForFirstLook(holder, contract))
            return Loc.GetString("wg-contract-favour-reroll-rank");

        _contracts.Remove(contract.Id);
        if (RollOffer(contractor, ContractorHomes(), board, _players.PlayerCount, _timing.CurTime, contract.Prototype,
                RankWith(holder, contractor.ID).Tier) is not { } offer)
        {
            _contracts[contract.Id] = contract;
            return Loc.GetString("wg-contract-favour-no-reroll");
        }

        _contracts[offer.Id] = offer;
        _dirty = true;
        title = Title(offer);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(mob):player} swapped offer #{contract.Id} {contract.Prototype} for #{offer.Id} {offer.Prototype}");
        return null;
    }

    /// <summary>Holds an offer for its caller alone for a while; the offer stays up at least that long.</summary>
    private string? Hold(WGContractHolder holder, WGContract contract, EntityUid mob)
    {
        if (OpenOffer(holder, contract) is { } closed)
            return closed;

        if (contract.HeldFor == holder && _timing.CurTime < contract.HeldUntil)
            return Loc.GetString("wg-contract-favour-held-already");

        // Only what the caller can put right while it is held: crew, gear, a free slot. Rank and company can't be.
        var proto = _proto.Index(contract.Prototype);
        var contractor = _proto.Index(proto.Contractor);
        if (contractor.Companies.Count > 0 && (CompOrNull<Content.Shared._Mono.Company.CompanyComponent>(mob)?.CompanyName.Id is not { } company
                                               || !contractor.Companies.Any(c => c.Id == company)))
            return Loc.GetString("wg-contract-locked-company", ("contractor", Loc.GetString(contractor.Name)));

        if (RankOf(Standing(holder, proto.Contractor)) < RankForTier(proto.Tier) || Rank(RankOf(Standing(holder, proto.Contractor))).Tier <= 0
            || HeldForFirstLook(holder, contract))
            return Loc.GetString("wg-contract-favour-hold-rank");

        contract.HeldFor = holder;
        contract.HeldUntil = _timing.CurTime + TimeSpan.FromMinutes(Table.HoldMinutes);
        if (contract.Deadline < contract.HeldUntil)
            contract.Deadline = contract.HeldUntil;

        _dirty = true;
        return null;
    }

    /// <summary>Adds time to a live contract of the caller's, once per contract.</summary>
    private string? Extend(WGContractHolder holder, WGContract contract)
    {
        if (!Holds(holder, contract))
            return Loc.GetString("wg-contract-error-gone");

        if (contract.Extended)
            return Loc.GetString("wg-contract-favour-extended-already");

        contract.Extended = true;
        contract.Deadline += TimeSpan.FromMinutes(Table.ExtendMinutes);
        if (Opponent(contract) is { } response)
            response.Deadline = contract.Deadline;
        _dirty = true;
        return null;
    }

    /// <summary>Calls off a live contract of the caller's as if through no fault of theirs: no standing lost, the deposit back.</summary>
    private string? LetOff(WGContractHolder holder, WGContract contract)
    {
        if (!Holds(holder, contract))
            return Loc.GetString("wg-contract-error-gone");

        if (contract.Signatures != null)
        {
            ObserveCrime(contract);
            if (!contract.FreighterDestroyed)
                ChargeUnfinished(contract);
            // Calling it off is quitting too, so responders who already have the evidence are paid.
            if (Opponent(contract) is { } response && HeldEvidence(contract, response) is { } evidence)
            {
                contract.Opponent = response.Opponent = null;
                AwardContest(response, evidence);
            }
        }
        Void(contract, "wg-contract-reason-let-off");
        return null;
    }

    private static bool Holds(WGContractHolder holder, WGContract contract)
    {
        return contract.Status == WGContractStatus.Active && contract.User == holder.User && contract.Character == holder.Character;
    }

    /// <summary>Turns a favour into standing with another contractor that isn't its rival and deals with the caller.</summary>
    private string? TryWord(WGContractHolder holder, EntityUid mob, string? from, string? to)
    {
        if (from == null || to == null || from == Fixer || to == Fixer || from == to || !_proto.TryIndex<WGContractorPrototype>(from, out var giver)
            || !_proto.TryIndex<WGContractorPrototype>(to, out var taker))
            return Loc.GetString("wg-contract-favour-no-word");

        // The peak below must be the stored one, or ranks the word crosses would owe favours once the record loads.
        if (!_loaded.Contains(holder))
        {
            EnsureLoaded(holder);
            return Loc.GetString("wg-contract-record-loading");
        }

        if (Favours(holder, from) <= 0)
            return Loc.GetString("wg-contract-favour-none", ("contractor", Loc.GetString(giver.Name)));

        if (Rivals(from).Contains(to))
            return Loc.GetString("wg-contract-favour-rival", ("contractor", Loc.GetString(giver.Name)), ("rival", Loc.GetString(taker.Name)));

        // The board lists only these; a request for another is refused here as well.
        if (taker.Companies.Count > 0 && (CompOrNull<Content.Shared._Mono.Company.CompanyComponent>(mob)?.CompanyName.Id is not { } company
                                          || !taker.Companies.Any(c => c.Id == company)))
            return Loc.GetString("wg-contract-locked-company", ("contractor", Loc.GetString(taker.Name)));

        SpendFavour(holder, from, $"a word with {to}");
        // A rank a word reaches earns no favour, or one favour would chain a word to every contractor in turn.
        var peaks = _peaks.GetOrNew(holder);
        peaks[to] = Math.Max(peaks.GetValueOrDefault(to), Math.Min(Standing(holder, to) + Table.WordStanding, Table.Max));
        AddStanding(holder, to, Table.WordStanding, Loc.GetString("wg-contract-ledger-word", ("contractor", Loc.GetString(giver.Name))));
        Tell(holder, Loc.GetString("wg-contract-favour-spent-word", ("contractor", Loc.GetString(giver.Name)), ("target", Loc.GetString(taker.Name)),
            ("points", Table.WordStanding)));
        return null;
    }

    /// <summary>The contractors one would put in a word with: not itself, not its rivals, and none whose company the viewer isn't in.</summary>
    private IEnumerable<string> WordTargets(WGContractorPrototype contractor, string? company)
    {
        if (contractor.ID == Fixer)
            yield break;

        var rivals = Rivals(contractor.ID);
        foreach (var other in _proto.EnumeratePrototypes<WGContractorPrototype>().OrderBy(c => c.Order))
        {
            if (other.ID == Fixer || other.ID == contractor.ID || rivals.Contains(other.ID)
                || other.Companies.Count > 0 && (company == null || !other.Companies.Any(c => c.Id == company)))
                continue;

            yield return other.ID;
        }
    }

    /// <summary>A contractor's rivals: those its work harms or sells out to, and those whose work harms it or is sold to it.</summary>
    private HashSet<string> Rivals(string contractor)
    {
        if (_rivals == null)
        {
            _rivals = new Dictionary<string, HashSet<string>>();
            foreach (var proto in _proto.EnumeratePrototypes<WGContractPrototype>())
            {
                var client = proto.Contractor.Id;
                var against = proto.Harms.Keys.Select(k => k.Id).ToList();
                if (proto.Rival is { } rival)
                    against.Add(rival.Contractor.Id);

                foreach (var other in against)
                {
                    if (other == client)
                        continue;

                    _rivals.GetOrNew(client).Add(other);
                    _rivals.GetOrNew(other).Add(client);
                }
            }
        }

        return _rivals.TryGetValue(contractor, out var rivals) ? rivals : new HashSet<string>();
    }
}
