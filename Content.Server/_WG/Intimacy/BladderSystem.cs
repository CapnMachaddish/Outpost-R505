using Content.Server.Fluids.EntitySystems;
using Content.Server.Popups;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Toilet.Components;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Private, round-local volume tied to the controlling player.</summary>
[RegisterComponent]
public sealed partial class WGBladderComponent : Component
{
    internal ICommonSession OwnerSession = default!;
    internal float Units;
    internal TimeSpan? Accident;
}

/// <summary>Only voluntary drinks fill a consenting adult's bladder. Release never touches the bloodstream.</summary>
public sealed partial class BladderSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IntimacyFluidSystem _fluids = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    internal const int Capacity = 60;
    private const string Reagent = "WGUrine";
    private const string Wet = "wg-absorbed";
    private TimeSpan _check;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBladderComponent, GetVerbsEvent<Verb>>(OnSelf);
        SubscribeLocalEvent<ToiletComponent, GetVerbsEvent<Verb>>((uid, _, args) => AddVerb(uid, args, "toilet"));
        SubscribeLocalEvent<RefillableSolutionComponent, GetVerbsEvent<Verb>>((uid, _, args) => AddVerb(uid, args, "vessel"));
        Subs.CVar(_cfg, WolfgateCVars.NsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.ClimaxEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyFluids, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.UrinationEnabled, OnFlag);
    }

    private void OnFlag(bool enabled)
    {
        if (enabled)
            return;
        var query = AllEntityQuery<WGBladderComponent>();
        while (query.MoveNext(out var uid, out _))
            RemComp<WGBladderComponent>(uid);
        _fluids.ClearWorldFluid(Reagent);
    }

    private bool Allowed(EntityUid body) => WolfgateCVars.AllowsUrination(_cfg)
        && _fluids.Allowed(body) && _consent.HasStrictConsent(body, "WGUrination");

    private bool Owned(EntityUid uid, WGBladderComponent bladder) =>
        Allowed(uid) && bladder.OwnerSession.AttachedEntity == uid &&
        Comp<ActorComponent>(uid).PlayerSession == bladder.OwnerSession;

    internal void Drink(EntityUid body, float amount)
    {
        if (!(amount > 0) || !Allowed(body) || !_sessions.Eligible(body))
            return;

        var player = Comp<ActorComponent>(body).PlayerSession;
        var bladder = EnsureComp<WGBladderComponent>(body);
        if (bladder.OwnerSession != player)
        {
            bladder.OwnerSession = player;
            bladder.Units = 0;
            bladder.Accident = null;
        }
        var previous = bladder.Units;
        bladder.Units = Math.Min(Capacity, previous + amount);
        if (previous < 45 && bladder.Units >= 45)
            _popup.PopupEntity(Loc.GetString("wg-bladder-full"), body, body);
    }

    private void OnSelf(Entity<WGBladderComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User == ent.Owner)
            AddVerb(ent.Owner, args, "floor");
    }

    private void AddVerb(EntityUid target, GetVerbsEvent<Verb> args, string kind)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !TryComp<WGBladderComponent>(user, out var bladder)
            || bladder.Units < 1 || !Owned(user, bladder) || !_sessions.Eligible(user)
            || kind == "vessel" && !_sessions.ReachableVessel(user, target))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString($"wg-bladder-{kind}", ("units", (int) bladder.Units), ("capacity", Capacity)),
            Act = () => Release(user, target),
        });
    }

    internal int Release(EntityUid user, EntityUid target, bool accident = false)
    {
        if (!TryComp<WGBladderComponent>(user, out var bladder) || !Owned(user, bladder)
            || !_sessions.Eligible(user) || TerminatingOrDeleted(target) || !_blocker.CanInteract(user, target))
            return 0;

        var amount = (int) bladder.Units;
        if (amount < 1)
            return 0;
        var released = 0;
        if (accident)
        {
            if (user != target || !_consent.HasStrictConsent(user, "WGUrinationAccidents") || amount < Capacity)
                return 0;
            if (Garment(user) is { } clothing && _solutions.EnsureSolutionEntity(clothing, Wet, out var fabric, 20))
            {
                _solutions.TryAddReagent(fabric.Value, Reagent, amount, out var absorbed);
                released = absorbed.Int();
            }
        }

        if (user == target)
        {
            if (amount > released && _turf.TryGetTileRef(Transform(user).Coordinates, out var tile)
                && !tile.Value.Tile.IsEmpty && !_turf.IsSpace(tile.Value)
                && _turf.GetContentTileDefinition(tile.Value) is not ({ WGLiquidDepth: > 0 } or { WGBedDepth: > 0 } or { WGBasinDepth: > 0 })
                && _puddles.TrySpillAt(tile.Value, new Solution(Reagent, amount - released), out _, sound: false))
                released = amount;
        }
        else if (HasComp<ToiletComponent>(target) && _interaction.InRangeUnobstructed(user, target, 1.5f, popup: false))
            released = amount;
        else if (_sessions.ReachableVessel(user, target) && TryComp<RefillableSolutionComponent>(target, out var fill)
                 && _solutions.TryGetRefillableSolution((target, fill, null), out var vessel, out var solution))
        {
            var limit = Math.Min(amount, Math.Min(fill.MaxRefill?.Int() ?? amount, solution.AvailableVolume.Int()));
            if (limit > 0)
            {
                _solutions.TryAddReagent(vessel.Value, Reagent, limit, out var accepted);
                released = accepted.Int();
            }
        }

        if (released == 0)
            return 0;
        bladder.Units -= released;
        bladder.Accident = null;
        _popup.PopupEntity(Loc.GetString(accident ? "wg-bladder-accident" : "wg-bladder-release",
            ("units", (int) bladder.Units)), user, user);
        var cue = new InteractionCue(GetNetEntity(user), GetNetEntity(target), InteractionEffect.Spill,
            surface: user == target ? InteractionSurface.Floor : InteractionSurface.None, stream: true);
        RaiseNetworkEvent(cue, Filter.SinglePlayer(bladder.OwnerSession), recordReplay: false);
        foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(user).Coordinates, 4f))
        {
            if (uid != user && Allowed(uid) && _sessions.NearbyViewer(uid, user, target))
                RaiseNetworkEvent(cue, Filter.SinglePlayer(actor.PlayerSession), recordReplay: false);
        }
        return released;
    }

    private EntityUid? Garment(EntityUid user) =>
        _inventory.TryGetSlotEntity(user, "outerClothing", out var coat) ? coat
        : _inventory.TryGetSlotEntity(user, "jumpsuit", out var suit) ? suit : null;

    internal void Wash(EntityUid user)
    {
        if (Garment(user) is { } clothing && _solutions.TryGetSolution(clothing, Wet, out var fabric, out var solution))
        {
            solution.RemoveReagent(Reagent, solution.Volume, ignoreReagentData: true);
            _solutions.UpdateChemicals(fabric.Value, needsReactionsProcessing: false);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _check || !WolfgateCVars.AllowsUrination(_cfg))
            return;
        _check = _time.CurTime + TimeSpan.FromSeconds(1);
        var query = AllEntityQuery<WGBladderComponent>();
        while (query.MoveNext(out var uid, out var bladder))
        {
            if (!Owned(uid, bladder))
            {
                RemComp<WGBladderComponent>(uid);
                continue;
            }

            if (bladder.Units < Capacity || !_consent.HasStrictConsent(uid, "WGUrinationAccidents")
                || !_sessions.Eligible(uid))
            {
                bladder.Accident = null;
                continue;
            }

            if (bladder.Accident == null)
            {
                bladder.Accident = _time.CurTime + TimeSpan.FromSeconds(30);
                _popup.PopupEntity(Loc.GetString("wg-bladder-warning"), uid, uid);
            }
            else if (_time.CurTime >= bladder.Accident)
            {
                bladder.Accident = null;
                Release(uid, uid, true);
            }
        }
    }
}
