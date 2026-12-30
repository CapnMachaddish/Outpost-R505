using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.VendingMachines;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Standalone terminals and their construction kits use the same kill switch.</summary>
[RegisterComponent]
public sealed partial class WGLustTerminalComponent : Component
{
    [DataField] public bool Packed;
}

/// <summary>Separate stock prevents the public vending UI, breakage and emag paths from dispensing private items.</summary>
[RegisterComponent]
public sealed partial class WGLustStockComponent : Component
{
    internal readonly Dictionary<string, int> Sold = new();
}

/// <summary>Private cash catalogue on powered Booze-O-Mats. Every sale rechecks the buyer and terminal.</summary>
public sealed partial class LustVendorSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _time = default!;

    private sealed record Visit(EntityUid User, EntityUid Machine, int Token, int Cash, bool Gear, bool Drinks);
    private readonly Dictionary<ICommonSession, Visit> _visits = new();
    private int _token;
    private TimeSpan _nextCheck;

    private static readonly LustProduct[] Equipment =
    {
        new("WGLustVendorFlatpack", 1500, 1),
        new("WGInteractionWand", 140, 5),
        new("WGInteractionBrush", 65, 5),
        new("WGInteractionBeads", 90, 5),
        new("WGInteractionBullet", 110, 5),
        new("WGInteractionPaddle", 85, 5),
        new("WGInteractionFlogger", 120, 5),
        new("WGInteractionProbe", 95, 5),
        new("WGInteractionRoller", 125, 5),
        new("WGInteractionBelt", 180, 3),
        new("WGInteractionKey", 30, 6),
        new("WGInteractionBell", 80, 4),
        new("WGMeridianClothingMaskMuzzleBallgag", 100, 3),
        new("WGMeridianClothingMaskMuzzleRing", 100, 3),
        new("WGMeridianClothingMaskGasBdsmMask", 175, 3),
    };

    private static readonly LustProduct[] Servings =
    {
        new("WGRoseglowGlass", 60, 6),
        new("WGSunbrightGlass", 60, 6),
        new("WGRoseglowTablet", 85, 4),
        new("WGSunbrightTablet", 85, 4),
        new("WGRoseglowProgram", 115, 3),
        new("WGSunbrightProgram", 115, 3),
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VendingMachineComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<WGLustTerminalComponent, MapInitEvent>((uid, _, _) =>
        {
            if (!Enabled)
                QueueDel(uid);
        });
        SubscribeLocalEvent<WGLustTerminalComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeNetworkEvent<LustOrder>(OnOrder);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _visits.Clear());
        Subs.CVar(_cfg, WolfgateCVars.LustVendor, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.NsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEquipment, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AphrodisiacsEnabled, OnFlag);
    }

    private bool Enabled => WolfgateCVars.AllowsAnatomy(_cfg) && _cfg.GetCVar(WolfgateCVars.IntimacyEnabled)
        && _cfg.GetCVar(WolfgateCVars.LustVendor);

    private void OnActivate(Entity<WGLustTerminalComponent> ent, ref ActivateInWorldEvent args)
    {
        if (ent.Comp.Packed || args.Handled || !Access(args.User, ent.Owner))
            return;

        args.Handled = true;
        Show(Comp<ActorComponent>(args.User).PlayerSession, args.User, ent.Owner);
    }

    private void OnFlag(bool enabled)
    {
        if (!enabled)
        {
            if (!Enabled)
            {
                var query = AllEntityQuery<WGLustTerminalComponent>();
                while (query.MoveNext(out var uid, out _))
                    QueueDel(uid);
            }
            foreach (var player in _visits.Keys.ToArray())
                Close(player);
        }
    }

    private bool Gear(EntityUid user) => _cfg.GetCVar(WolfgateCVars.IntimacyEquipment)
        && _consent.HasStrictConsent(user, "WGIntimacyGear");

    private bool Drinks(EntityUid user) => WolfgateCVars.AllowsAphrodisiacs(_cfg)
        && _consent.HasStrictConsent(user, "WGAphrodisiacs");

    private bool IsMachine(EntityUid machine) =>
        TryComp<WGLustTerminalComponent>(machine, out var terminal) && !terminal.Packed
        || TryComp<VendingMachineComponent>(machine, out var vend) && !vend.Broken && vend.PackPrototypeId == "BoozeOMatInventory";

    internal bool Access(EntityUid user, EntityUid machine) => Enabled
        && _sessions.Eligible(user) && HasComp<ActorComponent>(user) && (Gear(user) || Drinks(user))
        && !TerminatingOrDeleted(machine) && IsMachine(machine) && this.IsPowered(machine, EntityManager)
        && _blocker.CanInteract(user, machine) && _interaction.InRangeUnobstructed(user, machine, 1.5f, popup: false);

    private void OnVerbs(Entity<VendingMachineComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !Access(user, ent.Owner))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-lust-title"),
            Act = () =>
            {
                if (Access(user, ent.Owner))
                    Show(Comp<ActorComponent>(user).PlayerSession, user, ent.Owner);
            },
        });
    }

    private (EntityUid Id, int Count) Cash(EntityUid user)
    {
        (EntityUid Id, int Count) best = default;
        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (!EntityManager.IsQueuedForDeletion(item) && TryComp<StackComponent>(item, out var stack)
                && stack.StackTypeId == "Credit" && stack.Count > best.Count)
                best = (item, stack.Count);
        }
        return best;
    }

    private IEnumerable<LustProduct> Stock(EntityUid user, EntityUid machine)
    {
        var sold = EnsureComp<WGLustStockComponent>(machine).Sold;
        foreach (var item in (Gear(user) ? Equipment : Array.Empty<LustProduct>())
                     .Concat(Drinks(user) ? Servings : Array.Empty<LustProduct>()))
        {
            if (item.Id == "WGLustVendorFlatpack" && HasComp<WGLustTerminalComponent>(machine))
                continue;
            yield return item with { Stock = item.Stock - sold.GetValueOrDefault(item.Id) };
        }
    }

    private void Show(ICommonSession player, EntityUid user, EntityUid machine)
    {
        var cash = Cash(user).Count;
        _visits[player] = new Visit(user, machine, ++_token, cash, Gear(user), Drinks(user));
        RaiseNetworkEvent(new LustCatalogue(_token, Stock(user, machine).ToArray(), cash),
            Filter.SinglePlayer(player), recordReplay: false);
    }

    private void Close(ICommonSession player)
    {
        if (_visits.Remove(player, out var visit) && player.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new LustCatalogue(visit.Token, Array.Empty<LustProduct>(), 0),
                Filter.SinglePlayer(player), recordReplay: false);
    }

    private void OnOrder(LustOrder order, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!_visits.TryGetValue(player, out var visit) || visit.Token != order.Token)
            return;
        if (string.IsNullOrEmpty(order.Id) || player.AttachedEntity != visit.User || !Access(visit.User, visit.Machine))
        {
            Close(player);
            return;
        }

        Buy(visit.User, visit.Machine, order.Id);
        Show(player, visit.User, visit.Machine);
    }

    internal bool Buy(EntityUid user, EntityUid machine, string id)
    {
        if (!Access(user, machine))
            return false;
        var item = Stock(user, machine).FirstOrDefault(line => line.Id == id);
        var cash = Cash(user);
        if (item.Stock <= 0 || cash.Count < item.Price || !_stacks.Use(cash.Id, item.Price))
            return false;

        var sold = Comp<WGLustStockComponent>(machine).Sold;
        sold[id] = sold.GetValueOrDefault(id) + 1;
        var product = SpawnAtPosition(item.Id, Transform(user).Coordinates);
        _hands.TryPickupAnyHand(user, product);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_visits.Count == 0 || _time.CurTime < _nextCheck)
            return;
        _nextCheck = _time.CurTime + TimeSpan.FromSeconds(0.5);
        foreach (var (player, visit) in _visits.ToArray())
        {
            if (player.AttachedEntity != visit.User || !Access(visit.User, visit.Machine))
                Close(player);
            else if (Cash(visit.User).Count != visit.Cash || Gear(visit.User) != visit.Gear || Drinks(visit.User) != visit.Drinks)
                Show(player, visit.User, visit.Machine);
        }
    }
}
