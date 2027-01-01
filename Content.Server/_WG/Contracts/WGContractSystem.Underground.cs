using Content.Server._WG.RoundSetup;
using Content.Server._WG.Underground;
using Content.Server.Store.Systems;
using System.Linq;
using Content.Server._WG.Traders;
using Content.Server._WG.TradeGoods;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>The Fixer's ledger. One signature takes a private job for the signer's whole crew.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WGNarcoticHeatSystem _heat = default!;

    private const int FenceHeat = 75_000;
    private const string Fixer = "WGContractorHollow";
    private const string Introduction = "WGContractHollowLastOrder";
    private const string HollowBoard = "Hollow";
    private readonly HashSet<WGContractHolder> _contacts = new();

    private void InitializeUnderground()
    {
        SubscribeLocalEvent<WGHollowContactComponent, TraderActionEvent>(OnContact);
        SubscribeLocalEvent<WGHollowVendorComponent, MapInitEvent>(OnVendorInit, after: [typeof(StoreSystem)]);
        InitializeFence();
        SubscribeLocalEvent<WGTradeSaleEvent>(OnFreightFenced);
        SubscribeLocalEvent<WGContractHolderRenamedEvent>(OnSignerRenamed);
        SubscribeLocalEvent<WGCrewLeftEvent>(OnCrewLeft);
    }

    /// <summary>Signatures and prepaid heat follow the same character as their contract record.</summary>
    private void OnSignerRenamed(ref WGContractHolderRenamedEvent ev)
    {
        var (from, to) = ev;
        if (_contacts.Remove(from))
            _contacts.Add(to);
        MoveKey(_privateOffers, from, to);
        MovePairs(_repeats, from, to);

        foreach (var job in _contracts.Values)
        {
            if (job.Signatures is not { } signed || !signed.Remove(from))
                continue;

            signed.Add(to);
            if (job.Involved.Remove(from))
                job.Involved.Add(to);
            if (job.WantedSigners is { } wanted && wanted.Remove(from))
                wanted.Add(to);
            foreach (var (crate, seller) in job.Fenced)
            {
                if (seller == from)
                    job.Fenced[crate] = to;
            }
        }
    }

    /// <summary>A Vagrant or Mercenary keeps their contacts for this round after visiting or delivering the introduction.</summary>
    public bool KnowsHollow(EntityUid mob) =>
        HolderOf(mob) is { } holder && _contacts.Contains(holder) && IsIndependent(mob);

    /// <summary>Jobs with no employer: Vagrant and Mercenary. Only their holders may work with the Underground.</summary>
    private static readonly HashSet<ProtoId<JobPrototype>> IndependentJobs = new() { SharedGameTicker.FallbackOverflowJob, "Mercenary" };

    /// <summary>The original job on the mind decides eligibility, even with a different ID or a custom title.</summary>
    public bool IsIndependent(EntityUid mob) =>
        _mind.TryGetMind(mob, out var mind, out _) && _jobs.MindTryGetJobId(mind, out var job)
        && job is { } held && IndependentJobs.Contains(held);

    private bool PrivateJob(WGContract contract) => _proto.Index(contract.Prototype).Contractor == Fixer;

    private bool AtLedger(EntityUid mob, EntityUid board, EntityUid home) =>
        CompOrNull<WGContractBoardComponent>(board)?.Board == HollowBoard
        && _station.GetOwningStation(board) == home && _mobState.IsAlive(mob)
        && _interaction.InRangeUnobstructed(mob, board, 2.5f, popup: false);

    /// <summary>
    /// Whom a private job signed by this lead takes on: their crew as ordinary contracts count it, less anyone Rook doesn't
    /// deal with, anyone already on a job of his, anyone who was on this one too recently and anyone disconnected, who
    /// couldn't be told of the heat.
    /// </summary>
    private List<WGContractHolder> PrivateCrew(WGContractHolder lead, List<WGContractHolder> crew, WGContractPrototype template) =>
        crew.Where(m => m == lead || RepeatRestriction(m, template) == null && SessionOf(m) != null && MobOf(m) is { } body
            && IsIndependent(body) && !ActiveForCrew(m.User).Any(PrivateJob)).ToList();

    /// <summary>Tells each crewmate the lead signed for what they now share, and how to stay out of it.</summary>
    private void TellPrivateCrew(WGContract job, WGContractHolder lead)
    {
        var heat = CrimeHeat(job, _proto.Index(job.Prototype));
        foreach (var member in job.Signatures!)
        {
            if (member == lead)
                continue;

            Tell(member, Loc.GetString("wg-hollow-crew-signed", ("lead", ShownName(lead.Character)), ("title", Title(job)), ("heat", heat)));
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{member.Character} ({member.User}) is on contract #{job.Id}, signed by {lead.Character}");
        }
    }

    /// <summary>
    /// A crewmate who chooses to leave the crew a private job was signed in is off it, without pay, standing or heat. One
    /// who already had a hand in it stays on. So does everyone else when the lead leaves or kicks them, or the lead could
    /// shed them before the pay.
    /// </summary>
    private void OnCrewLeft(ref WGCrewLeftEvent ev)
    {
        var (user, crew) = ev;
        foreach (var job in _contracts.Values)
        {
            if (job.Status != WGContractStatus.Active || job.SignedCrew != crew || job.User == user
                || job.Signatures is not { } signed || signed.All(m => m.User != user))
                continue;

            // What they did since the last check still counts.
            ObserveCrime(job);
            foreach (var member in signed.Where(m => m.User == user && !job.Involved.Contains(m)).ToList())
            {
                signed.Remove(member);
                job.WantedSigners?.Remove(member);
                Tell(member, Loc.GetString("wg-hollow-crew-dropped", ("title", Title(job))));
                _dirty = true;
            }
        }
    }

    /// <summary>Who shares the job, and the reader's own share before company fees and optional bonuses.</summary>
    private void LedgerTerms(WGContractView view, WGContract job, WGContractHolder who, EntityUid mob,
        List<WGContractHolder>? roster = null, List<WGContractHolder>? crew = null)
    {
        var proto = _proto.Index(job.Prototype);
        if (roster != null)
        {
            view.Briefing += "\n" + Loc.GetString("wg-hollow-crew-terms", ("count", roster.Count), ("names", Names(roster)));
            if (crew?.Except(roster).ToList() is { Count: > 0 } left)
                view.Briefing += " " + Loc.GetString("wg-hollow-crew-left-out", ("names", Names(left)));
        }

        var wanted = job.WantedSigners?.Contains(who) == true
            || (view.Status == WGContractStatus.Offered && _heat.WantedByCustoms(mob));
        var share = CalculatePay(proto, view.PayEach, RankWith(who, Fixer), Regular(who, Fixer), newcomer: false, wanted: wanted).Earned;
        var gain = Gain(proto.Tier, RankOf(Standing(who, Fixer)), 0, out _);
        gain = (int) MathF.Round(gain * (1f + Table.StreakStep * Math.Min(Streak(who, Fixer), Table.StreakSteps)));
        view.Briefing += "\n" + Loc.GetString("wg-hollow-estimate", ("share", share), ("points", gain), ("heat", CrimeHeat(job, proto)));
        if (job.DeadDrop is { } chute && DropOpen(chute))
        {
            view.Briefing += "\n" + DropDirections(chute) + " " + Loc.GetString(proto.Objective is WGContractFence
                ? "wg-hollow-drop-freight" : "wg-hollow-drop-evidence");
        }
        if (job.Signatures is { } signed)
            view.Briefing += "\n" + Loc.GetString("wg-hollow-roster", ("names", Names(signed)));
    }

    private static string Names(IEnumerable<WGContractHolder> holders) => string.Join(", ", holders.Select(h => ShownName(h.Character)));

    /// <summary>Additional pay on a wanted crew member's share, excluding deposits and chute advances.</summary>
    public static int WantedBonus(WGContractPrototype proto, int share) =>
        proto.Contractor == Fixer && proto.Tier >= 3 ? share / 10 : 0;

    private void RecordWantedSigner(WGContract job, WGContractHolder who, EntityUid mob)
    {
        var proto = _proto.Index(job.Prototype);
        if (proto.Tier < 3 || proto.CreditEntity == null || !_heat.WantedByCustoms(mob))
            return;

        (job.WantedSigners ??= new()).Add(who);
        Tell(who, Loc.GetString("wg-hollow-wanted-signed", ("tc", proto.Tier - 2)));
    }

    /// <summary>The fence pays and heats the seller immediately, even if they never finish a job.</summary>
    private void OnFreightFenced(WGTradeSaleEvent sale)
    {
        if (!TryComp<WGTradeOriginComponent>(sale.Crate, out var origin)
            || origin.Run == null)
            return;

        var who = HolderOf(sale.Seller);
        var job = who is { } signer ? FreightJob(signer, sale.Crate) : null;
        if (!AtFence(sale.Chute, job))
            return;
        RecordFenceSale(sale, job, who);
    }

    /// <summary>Both kinds of freight add heat. Only a paid advance reduces the remaining fee.</summary>
    private void RecordFenceSale(WGTradeSaleEvent sale, WGContract? job, WGContractHolder? who)
    {
        if (job != null)
        {
            if (!job.Fenced.TryAdd(sale.Crate, who!.Value))
                return;
            job.Involved.Add(who.Value);
        }

        _heat.Sold(sale.Seller, sale.Chute, sale.Grid, FenceHeat, "wg-hollow-freight",
            ("wg-hollow-fenced", "wg-hollow-fence-warrant"), sale.Amount, sale.Ship);
        if (job == null)
            return;

        job.Reward = Math.Max(0, job.Reward - Math.Max(0, sale.Amount));
        _dirty = true;
        if (++job.Delivered >= job.Count)
            Complete(job);
    }

    /// <summary>Complete the legal introduction without heat. A criminal settlement heats only those on the job.</summary>
    private void SettleUnderground(WGContract contract, WGContractHolder member, int earned)
    {
        if (contract.Prototype == Introduction)
        {
            if (contract.User == member.User)
                _contacts.Add(member);
            return;
        }

        if (contract.Signatures == null)
            return;

        var prepaid = contract.Fenced.Values.Count(seller => seller == member) * FenceHeat;
        var template = _proto.Index(contract.Prototype);
        if (template.Victim is { } victim && (contract.Witnessed || contract.FreighterDestroyed
                || contract.WantedSigners?.Contains(member) == true || template.Tier == 5))
            AddStanding(member, victim, -25 * template.Tier, Loc.GetString("wg-hollow-evidence-ledger", ("job", Title(contract))));

        var heat = CrimeHeat(contract, template) - prepaid;
        if (heat <= 0)
            return;

        if (MobOf(member) is not { } body || TerminatingOrDeleted(body))
        {
            _heat.RecordAbsentSigner(member.User, heat);
            return;
        }

        _heat.Sold(body, body, Transform(body).GridUid ?? contract.Home, heat,
            "wg-hollow-evidence", ("wg-hollow-heat", "wg-hollow-warrant"), earned);
    }

    /// <summary>Set aside one physical award per completed contract if the holder is unavailable.</summary>
    private void Award(WGContractHolder holder, EntProtoId item, int? count = null)
    {
        if (MobOf(holder) is { } mob && !TerminatingOrDeleted(mob))
        {
            if (count is { } amount)
                GiveCredits(mob, item, amount);
            else
                _hands.PickupOrDrop(mob, SpawnAtPosition(item, Transform(mob).Coordinates));
        }
        else
            _owedItems.GetOrNew(holder).Add(new WGContractCallInItem { Id = item, Amount = count ?? 1 });
    }
}
