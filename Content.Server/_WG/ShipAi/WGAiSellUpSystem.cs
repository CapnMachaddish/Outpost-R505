using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Bank;
using Content.Server._NF.CryoSleep;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.AiCores;
using Content.Server._WG.Companies;
using Content.Server._WG.CoreUpload;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.Feedback;
using Content.Server._WG.Shipyard;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Containers;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipAi;

/// <summary>What a station pays an AI for its ship, which of its shipyards buys it and under which console's listing.</summary>
public sealed record WGAiSaleOffer(EntityUid Ship, EntityUid Card, EntityUid Shipyard, EntProtoId Listing, string ShipName, string StationName, int Price);

/// <summary>
/// Lets the AI of the player who bought a ship sell it from the helm, docked at a station with a shipyard, or from the
/// shift-end panel. The sale is the shipyard's own, with its price, tax and rules. The core goes with the ship, so the sale
/// ends the AI's round.
/// </summary>
public sealed partial class WGAiSellUpSystem : EntitySystem
{
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private FeedbackSystem _feedback = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private WGAiCoreLossSystem _coreLoss = default!;
    [Dependency] private WGAiDeedSystem _deeds = default!;
    [Dependency] private AiRemoteControlSystem _remotes = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private WGBorgRadioKeysServerSystem _radioKeys = default!;
    [Dependency] private WGCoreUploadSystem _uploads = default!;

    /// <summary>How long a player waits between two quotes, and between two attempts to sell. Each appraises the whole ship.</summary>
    private static readonly TimeSpan AnswerInterval = TimeSpan.FromSeconds(2);

    /// <summary>The last answer each player got, which their window shows until they may ask again.</summary>
    private readonly Dictionary<NetUserId, (EntityUid Ai, TimeSpan Next, WGAiSellUpEuiState State)> _answers = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextAttempt = new();
    private readonly HashSet<WGAiSellUpEui> _windows = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleConsoleComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        // Before the used lot copies the ship.
        SubscribeLocalEvent<ShipSoldEvent>(OnShipSold, before: [typeof(UsedShipMarketSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _answers.Clear();
        _nextAttempt.Clear();
    }

    /// <summary>
    /// A window that says no asks again once its answer has run out, as the ship may have docked since. An offer stays as
    /// it is: a sale is checked and priced afresh anyway.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var window in _windows)
        {
            if (_answers.TryGetValue(window.Player.UserId, out var last) && !last.State.CanSell && _timing.CurTime >= last.Next &&
                window.Player.AttachedEntity == last.Ai)
                window.StateDirty();
        }
    }

    /// <summary>Keeps an open window up to date.</summary>
    public void Track(WGAiSellUpEui window) => _windows.Add(window);

    /// <summary>Forgets a window that was closed.</summary>
    public void Untrack(WGAiSellUpEui window) => _windows.Remove(window);

    /// <summary>What a player's window shows: a new quote, or the last answer if that was a moment ago.</summary>
    public WGAiSellUpEuiState GetAnswer(ICommonSession player, EntityUid ai, EntityUid helm)
    {
        if (_answers.TryGetValue(player.UserId, out var last) && last.Ai == ai && _timing.CurTime < last.Next)
            return last.State;

        TryGetOffer(ai, helm, out var offer, out var refusal);
        return Remember(player, ai, offer, refusal);
    }

    /// <summary>A player's attempt to sell from their window. Null when it came too soon after the last and was ignored.</summary>
    public bool? Attempt(ICommonSession player, EntityUid ai, EntityUid helm)
    {
        if (_nextAttempt.TryGetValue(player.UserId, out var next) && _timing.CurTime < next)
            return null;

        _nextAttempt[player.UserId] = _timing.CurTime + AnswerInterval;
        if (TrySell(ai, helm, out var offer, out var refusal))
        {
            _answers.Remove(player.UserId);
            return true;
        }

        Remember(player, ai, offer, refusal);
        return false;
    }

    private WGAiSellUpEuiState Remember(ICommonSession player, EntityUid ai, WGAiSaleOffer? offer, string? refusal)
    {
        var state = new WGAiSellUpEuiState(offer?.ShipName ?? ShipName(ai), offer?.StationName ?? string.Empty, offer?.Price ?? 0, offer != null, refusal);
        _answers[player.UserId] = (ai, _timing.CurTime + AnswerInterval, state);
        return state;
    }

    private void OnGetVerbs(Entity<ShuttleConsoleComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryGetOwnShip(args.User, ent, out _, out _) || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var ai = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-ship-ai-sell-verb"),
            Act = () => _eui.OpenEui(new WGAiSellUpEui(ai, ent, this), actor.PlayerSession),
        });
    }

    /// <summary>Whether an AI is played by whoever bought the ship. Any other AI put into the core flies it, but can't cash it in.</summary>
    private bool IsBuyer(EntityUid ai, EntityUid ship)
    {
        return TryComp<ActorComponent>(_stationAi.WGBodyOf(ai), out var actor) && CompOrNull<ShipOwnershipComponent>(ship)?.OwnerUserId == actor.PlayerSession.UserId;
    }

    /// <summary>
    /// Whether a body is an AI that may sell its ship at the end of the shift, in its core or out in a cyborg: the player who
    /// bought the ship plays it, and its core is aboard with the deed.
    /// </summary>
    public bool TryGetSeller(EntityUid body, out EntityUid ai, out EntityUid card)
    {
        ai = default;
        card = default;
        if (_stationAi.WGAiIn(body) is not { } found || TerminatingOrDeleted(found) || !_deeds.TryGetCard(found, out card) ||
            !_deeds.TryGetCore(found, out var core) || !_shipyard.TryGetDeedShip(card, out var ship) ||
            Transform(core).GridUid != ship || !IsBuyer(found, ship))
            return false;

        ai = found;
        return true;
    }

    /// <summary>
    /// Sells an AI's ship from the shift-end panel, wherever it is, by the rules of any owner's sale there. An AI out in a
    /// cyborg comes back to its core first, as it is the one that is paid. Then its round ends.
    /// </summary>
    public bool TryShiftEndSell(EntityUid body, EntityUid ai, out string? refusal)
    {
        if (!CanBePaid(ai, out refusal))
            return false;

        refusal = Loc.GetString("wg-ship-ai-sell-refused");
        if (!_deeds.TryGetCard(ai, out var card) || !_shipyard.CanShiftEndSell(card, out _, out var console, out refusal))
            return false;

        if (body != ai)
        {
            _remotes.ReturnMindIntoAi(body);
            _radioKeys.RestoreAfterAi(body);
        }

        if (!TryComp<ActorComponent>(ai, out var actor))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-refused");
            return false;
        }

        var session = actor.PlayerSession;
        var ship = ShipName(ai);
        var station = _station.GetOwningStation(console) is { } owner ? Name(owner) : string.Empty;
        if (!_shipyard.TryShiftEndAiSell(ai, card, out var paid, out refusal))
        {
            refusal ??= Loc.GetString("wg-ship-ai-sell-refused");
            return false;
        }

        Finish(session, ai, console, ship, station, paid);
        return true;
    }

    /// <summary>
    /// Whether the bank takes deposits and knows the AI's account. Otherwise a sale would take the ship and pay the AI
    /// nothing.
    /// </summary>
    private bool CanBePaid(EntityUid ai, [NotNullWhen(false)] out string? refusal)
    {
        refusal = null;
        if (!_cfg.GetCVar(MonoCVars.DepositEnabled))
            refusal = Loc.GetString("wg-ship-ai-sell-no-deposits");
        else if (!HasComp<BankAccountComponent>(ai) || !TryComp<ActorComponent>(_stationAi.WGBodyOf(ai), out var actor)
                 || !_bank.TryGetBalance(actor.PlayerSession, out _))
            refusal = Loc.GetString("wg-ship-ai-sell-no-account");

        return refusal == null;
    }

    /// <summary>Ghosts the player of an AI whose ship is sold under it, at the station. Its brain stays with the core.</summary>
    public void GhostAi(EntityUid ai, EntityUid console, EntityCoordinates to)
    {
        var session = CompOrNull<ActorComponent>(ai)?.PlayerSession;
        if (LeaveRound(ai, console) is { } ghost)
            _transform.SetCoordinates(ghost, to);
        if (session != null)
            _chat.DispatchServerMessage(session, Loc.GetString("wg-ship-ai-ship-sold"));
    }

    /// <summary>The ship an AI owns, when it sits in that ship's core, bolted down, and this is the ship's helm.</summary>
    private bool TryGetOwnShip(EntityUid ai, EntityUid helm, out EntityUid ship, out EntityUid card)
    {
        ship = default;
        if (!_deeds.TryGetCard(ai, out card) || !_deeds.TryGetCore(ai, out var core) || TerminatingOrDeleted(helm) ||
            CompOrNull<ShuttleDeedComponent>(card)?.ShuttleUid is not { } owned || TerminatingOrDeleted(owned))
            return false;

        ship = owned;
        var xform = Transform(core);
        return xform.Anchored && xform.GridUid == ship && Transform(helm).GridUid == ship;
    }

    /// <summary>The name of the ship an AI holds the deed of.</summary>
    public string ShipName(EntityUid ai)
    {
        return _deeds.TryGetCard(ai, out var card) ? _shipyard.GetDeedName(card) ?? string.Empty : string.Empty;
    }

    /// <summary>The best price among the shipyards of the station the ship is docked to that would serve the AI.</summary>
    public bool TryGetOffer(EntityUid ai, EntityUid helm, [NotNullWhen(true)] out WGAiSaleOffer? offer, [NotNullWhen(false)] out string? refusal)
    {
        offer = null;
        refusal = null;
        if (!TryGetOwnShip(ai, helm, out var ship, out var card))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-not-owner");
            return false;
        }

        if (!IsBuyer(ai, ship))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-not-buyer");
            return false;
        }

        if (HasComp<WGCompanyHangarShipComponent>(ship))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-company");
            return false;
        }

        if (!CanBePaid(ai, out refusal))
            return false;

        if (!_shipyard.TryGetAiSaleShipyard(ai, card, ship, out var shipyard, out var listing, out var station, out var price, out var blocked))
        {
            refusal = blocked ?? Loc.GetString("wg-ship-ai-sell-no-shipyard");
            return false;
        }

        offer = new WGAiSaleOffer(ship, card, shipyard, listing, ShipName(ai), Name(station), price);
        return true;
    }

    /// <summary>Sells the ship, pays the AI and ends its round. A refusal leaves everything as it was.</summary>
    public bool TrySell(EntityUid ai, EntityUid helm, out string? refusal) => TrySell(ai, helm, out _, out refusal);

    private bool TrySell(EntityUid ai, EntityUid helm, out WGAiSaleOffer? offer, out string? refusal)
    {
        offer = null;
        // The money goes to the player in the core, so there has to be one.
        if (!TryComp<ActorComponent>(ai, out var actor))
        {
            refusal = Loc.GetString("wg-ship-ai-sell-not-owner");
            return false;
        }

        if (!TryGetOffer(ai, helm, out offer, out refusal))
            return false;

        var session = actor.PlayerSession;
        if (!_shipyard.TryAiSell(ai, offer.Card, offer.Shipyard, offer.Listing, out var paid, out refusal))
        {
            refusal ??= Loc.GetString("wg-ship-ai-sell-refused");
            return false;
        }

        Finish(session, ai, offer.Shipyard, offer.ShipName, offer.StationName, paid);
        return true;
    }

    /// <summary>Ends the round of an AI whose ship is sold, and tells its player what it got: null if the bank turned the money away.</summary>
    private void Finish(ICommonSession session, EntityUid ai, EntityUid console, string ship, string station, int? paid)
    {
        LeaveRound(ai, console);
        QueueDel(ai);
        if (paid is not { } price)
        {
            Log.Error($"The bank turned away what {session} was due for the ship {ship}.");
            _chat.DispatchServerMessage(session, Loc.GetString("wg-ship-ai-sell-unpaid", ("ship", ship), ("station", station)));
            return;
        }

        _chat.DispatchServerMessage(session, Loc.GetString("wg-ship-ai-sell-done", ("ship", ship), ("station", station),
            ("price", BankSystemExtensions.ToSpesoString(price))));
    }

    /// <summary>Makes an AI's player a ghost, as leaving by cryo would, with its shorter wait to respawn. Returns the ghost.</summary>
    private EntityUid? LeaveRound(EntityUid ai, EntityUid console)
    {
        // Someone who moved into the core has a body to go back to, and their round goes on.
        if (_uploads.TryComeHome(ai, "wg-core-home-sold") || !_mind.TryGetMind(ai, out var mindId, out var mind))
            return null;

        RaiseLocalEvent(ai, new CryosleepBeforeMindRemovedEvent(console, mind.UserId));
        _ghost.OnGhostAttempt(mindId, false, forced: true, mind: mind);
        // Their shift ends here as it does in a cryo pod, so they are asked the same.
        if (mind.UserId is { } user)
            _feedback.OfferSurvey(user);
        return mind.CurrentEntity is { } ghost && HasComp<GhostComponent>(ghost) ? ghost : null;
    }

    /// <summary>
    /// A sold ship gets back the brain its core is made with, so the next owner's core can be played: a job AI's stays
    /// empty for good. So does a core with no brain, such as after a shift-end sale, which moves everyone off the ship
    /// first. The AI that sold it waits at the shipyard until it has been paid. One that is out in a cyborg when someone else
    /// sells the ship stays in it as a plain cyborg, as it does when its core is destroyed.
    /// </summary>
    private void OnShipSold(ref ShipSoldEvent args)
    {
        var used = new List<(EntityUid Core, EntityUid? Brain)>();
        var cores = EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
        while (cores.MoveNext(out var core, out var comp, out var xform))
        {
            if (xform.GridUid != args.Shuttle)
                continue;

            if (!_stationAi.TryGetHeld((core, comp), out var brain))
                used.Add((core, null));
            else
            {
                // At once: its core stands in the sold hull for some ticks yet, and an AI that went back in would go with it.
                // Someone who moved into it and is out in a cyborg goes to their own living body instead.
                if (brain != _shipyard.SellingAi)
                    _uploads.TryComeHome(brain, "wg-core-home-sold");
                _coreLoss.LetGo(brain);
                if (HasComp<WGShipAiBrainComponent>(brain) || brain == _shipyard.SellingAi)
                    used.Add((core, brain));
            }
        }

        foreach (var (core, held) in used)
        {
            if (held is { } brain)
            {
                var seat = _container.GetContainer(core, StationAiCoreComponent.Container);
                if (HasComp<ActorComponent>(brain))
                    _container.Remove(brain, seat, force: true, destination: Transform(args.Console).Coordinates);
                else
                    Del(brain);
            }

            if (Prototype(core) is { } proto && proto.TryComp<ContainerFillComponent>(out var fill, Factory) &&
                fill.Containers.TryGetValue(StationAiCoreComponent.Container, out var stock) && stock.FirstOrDefault() is { } waiting)
                TrySpawnInContainer(waiting, core, StationAiCoreComponent.Container, out _);
        }
    }
}
