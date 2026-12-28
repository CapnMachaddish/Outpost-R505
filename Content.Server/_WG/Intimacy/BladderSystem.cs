using Content.Server.Popups;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Toilet.Components;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Private, round-local volume tied to the controlling player.</summary>
[RegisterComponent]
public sealed partial class WGBladderComponent : Component
{
    internal ICommonSession OwnerSession = default!;
    internal float Units;
    internal TimeSpan? Accident;

    /// <summary>When clothes wet by an accident are dry.</summary>
    internal TimeSpan DryAt;
}

/// <summary>
/// Only voluntary drinks fill a consenting adult's bladder. Nothing that comes out is a liquid in the world: a wet spot on
/// the floor or on clothes is only a picture, sent to players who turned Bladder simulation on.
/// </summary>
public sealed partial class BladderSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IntimacyFluidSystem _fluids = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    internal const int Capacity = 60;

    /// <summary>What bodies released before it was only a picture. Old saves may still have some.</summary>
    private const string Reagent = "WGUrine";

    private const int MaxPuddles = 64;
    private const float PuddleRange = 16f;
    private static readonly TimeSpan PuddleLife = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan DryTime = TimeSpan.FromSeconds(InteractionStain.DrySeconds);

    private readonly List<Puddle> _puddles = new();
    private TimeSpan _check;

    private sealed record Puddle(EntityCoordinates Where, int Units, int Look, TimeSpan Until)
    {
        /// <summary>Who has been told of it.</summary>
        public readonly HashSet<ICommonSession> Seen = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBladderComponent, GetVerbsEvent<Verb>>(OnSelf);
        SubscribeLocalEvent<ToiletComponent, GetVerbsEvent<Verb>>((uid, _, args) => AddVerb(uid, args, "toilet"));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _puddles.Clear());
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyClimaxEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyFluids, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyUrinationEnabled, OnFlag);
    }

    private void OnFlag(bool enabled)
    {
        if (enabled)
            return;
        var query = AllEntityQuery<WGBladderComponent>();
        while (query.MoveNext(out var uid, out _))
            RemComp<WGBladderComponent>(uid);
        _puddles.Clear();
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
            || bladder.Units < 1 || !Owned(user, bladder) || !_sessions.Eligible(user))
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
        if (accident && (user != target || !_consent.HasStrictConsent(user, "WGUrinationAccidents") || amount < Capacity))
            return 0;

        if (user == target)
        {
            var onFloor = _turf.TryGetTileRef(Transform(user).Coordinates, out var tile)
                && !tile.Value.Tile.IsEmpty && !_turf.IsSpace(tile.Value);
            // Water on the tile takes it.
            if (onFloor && _turf.GetContentTileDefinition(tile!.Value) is not ({ WGLiquidDepth: > 0 } or { WGBedDepth: > 0 } or { WGBasinDepth: > 0 }))
                AddPuddle(user, amount);
            else if (!accident)
            {
                _popup.PopupEntity(Loc.GetString("wg-bladder-no-floor"), user, user);
                return 0;
            }

            if (accident)
                bladder.DryAt = _time.CurTime + DryTime;
        }
        else if (!HasComp<ToiletComponent>(target) || !_interaction.InRangeUnobstructed(user, target, 1.5f, popup: false))
            return 0;

        bladder.Units -= amount;
        bladder.Accident = null;
        _popup.PopupEntity(Loc.GetString(accident ? "wg-bladder-accident" : "wg-bladder-release"), user, user);
        var cue = new InteractionCue(GetNetEntity(user), GetNetEntity(target), InteractionEffect.Spill,
            surface: user == target ? InteractionSurface.Floor : InteractionSurface.None, stream: true);
        RaiseNetworkEvent(cue, Filter.SinglePlayer(bladder.OwnerSession), recordReplay: false);
        foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(user).Coordinates, 4f))
        {
            if (uid != user && Allowed(uid) && _sessions.NearbyViewer(uid, user, target))
                RaiseNetworkEvent(cue, Filter.SinglePlayer(actor.PlayerSession), recordReplay: false);
        }
        return amount;
    }

    private void AddPuddle(EntityUid user, int units)
    {
        if (_puddles.Count >= MaxPuddles)
            _puddles.RemoveAt(0);

        _puddles.Add(new Puddle(_transform.GetMoverCoordinates(user), units, _random.Next(BladderPuddle.Looks), _time.CurTime + PuddleLife));
        ShowPuddles();
    }

    /// <summary>Tells players of the puddles they come near, once each, if they have Bladder simulation on.</summary>
    private void ShowPuddles()
    {
        if (_puddles.Count == 0)
            return;

        _puddles.RemoveAll(puddle => _time.CurTime >= puddle.Until || !puddle.Where.IsValid(EntityManager));
        foreach (var puddle in _puddles)
        {
            foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(puddle.Where, PuddleRange))
            {
                if (puddle.Seen.Contains(actor.PlayerSession) || !Allowed(uid))
                    continue;

                puddle.Seen.Add(actor.PlayerSession);
                RaiseNetworkEvent(new BladderPuddle(GetNetCoordinates(puddle.Where), puddle.Units, puddle.Look, puddle.Until),
                    Filter.SinglePlayer(actor.PlayerSession), recordReplay: false);
            }
        }
    }

    /// <summary>How many puddles there are, for tests.</summary>
    internal int Puddles => _puddles.Count;

    /// <summary>Renews the wet spot on someone's clothes for them and for the players who may see it.</summary>
    private void ShowWet(EntityUid user, WGBladderComponent bladder)
    {
        var left = (float) (bladder.DryAt - _time.CurTime).TotalSeconds;
        if (left <= 0f)
            return;

        var hint = new InteractionResidue(GetNetEntity(user), new InteractionStain(false, MathF.Round(left, 2), Urine: true), null);
        RaiseNetworkEvent(hint, Filter.SinglePlayer(bladder.OwnerSession), recordReplay: false);
        foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(user).Coordinates, 4f))
        {
            if (uid != user && Allowed(uid) && _sessions.NearbyViewer(uid, user, user))
                RaiseNetworkEvent(hint, Filter.SinglePlayer(actor.PlayerSession), recordReplay: false);
        }
    }

    internal void Wash(EntityUid user)
    {
        if (TryComp<WGBladderComponent>(user, out var bladder))
            bladder.DryAt = default;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _check || !WolfgateCVars.AllowsUrination(_cfg))
            return;
        _check = _time.CurTime + TimeSpan.FromSeconds(1);
        ShowPuddles();
        var query = AllEntityQuery<WGBladderComponent>();
        while (query.MoveNext(out var uid, out var bladder))
        {
            if (!Owned(uid, bladder))
            {
                RemComp<WGBladderComponent>(uid);
                continue;
            }

            ShowWet(uid, bladder);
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
