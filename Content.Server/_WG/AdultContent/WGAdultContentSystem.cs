using System.Linq;
using Content.Server._Common.Consent;
using Content.Server._WG.Genitals;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.AdultContent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Events;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Nutrition;
using Content.Shared.VendingMachines;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AdultContent;

/// <summary>
/// Sends what adult things really are only to players who may see it, and takes it back from use when a player turns Adult
/// content off: their machine window closes and adult clothing comes off them.
/// </summary>
public sealed partial class WGAdultContentSystem : SharedWGAdultContentSystem
{
    [Dependency] private GenitalsSystem _genitals = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerConsentManager _consents = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>What an adult drink tastes of to someone with Adult content off.</summary>
    private static readonly ProtoId<FlavorPrototype> PlainFlavor = "WGPlainDrink";

    /// <summary>Bodies a mind has just entered. Its player's switch reaches the body after the event.</summary>
    private readonly HashSet<EntityUid> _entered = new();

    /// <summary>A player saved their toggles, so things that need one of their own may have a new viewer.</summary>
    private bool _toggled;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAdultContentComponent, ComponentGetStateAttemptEvent>(OnGetStateAttempt);
        SubscribeLocalEvent<WGAdultContentComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGAdultContentComponent, BoundUserInterfaceMessageAttempt>(OnUiMessageAttempt);
        SubscribeLocalEvent<AdultViewerChangedEvent>(OnViewerChanged);
        SubscribeLocalEvent<GenitalConsentChangedEvent>(OnConsentChanged);
        SubscribeLocalEvent<InventoryComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<FlavorProfileModificationEvent>(OnFlavors);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, _ => ResendAll());
        _consents.OnConsentUpdated += OnToggles;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _consents.OnConsentUpdated -= OnToggles;
    }

    private void OnToggles(ICommonSession player, PlayerConsentSettings settings)
    {
        _toggled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var body in _entered)
        {
            if (!TerminatingOrDeleted(body))
                TakeOffRefused(body);
        }

        _entered.Clear();
        if (!_toggled)
            return;

        _toggled = false;
        ResendAll(true);
    }

    /// <summary>
    /// Runs on PVS worker threads, so it only reads. A replay has no player and is never asked, so it holds every look; the
    /// client that plays one has no consent settings and shows the plain things.
    /// </summary>
    private void OnGetStateAttempt(Entity<WGAdultContentComponent> ent, ref ComponentGetStateAttemptEvent args)
    {
        if (args.Player is { } player
            && (!_genitals.IsAdultViewer(player) || ent.Comp.Toggle is { } toggle && !_genitals.HasToggle(player, toggle)))
            args.Cancelled = true;
    }

    /// <summary>
    /// Has the look sent, and lists what a vending machine's adult stock really is, for the window of a player who may
    /// open it.
    /// </summary>
    private void OnStartup(Entity<WGAdultContentComponent> ent, ref ComponentStartup args)
    {
        // A client is taken to have what comes from the prototype, but it leaves the look out when it reads one.
        Dirty(ent);

        if (!TryComp<VendingMachineComponent>(ent, out var vending)
            || !_proto.TryIndex<VendingMachineInventoryPrototype>(vending.PackPrototypeId, out var pack))
        {
            return;
        }

        var ids = pack.StartingInventory.Keys
            .Concat(pack.EmaggedInventory?.Keys ?? Enumerable.Empty<string>())
            .Concat(pack.ContrabandInventory?.Keys ?? Enumerable.Empty<string>());
        foreach (var id in ids)
        {
            if (_proto.TryIndex<EntityPrototype>(id, out var item)
                && item.TryComp<WGAdultContentComponent>(out var content, EntityManager.ComponentFactory)
                && content.Look != null)
            {
                ent.Comp.Stock[id] = content.Look;
            }
        }
    }

    /// <summary>A window that is still open buys nothing for a player who has turned Adult content off.</summary>
    private void OnUiMessageAttempt(Entity<WGAdultContentComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is VendingMachineUiKey && !Consent.ExaminerMayRead(args.Actor))
            args.Cancel();
    }

    /// <summary>Resends every look to a new viewer, who has no copy; closes the adult machine a former one has open.</summary>
    private void OnViewerChanged(ref AdultViewerChangedEvent ev)
    {
        if (ev.Allowed)
        {
            ResendAll();
            return;
        }

        if (ev.Session.AttachedEntity is not { } user)
            return;

        foreach (var (machine, key) in _ui.GetActorUis(user).ToArray())
        {
            if (key is VendingMachineUiKey && HasComp<WGAdultContentComponent>(machine))
                _ui.CloseUi(machine, key, user);
        }
    }

    /// <summary>Resends every look, or only those that need a toggle of their own.</summary>
    private void ResendAll(bool toggled = false)
    {
        var query = AllEntityQuery<WGAdultContentComponent>();
        while (query.MoveNext(out var uid, out var content))
        {
            if (!TerminatingOrDeleted(uid) && (!toggled || content.Toggle != null))
                Dirty(uid, content);
        }
    }

    private void OnConsentChanged(ref GenitalConsentChangedEvent ev)
    {
        TakeOffRefused(ev.Body);
    }

    /// <summary>Another player may have entered the body, and one with the switch off raises no change to it.</summary>
    private void OnMindAdded(Entity<InventoryComponent> ent, ref MindAddedMessage args)
    {
        _entered.Add(ent);
    }

    /// <summary>
    /// Adult clothing drops off a body whose player has the switch off. A body without a player has no switch, so it stays
    /// on that until someone enters it.
    /// </summary>
    private void TakeOffRefused(EntityUid body)
    {
        if (Consent.HasMaster(body)
            || !_mind.TryGetMind(body, out _, out _)
            || !TryComp<InventoryComponent>(body, out var inventory))
        {
            return;
        }

        var worn = new List<string>();
        var slots = _inventory.GetSlotEnumerator((body, inventory), SlotFlags.WITHOUT_POCKET);
        while (slots.NextItem(out var item, out var slot))
        {
            if (HasComp<WGAdultContentComponent>(item))
                worn.Add(slot.Name);
        }

        foreach (var slot in worn)
        {
            _inventory.TryUnequip(body, slot, silent: true, force: true);
        }
    }

    private void OnFlavors(FlavorProfileModificationEvent ev)
    {
        if (Consent.ExaminerMayRead(ev.User))
            return;

        var removed = ev.Flavors.RemoveWhere(id => _proto.TryIndex<FlavorPrototype>(id, out var flavor) && flavor.WgAdult);
        if (removed > 0)
            ev.Flavors.Add(PlainFlavor);
    }
}
