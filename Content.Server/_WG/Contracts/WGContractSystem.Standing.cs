using System.Linq;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.ShipCommand;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Standing per <see cref="WGContractStandingPrototype"/>: ranks, gains, runs, mentoring and the recent-changes ledger.</summary>
public sealed partial class WGContractSystem
{
    private static readonly ProtoId<WGContractStandingPrototype> StandingTable = "WGContractStanding";

    /// <summary>Recent changes per character and contractor this round, newest first.</summary>
    private readonly Dictionary<(WGContractHolder, string), List<WGContractStandingChange>> _ledger = new();

    /// <summary>Jobs in a row per character and contractor this round, since the last one failed or worked against it.</summary>
    private readonly Dictionary<(WGContractHolder, string), int> _streaks = new();

    /// <summary>Newcomers paid their first-job bonus this round.</summary>
    private readonly HashSet<WGContractHolder> _newcomersPaid = new();

    private WGContractStandingPrototype Table => _proto.Index(StandingTable);

    /// <summary>The index of the rank a standing holds; 0 is the lowest.</summary>
    public int RankOf(int points)
    {
        var ranks = Table.Ranks;
        var rank = 0;
        for (var i = 1; i < ranks.Count; i++)
        {
            if (points >= ranks[i].From)
                rank = i;
        }

        return rank;
    }

    /// <summary>The rank at an index, clamped to the table.</summary>
    public WGContractRank Rank(int rank)
    {
        var ranks = Table.Ranks;
        return ranks[Math.Clamp(rank, 0, ranks.Count - 1)];
    }

    /// <summary>The lowest rank that opens a tier, or the top rank if none does.</summary>
    public int RankForTier(int tier)
    {
        var ranks = Table.Ranks;
        for (var i = 0; i < ranks.Count; i++)
        {
            if (ranks[i].Tier >= tier)
                return i;
        }

        return ranks.Count - 1;
    }

    /// <summary>The Fluent key of the rank at an index.</summary>
    public string RankName(int rank) => Rank(rank).Name;

    /// <summary>The lowest rank given a first look at new work, or the top rank if none is.</summary>
    private int FirstLookRank()
    {
        var ranks = Table.Ranks;
        var first = ranks.FindIndex(rank => rank.FirstLook);
        return first >= 0 ? first : ranks.Count - 1;
    }

    /// <summary>A character's rank with a contractor and what it opens.</summary>
    private WGContractRank RankWith(WGContractHolder holder, string contractor) => Rank(RankOf(Standing(holder, contractor)));

    /// <summary>Standing a finished job earns: by tier plus bonuses, reduced for work well beneath the rank.</summary>
    public int Gain(int tier, int rank, int bonuses, out bool beneath)
    {
        var table = Table;
        var gain = table.Gain[Math.Clamp(tier, 1, table.Gain.Count) - 1] * (1f + table.BonusGain * bonuses);
        beneath = Rank(rank).Tier - tier >= table.BeneathTiers;
        if (beneath)
            gain *= table.BeneathShare;

        return (int) MathF.Round(gain);
    }

    /// <summary>Moves standing, logs the reason and saves. A loss ends the run unless <paramref name="keepRun"/>.</summary>
    private void AddStanding(WGContractHolder holder, string contractor, int points, string? reason = null, bool keepRun = false)
    {
        if (points == 0)
            return;

        var table = Table;
        var standing = _standing.GetOrNew(holder);
        var before = standing.GetValueOrDefault(contractor);
        standing[contractor] = Math.Clamp(before + points, table.Min, table.Max);
        Note(holder, contractor, standing[contractor] - before, reason ?? Loc.GetString("wg-contract-ledger-other"));
        if (points < 0 && !keepRun)
            _streaks.Remove((holder, contractor));

        if (_loaded.Contains(holder))
        {
            // Before it is loaded the standing held is only this round's change, so ranks reached can't be told.
            SettleFavours(holder, contractor, standing[contractor]);
            SaveStanding(holder, contractor);
            if (contractor == Fixer)
                RefreshHullProgress(holder);
        }
        else
            _ = LoadStanding(holder); // A failed or missed load: merge this change with the stored row and save it.
    }

    /// <summary>Adds a change to a character's card with a contractor, keeping the latest few.</summary>
    private void Note(WGContractHolder holder, string contractor, int points, string reason)
    {
        if (points == 0)
            return;

        var ledger = _ledger.GetOrNew((holder, contractor));
        ledger.Insert(0, new WGContractStandingChange(points, reason));
        if (ledger.Count > Table.Ledger)
            ledger.RemoveRange(Table.Ledger, ledger.Count - Table.Ledger);

        _dirty = true;
    }

    /// <summary>Standing for a finished contract: client or rival gains, betrayed and opposed contractors lose; also runs, mentoring and favours. <paramref name="newcomers"/> is taken before pay.</summary>
    private void SettleStanding(WGContractHolder member, WGContract contract, WGContractPrototype proto, List<WGContractHolder> newcomers)
    {
        var title = Title(contract);
        var bonuses = contract.BonusesMet.Count;
        var client = proto.Contractor.Id;
        if (contract.SoldToRival && proto.Rival is { } buyer)
        {
            var gain = Gain(proto.Tier, RankOf(Standing(member, buyer.Contractor)), bonuses, out _);
            AddStanding(member, buyer.Contractor, gain, Loc.GetString("wg-contract-ledger-bought", ("title", title)));
            AddStanding(member, client, -buyer.Cost, Loc.GetString("wg-contract-ledger-sold", ("title", title),
                ("buyer", Loc.GetString(_proto.Index(buyer.Contractor).Name))));
        }
        else
        {
            var table = Table;
            var streak = Streak(member, client);
            var rank = RankOf(Standing(member, client));
            var gain = Gain(proto.Tier, rank, bonuses, out var beneath);
            var steps = Math.Min(streak, table.StreakSteps);
            // A dangerous world pays more standing as well as more money.
            gain = (int) MathF.Round(gain * (1f + table.StreakStep * steps) * HazardPay(contract));
            AddStanding(member, client, gain, steps > 0
                ? Loc.GetString("wg-contract-ledger-streak", ("title", title), ("count", streak + 1), ("beneath", beneath))
                : Loc.GetString(beneath ? "wg-contract-ledger-beneath" : "wg-contract-ledger-finished", ("title", title)));

            if (Mentee(member, client, newcomers) is { } newcomer)
            {
                AddStanding(member, client, table.MentorGain, Loc.GetString("wg-contract-ledger-mentor", ("title", title),
                    ("name", ShownName(newcomer.Character))));
            }

            _streaks[(member, client)] = ++streak;
            if (client == _shortHanded && _shortHandedHelped.Add(member))
                Tell(member, Loc.GetString("wg-contract-short-handed-thanks", ("contractor", Loc.GetString(_proto.Index(proto.Contractor).Name)),
                    ("percent", Percent(table.ShortHandedDiscount))));
            if (table.StreakFavourEvery > 0 && streak % table.StreakFavourEvery == 0)
                GrantFavour(member, client, Loc.GetString("wg-contract-favour-why-streak", ("count", streak)));

            if (proto.Favour)
                GrantFavour(member, client, Loc.GetString("wg-contract-favour-why-owed", ("title", title)));
        }

        foreach (var (rival, cost) in proto.Harms)
        {
            AddStanding(member, rival, -cost, Loc.GetString("wg-contract-ledger-harmed", ("title", title)));
        }
    }

    /// <summary>The newcomer a member mentors on this job, if their rank mentors.</summary>
    public WGContractHolder? Mentee(WGContractHolder member, string contractor, IEnumerable<WGContractHolder> newcomers)
    {
        if (!RankWith(member, contractor).Mentor)
            return null;

        foreach (var newcomer in newcomers)
        {
            if (newcomer.User != member.User)
                return newcomer;
        }

        return null;
    }

    /// <summary>Gross share before company cuts and deposits, with bonuses in settlement order.</summary>
    internal (int Earned, int Newcomer, int Wanted) CalculatePay(WGContractPrototype proto, int pay,
        WGContractRank rank, bool regular, bool newcomer, bool wanted)
    {
        var rate = rank.Pay + (regular ? Table.RegularPay : 0f);
        pay += (int) MathF.Round(pay * rate);
        var firstJob = newcomer && rank.Newcomer ? (int) MathF.Round(pay * Table.NewcomerPay) : 0;
        pay += firstJob;
        var extra = wanted && proto.CreditEntity != null ? WantedBonus(proto, pay) : 0;
        return (pay + extra, firstJob, extra);
    }

    /// <summary>A newcomer holds a newcomer rank and is under the newbie playtime.</summary>
    public bool IsNewcomer(WGContractHolder member, string contractor)
    {
        if (!RankWith(member, contractor).Newcomer)
            return false;

        var hours = _cfg.GetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours);
        return hours > 0 && SessionOf(member) is { } session && _newbie.TryGetPlaytime(session, out var playtime)
               && playtime < TimeSpan.FromHours(hours);
    }

    /// <summary>Jobs a character has finished in a row for a contractor this round.</summary>
    public int Streak(WGContractHolder holder, string contractor) => _streaks.GetValueOrDefault((holder, contractor));

    /// <summary>Whether a character's run of jobs for a contractor has earned its regular's rate.</summary>
    private bool Regular(WGContractHolder holder, string contractor)
    {
        return Table.RegularAt > 0 && Streak(holder, contractor) >= Table.RegularAt;
    }

    /// <summary>Whether a character's rank with a contract's contractor waives its deposit.</summary>
    private bool DepositWaived(WGContractHolder holder, WGContract contract)
    {
        return contract.Deposit > 0 && RankWith(holder, _proto.Index(contract.Prototype).Contractor).NoDeposit;
    }

    /// <summary>Whether a new offer is still held back for ranks given a first look, from a character not among them.</summary>
    private bool HeldForFirstLook(WGContractHolder holder, WGContract contract)
    {
        return _timing.CurTime < contract.FirstLookUntil && !RankWith(holder, _proto.Index(contract.Prototype).Contractor).FirstLook;
    }

    /// <summary>Holds a refilled offer for first-look ranks; opening and follow-up offers aren't held.</summary>
    private void StartFirstLook(WGContract contract, string contractor, TimeSpan now)
    {
        if (_nextOffer.ContainsKey(contractor))
            contract.FirstLookUntil = now + TimeSpan.FromSeconds(Table.FirstLookSeconds);
    }

    /// <summary>What a character's rank adds to one offer, as the board lists it; null when it adds nothing.</summary>
    private string? OfferPerk(WGContractHolder holder, WGContract contract)
    {
        var contractor = _proto.Index(contract.Prototype).Contractor;
        var rank = RankWith(holder, contractor);
        var parts = new List<string>();
        if (rank.Pay > 0)
            parts.Add(Loc.GetString("wg-contract-perk-pay", ("percent", Percent(rank.Pay))));
        if (Regular(holder, contractor))
            parts.Add(Loc.GetString("wg-contract-perk-regular", ("percent", Percent(Table.RegularPay))));
        if (contract.Deposit > 0 && rank.NoDeposit)
            parts.Add(Loc.GetString("wg-contract-perk-deposit-waived"));

        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    /// <summary>One contractor's standing card. <paramref name="company"/> is the viewer's, for the word picker.</summary>
    private WGContractStandingView StandingView(WGContractHolder? holder, WGContractorPrototype contractor, bool present,
        Dictionary<string, EntityUid> homes, string? company = null)
    {
        var points = holder is { } who ? Standing(who, contractor.ID) : 0;
        var table = Table;
        var index = RankOf(points);
        var rank = Rank(index);
        var from = index == 0 ? table.Min : rank.From;
        int? nextAt = index + 1 < table.Ranks.Count ? table.Ranks[index + 1].From : null;
        var view = new WGContractStandingView(Loc.GetString(contractor.Name), Loc.GetString(contractor.Description), contractor.Color,
            RankLabel(contractor.ID, index), points, from, nextAt, present)
        {
            Id = contractor.ID,
            MaxFavours = table.MaxFavours,
            Warning = PriceWarning(contractor, rank, homes),
        };
        view.Perks.AddRange(Perks(contractor, rank, null, homes));
        if (index + 1 < table.Ranks.Count)
        {
            var next = table.Ranks[index + 1];
            var adds = Perks(contractor, next, rank, homes);
            view.Next = Loc.GetString(adds.Count > 0 ? "wg-contract-standing-next" : "wg-contract-standing-next-plain",
                ("rank", RankLabel(contractor.ID, index + 1)), ("perks", string.Join(", ", adds)));
        }

        if (contractor.ID == Fixer)
        {
            foreach (var (id, needed) in contractor.Hulls.OrderBy(pair => pair.Value))
            {
                var vessel = _proto.Index<Content.Shared._NF.Shipyard.Prototypes.VesselPrototype>(id);
                view.Perks.Add(Loc.GetString("wg-hollow-hull", ("ship", vessel.Name),
                    ("rank", RankLabel(Fixer, RankOf(needed))), ("points", needed)));
            }
        }

        if (holder is not { } owner)
            return view;

        if (_ledger.TryGetValue((owner, contractor.ID), out var ledger))
            view.Ledger.AddRange(ledger);

        view.Favours = Favours(owner, contractor.ID);
        if (view.Favours > 0)
            view.Words.AddRange(WordTargets(contractor, company));

        var streak = Streak(owner, contractor.ID);
        if (streak > 0)
        {
            view.Streak = Loc.GetString("wg-contract-standing-streak", ("count", streak),
                ("percent", Percent(table.StreakStep * Math.Min(streak, table.StreakSteps))),
                ("regular", Regular(owner, contractor.ID)));
        }

        return view;
    }

    /// <summary>What a rank opens, or with <paramref name="over"/> only what it adds.</summary>
    private List<string> Perks(WGContractorPrototype contractor, WGContractRank rank, WGContractRank? over, Dictionary<string, EntityUid> homes)
    {
        var perks = new List<string>();
        if (over == null || rank.Tier > over.Tier)
            perks.Add(Loc.GetString("wg-contract-perk-tier", ("tier", rank.Tier)));
        if (rank.Pay > 0 && (over == null || rank.Pay > over.Pay))
            perks.Add(Loc.GetString("wg-contract-perk-pay", ("percent", Percent(rank.Pay))));
        if (rank.NoDeposit && over is not { NoDeposit: true })
            perks.Add(Loc.GetString("wg-contract-perk-no-deposit"));
        if (rank.FirstLook && over is not { FirstLook: true })
            perks.Add(Loc.GetString("wg-contract-perk-first-look"));
        if (rank.Retainer > 0 && (over == null || rank.Retainer > over.Retainer))
            perks.Add(Loc.GetString("wg-contract-perk-retainer", ("pay", rank.Retainer), ("count", Table.RetainerContractors)));
        if (rank.Discount > 0 && (over == null || rank.Discount > over.Discount))
        {
            if (contractor.HomeServices.Count > 0 && homes.TryGetValue(contractor.ID, out var home))
                perks.Add(Loc.GetString("wg-contract-perk-discount-home", ("percent", Percent(rank.Discount)), ("station", StationName(home))));
            foreach (var service in contractor.TradeServices)
            {
                perks.Add(Loc.GetString("wg-contract-perk-discount-trade", ("percent", Percent(rank.Discount)),
                    ("service", ServiceName(service))));
            }
        }

        return perks;
    }

    /// <summary>What a rank's bad standing costs at the contractor's station, or null when it costs nothing.</summary>
    private string? PriceWarning(WGContractorPrototype contractor, WGContractRank rank, Dictionary<string, EntityUid> homes)
    {
        if (contractor.HomeServices.Count == 0 || !homes.TryGetValue(contractor.ID, out var home))
            return null;

        if (rank.Refused && contractor.Refuses)
            return Loc.GetString("wg-contract-standing-refused", ("station", StationName(home)));

        return rank.Discount < 0
            ? Loc.GetString("wg-contract-standing-surcharge", ("percent", Percent(-rank.Discount)), ("station", StationName(home)))
            : null;
    }

    private string ServiceName(WGShipServiceKind service) =>
        Loc.GetString($"wg-contract-service-{service.ToString().ToLowerInvariant()}");
}
