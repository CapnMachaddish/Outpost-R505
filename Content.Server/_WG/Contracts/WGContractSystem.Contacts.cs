using System.Linq;
using Robust.Shared.Random;
using Content.Server._WG.Underground;
using Content.Server._WG.TradeGoods.Systems;
using Content.Shared._WG.Contracts;
using Content.Server._WG.Traders;
using Content.Shared._WG.Traders;
using Content.Shared.Database;
using Content.Shared.Stacks;

namespace Content.Server._WG.Contracts;

/// <summary>Personal replies go to the customer, away from the trader's public speech.</summary>
public sealed partial class WGContractSystem
{
    private const int SkimmerCost = 5;
    private const string Commission = "WGContractHollowDeadLetter";

    [Dependency] private WGTradeShortageSystem _shortages = default!;
    [Dependency] private WGTradeFreightSystem _freight = default!;
    [Dependency] private WGTradeContrabandSystem _contraband = default!;

    private void OnContact(Entity<WGHollowContactComponent> ent, ref TraderActionEvent args)
    {
        if (args.Handled || args.Action != TraderAction.Hollow)
            return;

        args.Handled = true;
        var mob = args.Customer;
        if (!IsIndependent(mob) || HolderOf(mob) is not { } who)
        {
            _popup.PopupEntity(Loc.GetString("wg-hollow-vagrants"), ent, mob);
            return;
        }

        if (args.Argument == "lead")
        {
            Tell(who, StationOf("Underground") is { } station && StationCentre(station) is { } at
                ? Loc.GetString("wg-hollow-coordinates", ("x", (int) at.X), ("y", (int) at.Y))
                : Loc.GetString("wg-hollow-no-lead"));
            return;
        }

        _contacts.Add(who);
        switch (args.Argument)
        {
            case "news":
                Tell(who, BarNews());
                break;
            case "drop":
                Tell(who, _contraband.DropActive && _contraband.DropPoint is { } drop
                    ? Loc.GetString("wg-hollow-drop", ("station", Name(drop)),
                        ("minutes", Math.Max(1, (int) Math.Ceiling((_contraband.DropEnds - _timing.CurTime).TotalMinutes))))
                    : Loc.GetString("wg-hollow-no-drop"));
                break;
            case "private":
                Tell(who, PersonalOffer(who));
                break;
            case "rook":
                Tell(who, RookReply(who));
                break;
            case "skimmer":
                if (!RookCustomer(mob, CaseStanding))
                {
                    Tell(who, Loc.GetString("wg-wire-standing"));
                    return;
                }

                if (_hands.GetActiveItem(mob) is not { } chips || !TryComp<StackComponent>(chips, out var payment)
                    || payment.StackTypeId != "Telecrystal" || payment.Count < SkimmerCost || !_stacks.Use(chips, SkimmerCost, payment))
                {
                    Tell(who, Loc.GetString("wg-wire-cost"));
                    return;
                }

                _hands.PickupOrDrop(mob, SpawnAtPosition("WGBlackwireSkimmer", Transform(mob).Coordinates));
                _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} spent {SkimmerCost} TC on Blackwire");
                break;
            case "launder":
                StartLaundering(ent.Owner, mob, who);
                break;
            case "order":
                if (!RookCustomer(mob, CaseStanding))
                {
                    Tell(who, Loc.GetString("wg-hollow-order-standing"));
                    return;
                }

                if (_hands.GetActiveItem(mob) is not { } held || !TryComp<StackComponent>(held, out var stack)
                    || stack.StackTypeId != "Telecrystal" || stack.Count < 12 || !_stacks.Use(held, 12, stack))
                {
                    Tell(who, Loc.GetString("wg-hollow-order-cost"));
                    return;
                }

                _hands.PickupOrDrop(mob, SpawnAtPosition("WGHollowCase", Transform(mob).Coordinates));
                _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} spent 12 TC on a travelling case at the Filthy Grail");
                break;
            default:
                Tell(who, Loc.GetString("wg-hollow-contact", ("points", Standing(who, Fixer))));
                break;
        }
    }

    /// <summary>Mara repeats public freight calls and live shortages without inventing traffic.</summary>
    private string BarNews()
    {
        var leads = _shortages.Active.Where(s => s.Grid is { } grid && !TerminatingOrDeleted(grid))
            .Select(s => Loc.GetString("wg-hollow-short", ("station", Name(s.Grid!.Value)), ("goods", s.Name))).ToList();
        foreach (var (ship, station, goods) in _freight.Inbound())
            leads.Add(Loc.GetString("wg-hollow-inbound", ("ship", ship), ("station", station), ("goods", goods)));

        return leads.Count == 0 ? Loc.GetString("wg-hollow-quiet") : _random.Pick(leads);
    }

    private string RookReply(WGContractHolder who)
    {
        if (ActiveForCrew(who.User).FirstOrDefault(c => c.Signatures?.Contains(who) == true) is { } job)
            return Loc.GetString("wg-hollow-ongoing", ("title", Title(job)));

        var points = Standing(who, Fixer);
        var last = _history.GetValueOrDefault(who)?.FirstOrDefault(PrivateJob);
        if (last?.Status is WGContractStatus.Abandoned or WGContractStatus.Failed)
            return Loc.GetString("wg-hollow-failed", ("title", Title(last)), ("points", points));

        if (RankWith(who, Fixer).FirstLook)
        {
            var tip = new WGContract();
            if (PickShipment(tip) && tip.FreightCarrier is { } ship)
            {
                var at = _transform.GetWorldPosition(ship);
                return Loc.GetString("wg-hollow-insider", ("ship", Name(ship)), ("port", tip.FreightPort!),
                    ("x", (int) at.X), ("y", (int) at.Y));
            }
        }

        return Loc.GetString(points switch
        {
            < 0 => "wg-hollow-owing",
            _ when points < PrivateOfferStanding => "wg-hollow-new",
            _ when points < CaseStanding => "wg-hollow-regular",
            _ when points < Rank(RankForTier(5)).From => "wg-hollow-reliable",
            _ => "wg-hollow-connected",
        }, ("points", points));
    }

    /// <summary>One personal offer per half hour. A reserved vault link takes precedence.</summary>
    private string PersonalOffer(WGContractHolder who)
    {
        if (_contracts.Values.FirstOrDefault(c => c.Status == WGContractStatus.Offered && c.ReservedFor == who.User
            && c.ReservedCharacter == who.Character && PrivateJob(c) && c.Deadline > _timing.CurTime && !LostOpportunity(c)) is { } held)
            return ReservedLine(held);

        var standing = Standing(who, Fixer);
        if (standing < PrivateOfferStanding)
            return Loc.GetString("wg-hollow-private-locked");
        if (ActiveForCrew(who.User).Any(PrivateJob))
            return Loc.GetString("wg-hollow-busy");

        var now = _timing.CurTime;
        if (_privateOffers.GetValueOrDefault(who) > now)
            return Loc.GetString("wg-hollow-private-wait",
                ("minutes", (int) Math.Ceiling((_privateOffers[who] - now).TotalMinutes)));
        if (BoardStation() is not { } board)
            return Loc.GetString("wg-hollow-no-work");

        var homes = ContractorHomes();
        var tier = Math.Min(4, RankWith(who, Fixer).Tier);
        var posted = _contracts.Values.Where(PrivateJob).Select(c => c.Prototype.Id).ToHashSet();
        var options = _proto.EnumeratePrototypes<WGContractPrototype>()
            .Where(t => t.Contractor == Fixer && t.Weight > 0 && t.Tier <= tier && t.MinPlayers <= _players.PlayerCount
                && PresetAllows(t) && !posted.Contains(t.ID) && RepeatRestriction(who, t) == null)
            .ToList();

        var special = _proto.Index<WGContractPrototype>(Commission);
        if (RankWith(who, Fixer).FirstLook && !posted.Contains(Commission) && RepeatRestriction(who, special) == null
            && PresetAllows(special))
            options.Insert(0, special);

        while (options.Count > 0)
        {
            var template = options[0] == special ? special : PickWeighted(options);
            options.Remove(template);
            if (Build(template, homes, board, now) is not { } offer)
                continue;

            offer.ReservedFor = who.User;
            offer.ReservedCharacter = who.Character;
            offer.Deadline = now + FollowUpLifetime;
            _contracts.Add(offer.Id, offer);
            _privateOffers[who] = now + TimeSpan.FromMinutes(30);
            _dirty = true;
            return ReservedLine(offer);
        }

        return Loc.GetString("wg-hollow-no-work");
    }

    private string ReservedLine(WGContract offer) =>
        Loc.GetString("wg-hollow-follow-up", ("title", Title(offer)),
            ("minutes", (int) Math.Ceiling((offer.Deadline - _timing.CurTime).TotalMinutes)));
}
