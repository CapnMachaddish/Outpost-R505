using System.Linq;
using Content.Server._WG.Contracts;
using Content.Server._WG.ShipCommand;
using Content.Server._WG.Traders;
using Content.Server._EstacaoPirata.OpenTriggeredStorageFill;
using Content.Server.Administration.Logs;
using Content.Server.Storage.Components;
using Content.Shared._WG.ShipCommand;
using Content.Shared._WG.Traders;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction.Components;
using Content.Shared.Containers;
using Content.Shared.Database;
using Content.Shared.EntityTable;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceGoblin.Haggle;

/// <summary>
/// Haggling over a shopkeeper's counter. The customer asks for a percentage, the shopkeeper offers less, and they settle or
/// push for more, up to three offers. The more they ask for, the sooner a push annoys the shopkeeper. A deal goes for one
/// purchase, takes the place of a contract discount and never adds to one.
/// </summary>
public sealed partial class WGHaggleSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TraderSystem _trader = default!;
    [Dependency] private WGGoblinBodySystem _body = default!;

    /// <summary>The most a deal takes off, in percent.</summary>
    public const int MostPercent = 10;

    /// <summary>The most a deal takes off one purchase, in thalers.</summary>
    public const int MostOff = 1000;

    /// <summary>What an annoyed shopkeeper adds, in percent.</summary>
    public const int Annoyance = 10;

    /// <summary>The shopkeeper's last offer. It is what was asked for.</summary>
    public const int LastOffer = 3;

    private static readonly TimeSpan TryEvery = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan AnnoyedFor = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DealFor = TimeSpan.FromMinutes(15);

    private static readonly SpriteSpecifier HaggleIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/scale-balanced.svg.192dpi.png"));

    /// <summary>How deep goods are looked into. Anything packed deeper than this gets no deal.</summary>
    private const int MostNested = 4;

    /// <summary>What was found out about goods, by prototype.</summary>
    private readonly Dictionary<string, bool> _barred = new();

    /// <summary>Whether the last terms that were asked for came from a deal.</summary>
    private bool _dealApplied;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TraderShopComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGHaggleShopComponent, TraderActionEvent>(OnAction);
        SubscribeLocalEvent<WGHaggleShopComponent, TraderTextEnteredEvent>(OnAsked);
        SubscribeLocalEvent<WGHaggleShopComponent, TraderConfirmedEvent>(OnAnswered);
        SubscribeLocalEvent<WGHaggleShopComponent, TraderConversationEndedEvent>(OnEnded);
        // The contracts' terms come first, so that a deal can take their place. A deal is looked up before they spend a chit.
        SubscribeLocalEvent<WGServiceTermsEvent>(OnTerms, after: [typeof(WGContractSystem)]);
        SubscribeLocalEvent<WGServiceChargedEvent>(OnCharged, before: [typeof(WGContractSystem)]);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _barred.Clear());
    }

    #region Talking

    private void OnGetVerbs(Entity<TraderShopComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<WGHagglerComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-goblin-haggle-verb"),
            Message = Loc.GetString("wg-goblin-haggle-verb-message"),
            Icon = HaggleIcon,
            Act = () => TryStart(ent, user),
        });
    }

    /// <summary>Has a goblin start haggling with a shopkeeper. The try only counts once they name a number.</summary>
    public bool TryStart(EntityUid shop, EntityUid user)
    {
        if (!HasComp<WGHagglerComponent>(user) || !HasComp<TraderShopComponent>(shop) || !TryComp<TraderComponent>(shop, out var trader))
            return false;

        if (Refusal(shop, user) is { } refusal)
        {
            _popup.PopupEntity(refusal, shop, user);
            return false;
        }

        if (!_trader.TryStartConversation((shop, trader), user))
            return false;

        if (trader.Confirming || trader.TextPrompt != null || trader.ReplyAt != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-goblin-haggle-busy"), shop, user);
            return false;
        }

        // Any other question the trader had open is dead, as with every service.
        var haggling = EnsureComp<WGHaggleShopComponent>(shop);
        var action = new TraderActionEvent(shop, user, TraderAction.Haggle, null);
        RaiseLocalEvent(shop, ref action);

        haggling.Round = new WGHaggleRound { Customer = user };
        _trader.AskText((shop, trader), Loc.GetString("wg-goblin-haggle-ask", ("most", MostPercent)),
            Loc.GetString("wg-goblin-haggle-ask-placeholder", ("most", MostPercent)), 3);
        return true;
    }

    private string? Refusal(EntityUid shop, EntityUid user)
    {
        if (_body.Refusal(user) is { } body)
            return Loc.GetString(body);

        if (!_blocker.CanSpeak(user))
            return Loc.GetString("wg-goblin-haggle-mute");

        if (Transform(shop).GridUid is { } grid && HasComp<WGShipCommandComponent>(grid))
            return Loc.GetString("wg-goblin-haggle-owned");

        if (RecordOf(shop, user) is { } record && record.NextTry > _timing.CurTime)
            return Loc.GetString("wg-goblin-haggle-wait", ("minutes", (int) Math.Ceiling((record.NextTry - _timing.CurTime).TotalMinutes)));

        return null;
    }

    private WGHaggleRecord? RecordOf(EntityUid shop, EntityUid user)
    {
        return CompOrNull<WGHaggleShopComponent>(shop)?.Records.GetValueOrDefault(_body.PlayerKey(user));
    }

    /// <summary>Another service has the counter now.</summary>
    private void OnAction(Entity<WGHaggleShopComponent> ent, ref TraderActionEvent args)
    {
        ent.Comp.Round = null;
    }

    /// <summary>Walking off ends the haggling with no deal. The try is spent all the same.</summary>
    private void OnEnded(Entity<WGHaggleShopComponent> ent, ref TraderConversationEndedEvent args)
    {
        ent.Comp.Round = null;
    }

    private void OnAsked(Entity<WGHaggleShopComponent> ent, ref TraderTextEnteredEvent args)
    {
        if (ent.Comp.Round is not { Asked: 0 } round || round.Customer != args.Customer || !TryComp<TraderComponent>(ent, out var trader))
            return;

        if (!int.TryParse(args.Text?.Trim().TrimEnd('%'), out var asked) || asked < 1)
        {
            ent.Comp.Round = null;
            _trader.SayAndShow((ent.Owner, trader), Loc.GetString(args.Text == null ? "wg-goblin-haggle-backed-out" : "wg-goblin-haggle-no-number"));
            return;
        }

        round.Asked = Math.Min(asked, MostPercent);
        round.Number = 1;

        var key = _body.PlayerKey(args.Customer);
        if (!ent.Comp.Records.TryGetValue(key, out var record))
            ent.Comp.Records[key] = record = new WGHaggleRecord();

        record.NextTry = _timing.CurTime + TryEvery;
        MakeOffer(ent, trader, round);
    }

    /// <summary>What the shopkeeper offers of what was asked: two fifths, then seven tenths, then all of it.</summary>
    public static int Offer(int asked, int number)
    {
        return number >= LastOffer ? asked : (asked * (number <= 1 ? 4 : 7) + 9) / 10;
    }

    /// <summary>How likely a push for the next offer is to annoy the shopkeeper: up to 30%, then up to 50%.</summary>
    public static float Risk(int asked, int number)
    {
        return asked * (number <= 1 ? 0.03f : 0.05f);
    }

    /// <summary>Names the next offer, or settles if there is no more to push for.</summary>
    private void MakeOffer(Entity<WGHaggleShopComponent> ent, TraderComponent trader, WGHaggleRound round)
    {
        var offer = Offer(round.Asked, round.Number);
        if (offer >= round.Asked)
        {
            Settle(ent, trader, round, offer);
            return;
        }

        var mood = Risk(round.Asked, round.Number) switch
        {
            < 0.12f => "calm",
            < 0.25f => "wary",
            _ => "cross",
        };
        _trader.AskConfirmation((ent.Owner, trader), Loc.GetString("wg-goblin-haggle-offer", ("percent", offer), ("mood", mood)));
    }

    /// <summary>Yes is a push for more, and anything else takes what is on the table.</summary>
    private void OnAnswered(Entity<WGHaggleShopComponent> ent, ref TraderConfirmedEvent args)
    {
        if (ent.Comp.Round is not { Asked: > 0 } round || round.Customer != args.Customer || !TryComp<TraderComponent>(ent, out var trader))
            return;

        if (!args.Accepted)
        {
            Settle(ent, trader, round, Offer(round.Asked, round.Number));
            return;
        }

        if (_random.Prob(Risk(round.Asked, round.Number)))
        {
            Annoy(ent, trader, round);
            return;
        }

        round.Number++;
        MakeOffer(ent, trader, round);
    }

    private void Settle(Entity<WGHaggleShopComponent> ent, TraderComponent trader, WGHaggleRound round, int percent)
    {
        ent.Comp.Round = null;
        if (RecordOf(ent, round.Customer) is not { } record)
            return;

        record.Percent = percent;
        record.DealUntil = _timing.CurTime + DealFor;
        _trader.SayAndShow((ent.Owner, trader), Loc.GetString("wg-goblin-haggle-deal", ("percent", percent), ("most", MostOff),
            ("minutes", (int) DealFor.TotalMinutes)));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(round.Customer):actor} haggled {percent}% off with {ToPrettyString(ent.Owner):target}");
    }

    private void Annoy(Entity<WGHaggleShopComponent> ent, TraderComponent trader, WGHaggleRound round)
    {
        ent.Comp.Round = null;
        if (RecordOf(ent, round.Customer) is not { } record)
            return;

        record.Percent = 0;
        record.AnnoyedUntil = _timing.CurTime + AnnoyedFor;
        _trader.SayAndShow((ent.Owner, trader), Loc.GetString("wg-goblin-haggle-annoyed", ("percent", Annoyance),
            ("minutes", (int) AnnoyedFor.TotalMinutes)));
    }

    #endregion

    #region Prices

    /// <summary>
    /// An annoyed shopkeeper adds to every price. A deal takes the place of a contract discount if it is better, and comes
    /// off beside a bad-standing surcharge. With a chit in hand the chit goes first, and the deal waits.
    /// </summary>
    private void OnTerms(ref WGServiceTermsEvent ev)
    {
        _dealApplied = false;
        if (ev.Kind != WGShipServiceKind.Counter || ev.BasePrice <= 0 || ev.Refusal != null || RecordOf(ev.Service, ev.Customer) is not { } record)
            return;

        if (record.AnnoyedUntil > _timing.CurTime)
        {
            ev.Multiplier *= 1f + Annoyance / 100f;
            ev.Rule = Loc.GetString("wg-goblin-haggle-rule-annoyed");
            return;
        }

        if (record.Percent <= 0 || record.DealUntil <= _timing.CurTime || ev.Spent != null || ev.Goods == null
            || !TryComp<WGHagglerComponent>(ev.Customer, out var haggler) || ev.Goods.Any(id => IsBarred(id, haggler.Barred)))
            return;

        var share = Math.Min(record.Percent / 100f, (float) MostOff / ev.BasePrice);
        var multiplier = Math.Max(1f, ev.Multiplier) - share;
        if (multiplier >= ev.Multiplier)
            return;

        ev.Multiplier = multiplier;
        ev.Rule = Loc.GetString("wg-goblin-haggle-rule");
        _dealApplied = true;
    }

    /// <summary>A deal is gone with the first purchase it was used on.</summary>
    private void OnCharged(ref WGServiceChargedEvent ev)
    {
        if (RecordOf(ev.Service, ev.Customer) is not { Percent: > 0 } record)
            return;

        var terms = new WGServiceTermsEvent(ev.Service, ev.Customer, ev.Kind) { BasePrice = ev.BasePrice, Goods = ev.Goods };
        RaiseLocalEvent(ref terms);
        if (_dealApplied)
            record.Percent = 0;
    }

    /// <summary>Whether goods are a weapon or a vehicle, or hold one, however they are filled.</summary>
    private bool IsBarred(string id, HashSet<string> barred)
    {
        // The shop window asks for every line each second.
        if (!_barred.TryGetValue(id, out var known))
            _barred[id] = known = Holds(id, barred, 0);

        return known;
    }

    private bool Holds(string id, HashSet<string> barred, int depth)
    {
        if (depth > MostNested || !_prototypes.TryIndex<EntityPrototype>(id, out var prototype))
            return true;

        return prototype.Components.Keys.Any(barred.Contains) || Inside(prototype).Any(inside => Holds(inside, barred, depth + 1));
    }

    /// <summary>Everything that goods may come with or turn into.</summary>
    private IEnumerable<string> Inside(EntityPrototype prototype)
    {
        var found = new List<string>();
        if (prototype.TryComp<FlatpackComponent>(out var flatpack, _factory) && flatpack.Entity is { } packed)
            found.Add(packed);

        if (prototype.TryComp<StorageFillComponent>(out var storage, _factory))
            AddEntries(found, storage.Contents);

        if (prototype.TryComp<OpenTriggeredStorageFillComponent>(out var opened, _factory))
            AddEntries(found, opened.Contents);

        if (prototype.TryComp<SpawnItemsOnUseComponent>(out var bundle, _factory))
            AddEntries(found, bundle.Items);

        if (prototype.TryComp<ContainerFillComponent>(out var filled, _factory))
        {
            foreach (var ids in filled.Containers.Values)
            {
                found.AddRange(ids);
            }
        }

        if (prototype.TryComp<EntityTableContainerFillComponent>(out var tables, _factory))
        {
            foreach (var table in tables.Containers.Values)
            {
                foreach (var (spawn, _) in _tables.ListSpawns(table))
                {
                    found.Add(spawn);
                }
            }
        }

        return found.Distinct();
    }

    private static void AddEntries(List<string> found, List<EntitySpawnEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.PrototypeId is { } id)
                found.Add(id);
        }
    }

    #endregion
}
