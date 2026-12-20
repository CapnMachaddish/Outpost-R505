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
using Content.Shared.Roles.Jobs;
using Content.Shared.Verbs;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>The Fixer's ledger. Signatures belong to characters, including after a crew change.</summary>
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
        SubscribeLocalEvent<WGHollowLedgerComponent, GetVerbsEvent<AlternativeVerb>>(OnCrewSignatures);
        SubscribeLocalEvent<WGHollowContactComponent, TraderActionEvent>(OnContact);
        SubscribeLocalEvent<WGHollowVendorComponent, MapInitEvent>(OnVendorInit, after: [typeof(StoreSystem)]);
        InitializeFence();
        SubscribeLocalEvent<WGTradeSaleEvent>(OnFreightFenced);
        SubscribeLocalEvent<WGContractHolderRenamedEvent>(OnSignerRenamed);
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
            if (job.WantedSigners is { } wanted && wanted.Remove(from))
                wanted.Add(to);
            foreach (var (crate, seller) in job.Fenced)
            {
                if (seller == from)
                    job.Fenced[crate] = to;
            }
        }
    }

    /// <summary>A Vagrant keeps their contacts for this round after visiting or delivering the introduction.</summary>
    public bool KnowsHollow(EntityUid mob) =>
        HolderOf(mob) is { } holder && _contacts.Contains(holder) && IsIndependent(mob);

    /// <summary>The original job on the mind decides eligibility, even with a different ID or a custom title.</summary>
    public bool IsIndependent(EntityUid mob) =>
        _mind.TryGetMind(mob, out var mind, out _) && _jobs.MindTryGetJobId(mind, out var job)
        && job == SharedGameTicker.FallbackOverflowJob;

    private bool PrivateJob(WGContract contract) => _proto.Index(contract.Prototype).Contractor == Fixer;

    private bool AtLedger(EntityUid mob, EntityUid board, EntityUid home) =>
        CompOrNull<WGContractBoardComponent>(board)?.Board == HollowBoard
        && _station.GetOwningStation(board) == home && _mobState.IsAlive(mob)
        && _interaction.InRangeUnobstructed(mob, board, 2.5f, popup: false);

    /// <summary>Only the lead's current crew may see an invitation at the ledger.</summary>
    private bool CanInvite(EntityUid mob, WGContractHolder who, WGContract job)
    {
        if (job.Status != WGContractStatus.Active || job.Signatures is not { } signed
            || job.User is not { } lead || signed.Any(h => h.User == who.User)
            || !_crews.CrewMembers(lead).Contains(who.User) || !IsIndependent(mob))
            return false;

        return (Opponent(job)?.User is not { } rival || !_crews.CrewMembers(rival).Contains(who.User))
            && RecruitmentOpen(job);
    }

    private bool CanSign(EntityUid mob, WGContractHolder who, WGContract job) =>
        CanInvite(mob, who, job) && SignRestriction(who, job) == null;

    /// <summary>The ledger and the signature action enforce the same personal requirements.</summary>
    private string? SignRestriction(WGContractHolder who, WGContract job)
    {
        if (ActiveForCrew(who.User).Any(PrivateJob))
            return Loc.GetString("wg-hollow-busy");

        var template = _proto.Index(job.Prototype);
        var rank = RankWith(who, Fixer);
        if (job.Prototype == Commission && !rank.FirstLook)
            return Loc.GetString("wg-hollow-inner-only");
        if (rank.Tier < template.Tier)
            return Loc.GetString("wg-hollow-join-rank", ("points", Rank(RankForTier(template.Tier)).From),
                ("current", Standing(who, Fixer)));

        return RepeatRestriction(who, template);
    }

    /// <summary>Close recruitment at departure, first objective progress or three minutes after acceptance.</summary>
    private bool RecruitmentOpen(WGContract job)
    {
        if (_timing.CurTime >= job.Accepted + TimeSpan.FromMinutes(3) || job.Delivered > 0
            || job.CrimeStarted || job.Started || job.Progress > TimeSpan.Zero || job.Recovered || job.Fenced.Count > 0
            || job.Signatures == null || job.RecruitmentClosed)
            return false;

        if (job.User is not { } lead || MobOf(new WGContractHolder(lead, job.Character)) is not { } body
            || !OnStation(body, job.Home))
            return false;

        return true;
    }

    /// <summary>Estimate the reader's own share before company fees and optional bonuses.</summary>
    private void LedgerTerms(WGContractView view, WGContract job, WGContractHolder who, EntityUid mob)
    {
        var proto = _proto.Index(job.Prototype);
        var wanted = job.WantedSigners?.Contains(who) == true
            || (view.Status == WGContractStatus.Offered && _heat.WantedByCustoms(mob));
        var share = CalculatePay(proto, view.PayEach, RankWith(who, Fixer), Regular(who, Fixer), newcomer: false, wanted: wanted).Earned;
        var gain = Gain(proto.Tier, RankOf(Standing(who, Fixer)), 0, out _);
        gain = (int) MathF.Round(gain * (1f + Table.StreakStep * Math.Min(Streak(who, Fixer), Table.StreakSteps)));
        view.Briefing += "\n" + Loc.GetString("wg-hollow-estimate", ("share", share), ("points", gain), ("heat", CrimeHeat(job, proto)));
        if (!view.JoinCrew && job.DeadDrop is { } chute && DropOpen(chute))
        {
            view.Briefing += "\n" + DropDirections(chute) + " " + Loc.GetString(proto.Objective is WGContractFence
                ? "wg-hollow-drop-freight" : "wg-hollow-drop-evidence");
        }
        if (job.Signatures is { } signed)
            view.Briefing += "\n" + Loc.GetString("wg-hollow-roster",
                ("names", string.Join(", ", signed.Select(h => ShownName(h.Character)))), ("open", RecruitmentOpen(job)));
    }

    private void OnCrewSignatures(Entity<WGHollowLedgerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var mob = args.User;
        if (!args.CanAccess || !args.CanInteract || HolderOf(mob) is not { } who)
            return;

        foreach (var job in _contracts.Values.Where(c => CanSign(mob, who, c)))
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("wg-hollow-sign", ("id", job.Id), ("title", Title(job))),
                Act = () => Sign(mob, ent, job),
            });
        }
    }

    /// <summary>Sign exactly one live job at the board. A late crew invite alone grants no stake.</summary>
    public bool Sign(EntityUid mob, EntityUid board, WGContract job)
    {
        if (HolderOf(mob) is not { } who || Get(job.Id) != job || !AtLedger(mob, board, job.Home)
            || !CanSign(mob, who, job) || !job.Signatures!.Add(who))
            return false;

        RecordWantedSigner(job, who, mob);
        if (Opponent(job)?.Status == WGContractStatus.Active)
            Tell(who, Loc.GetString("wg-hollow-contested"));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} signed on to contract #{job.Id}");
        Tell(who, Loc.GetString("wg-hollow-signed", ("title", Title(job))));
        _dirty = true;
        return true;
    }

    /// <summary>Additional pay on a wanted signer's share, excluding deposits and chute advances.</summary>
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
        if (job != null && !job.Fenced.TryAdd(sale.Crate, who!.Value))
            return;

        _heat.Sold(sale.Seller, sale.Chute, sale.Grid, FenceHeat, "wg-hollow-freight",
            ("wg-hollow-fenced", "wg-hollow-fence-warrant"), sale.Amount, sale.Ship);
        if (job == null)
            return;

        job.Reward = Math.Max(0, job.Reward - Math.Max(0, sale.Amount));
        _dirty = true;
        if (++job.Delivered >= job.Count)
            Complete(job);
    }

    /// <summary>Complete the legal introduction without heat. A criminal settlement heats only its signatories.</summary>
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
