using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Shared._NF.Bank;
using Content.Shared._WG.Traders;
using Content.Shared.Chemistry.Components;
using Content.Shared.Database;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Traders;

/// <summary>Traders who buy: they make an offer for what lies on the counter and pay it in cash.</summary>
public sealed partial class TraderBuyerSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private TraderSystem _trader = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TraderBuyerComponent, TraderActionEvent>(OnAction);
        SubscribeLocalEvent<TraderBuyerComponent, TraderConfirmedEvent>(OnConfirmed);
        SubscribeLocalEvent<TraderBuyerComponent, TraderConversationEndedEvent>(OnEnded);
    }

    private void OnEnded(Entity<TraderBuyerComponent> ent, ref TraderConversationEndedEvent args) => Forget(ent);

    private static void Forget(Entity<TraderBuyerComponent> ent)
    {
        ent.Comp.Offered = null;
        ent.Comp.Goods.Clear();
    }

    private void OnAction(Entity<TraderBuyerComponent> ent, ref TraderActionEvent args)
    {
        // Any other service taking over means an older offer is dead.
        Forget(ent);
        if (args.Action != TraderAction.SellGoods || args.Handled || !TryComp<TraderComponent>(ent, out var trader))
            return;

        args.Handled = true;
        var offers = Offers(ent, (ent, trader));
        if (offers.Count == 0)
        {
            var wants = ent.Comp.Wants.Where(want => want.Has + 1 <= want.Most).Select(want => Loc.GetString(want.Name)).ToList();
            _trader.SayAndShow((ent, trader), wants.Count == 0
                ? Loc.GetString("trader-buyer-enough")
                : Loc.GetString("trader-buyer-nothing", ("wants", string.Join(", ", wants))));
            return;
        }

        var money = offers.Sum(offer => offer.Money);
        ent.Comp.Offered = money;
        ent.Comp.Goods.AddRange(offers);
        _trader.AskConfirmation((ent, trader), Loc.GetString("trader-buyer-offer", ("count", offers.Sum(offer => offer.Count)), ("money", BankSystemExtensions.ToSpesoString(money))));
    }

    private void OnConfirmed(Entity<TraderBuyerComponent> ent, ref TraderConfirmedEvent args)
    {
        if (ent.Comp.Offered is not { } offered)
            return;

        var goods = ent.Comp.Goods.ToList();
        Forget(ent);
        if (!args.Accepted || !TryComp<TraderComponent>(ent, out var trader))
            return;

        // An offer stands while they think it over, for what it was made for and as long as all of that is there.
        var counter = _trader.GetZoneItems((ent, trader));
        if (!goods.TrueForAll(offer => counter.Contains(offer.Item) && IsAsOffered(offer)))
        {
            _trader.SayAndShow((ent, trader), Loc.GetString("trader-buyer-changed"));
            return;
        }

        foreach (var (item, want, count, _, _) in goods)
        {
            want.Has += count;
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.Customer):actor} sold {count} of {ToPrettyString(item)} to {ToPrettyString(ent)}");
            if (TryComp<StackComponent>(item, out var stack) && stack.Count > count)
                _stack.SetCount(item, stack.Count - count, stack);
            else
                QueueDel(item);
        }

        _trader.GiveChange((ent, trader), offered);
        _trader.SayAndShow((ent, trader), Loc.GetString("trader-buyer-thanks"));
    }

    private bool IsAsOffered(TraderOffer offer)
    {
        return !EntityManager.IsQueuedForDeletion(offer.Item) && !HoldsSomething(offer.Item) && (CompOrNull<StackComponent>(offer.Item)?.Count ?? 1) >= offer.Count
               && _pricing.GetPrice(offer.Item, includeContents: false) >= offer.Value;
    }

    /// <summary>Whether there is anything in it that would be gone with it. What it is made of itself doesn't count.</summary>
    private bool HoldsSomething(EntityUid uid)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in _containers.GetAllContainers(uid, manager))
        {
            if (container.ContainedEntities.Any(thing => !HasComp<SolutionComponent>(thing)))
                return true;
        }

        return false;
    }

    /// <summary>What a trader would give for the goods on his counter, each one a little less than the one before.</summary>
    public List<TraderOffer> Offers(Entity<TraderBuyerComponent> ent, Entity<TraderComponent> trader)
    {
        UseUp(ent);
        var has = ent.Comp.Wants.ToDictionary(want => want, want => want.Has);
        var offers = new List<TraderOffer>();
        foreach (var item in _trader.GetZoneItems(trader))
        {
            if (EntityManager.IsQueuedForDeletion(item) || ent.Comp.Wants.Find(want => _whitelist.IsWhitelistPass(want.Whitelist, item)) is not { } want)
                continue;

            // What is inside of it would be gone with it, worth something or not.
            if (HoldsSomething(item))
                continue;

            var value = _pricing.GetPrice(item, includeContents: false);
            var there = CompOrNull<StackComponent>(item)?.Count ?? 1;
            var count = Math.Min(there, (int) (want.Most - has[want]));
            var money = 0d;
            for (var i = 0; i < count; i++)
            {
                money += value / there * Rate(want, has[want] + i, ent.Comp.Eager);
            }

            if ((int) money <= 0)
                continue;

            has[want] += count;
            offers.Add(new TraderOffer(item, want, count, (int) money, value));
        }

        return offers;
    }

    /// <summary>What a trader buys, and how many more of each he would take now.</summary>
    public List<(TraderWant Want, int More)> Needs(Entity<TraderBuyerComponent> ent)
    {
        UseUp(ent);
        return ent.Comp.Wants.ConvertAll(want => (want, Math.Max(0, (int) (want.Most - want.Has))));
    }

    /// <summary>Has a trader use up all he has bought at once.</summary>
    public void UseAll(Entity<TraderBuyerComponent> ent)
    {
        foreach (var want in ent.Comp.Wants)
        {
            want.Has = 0;
        }
    }

    /// <summary>What share of its value somebody pays for one more, with so many there already.</summary>
    public static float Rate(TraderWant want, float has, float eager)
    {
        var need = want.Most <= 0 ? 0f : 1f - Math.Clamp(has / want.Most, 0f, 1f);
        return want.Rate * (1f + eager * need);
    }

    /// <summary>People use what they have bought, so after a while they want more.</summary>
    private void UseUp(Entity<TraderBuyerComponent> ent)
    {
        var now = _timing.CurTime;
        var share = ent.Comp.UseHours <= 0 ? 0f : (float) ((now - ent.Comp.UsedAt).TotalHours / ent.Comp.UseHours);
        ent.Comp.UsedAt = now;
        foreach (var want in ent.Comp.Wants)
        {
            want.Has = MathF.Max(0f, want.Has - want.Most * share);
        }
    }
}
