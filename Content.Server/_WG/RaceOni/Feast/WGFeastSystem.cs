using Content.Server._WG.Cooking;
using Content.Server.Actions;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.RaceOni.Feast;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.Feast;

/// <summary>A feast going on at a table. It isn't saved with the table.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGFeastComponent : Component
{
    [ViewVariables]
    public EntityUid Host;

    [ViewVariables]
    public TimeSpan Ends;

    /// <summary>Dishes the host has finished so far.</summary>
    [ViewVariables]
    public int Eaten;

    /// <summary>Whether the host has had enough for all of it to count.</summary>
    [ViewVariables]
    public bool Counts;

    [ViewVariables]
    public HashSet<EntityUid> Guests = new();

    /// <summary>Dishes finished before the feast counted, to be made good once it does.</summary>
    [ViewVariables]
    public List<WGFeastDish> Waiting = new();
}

/// <summary>One finished dish: whose, what it gives, and until when the feast has that last.</summary>
public readonly record struct WGFeastDish(EntityUid Eater, IReadOnlyList<WGMealTrait> Traits, TimeSpan Until);

/// <summary>
/// A feast called at a table. Guests finish home-cooked dishes there, and once the host has finished two, every one of
/// those dishes lasts half as long again and gives the comfort of a shared meal.
/// </summary>
public sealed partial class WGFeastSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGMealSystem _meals = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <summary>When each player can call the next feast, whatever body they are in.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _ready = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFeastHostComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGFeastHostComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGFeastHostComponent, WGFeastActionEvent>(OnAction);
        SubscribeLocalEvent<WGFeastHostComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGStuffedComponent, RejuvenateEvent>(OnStuffedRejuvenate);
        SubscribeLocalEvent<WGDishFinishedEvent>(OnDish);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _ready.Clear());
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var feasts = EntityQueryEnumerator<WGFeastComponent>();
        while (feasts.MoveNext(out var table, out var feast))
        {
            if (now >= feast.Ends || !_strength.CanKeep(feast.Host) || !AtTable(table, feast))
                End(table, feast);
        }

        var stuffed = EntityQueryEnumerator<WGStuffedComponent>();
        while (stuffed.MoveNext(out var uid, out var comp))
        {
            if (now < comp.Until)
                continue;

            RemComp<WGStuffedComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-oni-feast-settled"), uid, uid);
        }
    }

    private void OnMapInit(Entity<WGFeastHostComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGFeastHostComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGFeastHostComponent> ent, ref WGFeastActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryCall(ent);
    }

    /// <summary>Calls a feast at the nearest table, or says why not.</summary>
    public bool TryCall(Entity<WGFeastHostComponent> ent)
    {
        var user = UserOf(ent);
        var ready = user is { } known && _ready.TryGetValue(known, out var until) && until > ent.Comp.Ready ? until : ent.Comp.Ready;
        EntityUid? table = null;
        var reason = !_strength.CanKeep(ent) ? "wg-oni-refuse-out"
            : _timing.CurTime < ready ? "wg-oni-feast-wait"
            : (table = FindTable(ent)) == null ? "wg-oni-feast-no-table"
            : null;
        if (table is not { } found || reason != null)
        {
            _popup.PopupEntity(Loc.GetString(reason ?? "wg-oni-feast-no-table"), ent, ent);
            return false;
        }

        var feast = AddComp<WGFeastComponent>(found);
        feast.Host = ent;
        feast.Ends = _timing.CurTime + ent.Comp.Time;
        ent.Comp.Ready = _timing.CurTime + ent.Comp.Cooldown;
        if (user is { } player)
            _ready[player] = ent.Comp.Ready;

        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Cooldown);
        _popup.PopupEntity(Loc.GetString("wg-oni-feast-called", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        return true;
    }

    /// <summary>The nearest table in reach that has no feast yet.</summary>
    private EntityUid? FindTable(Entity<WGFeastHostComponent> ent)
    {
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var table in _lookup.GetEntitiesInRange<PlaceableSurfaceComponent>(Transform(ent).Coordinates, ent.Comp.TableRange))
        {
            if (!Transform(table).Anchored || HasComp<WGFeastComponent>(table) || !_interaction.InRangeUnobstructed(ent.Owner, table.Owner, ent.Comp.TableRange)
                || !Transform(ent).Coordinates.TryDistance(EntityManager, Transform(table).Coordinates, out var distance) || distance >= best)
                continue;

            best = distance;
            nearest = table;
        }

        return nearest;
    }

    private bool AtTable(EntityUid table, WGFeastComponent feast)
    {
        return Transform(table).Anchored && TryComp<WGFeastHostComponent>(feast.Host, out var host)
               && _interaction.InRangeUnobstructed(feast.Host, table, host.Range);
    }

    private void OnDish(ref WGDishFinishedEvent args)
    {
        var now = _timing.CurTime;
        var feasts = EntityQueryEnumerator<WGFeastComponent>();
        while (feasts.MoveNext(out var table, out var feast))
        {
            if (now >= feast.Ends || !TryComp<WGFeastHostComponent>(feast.Host, out var host)
                || !_interaction.InRangeUnobstructed(args.Eater, table, host.Range))
                continue;

            if (args.Eater == feast.Host)
                feast.Eaten++;
            else if (!feast.Guests.Contains(args.Eater) && feast.Guests.Count >= host.MaxGuests)
                continue;
            else
                feast.Guests.Add(args.Eater);

            feast.Waiting.Add(new WGFeastDish(args.Eater, args.Traits, now + TimeSpan.FromMinutes(args.Minutes * host.Lasting)));
            if (!feast.Counts && feast.Eaten >= host.Dishes)
            {
                feast.Counts = true;
                Stuff(feast.Host, host);
            }

            if (feast.Counts)
                Serve(feast);
        }
    }

    /// <summary>Gives every dish finished so far what the feast adds to it.</summary>
    private void Serve(WGFeastComponent feast)
    {
        foreach (var dish in feast.Waiting)
        {
            if (TerminatingOrDeleted(dish.Eater))
                continue;

            _meals.Prolong(dish.Eater, dish.Traits, dish.Until);
            _meals.ShareMeal(dish.Eater);
        }

        feast.Waiting.Clear();
    }

    private void Stuff(EntityUid uid, WGFeastHostComponent host)
    {
        var stuffed = EnsureComp<WGStuffedComponent>(uid);
        stuffed.Speed = host.StuffedSpeed;
        stuffed.Until = _timing.CurTime + host.StuffedTime;
        Dirty(uid, stuffed);
        _popup.PopupEntity(Loc.GetString("wg-oni-feast-stuffed"), uid, uid, PopupType.Medium);
    }

    private void End(EntityUid table, WGFeastComponent feast)
    {
        RemComp<WGFeastComponent>(table);
        if (!TerminatingOrDeleted(feast.Host))
            _popup.PopupEntity(Loc.GetString(feast.Counts ? "wg-oni-feast-over" : "wg-oni-feast-failed"), feast.Host, feast.Host);
    }

    private NetUserId? UserOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    private void OnRejuvenate(Entity<WGFeastHostComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Ready = TimeSpan.Zero;
        if (UserOf(ent) is { } user)
            _ready.Remove(user);

        _actions.ClearCooldown(ent.Comp.ActionEntity);
    }

    private void OnStuffedRejuvenate(Entity<WGStuffedComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<WGStuffedComponent>(ent);
    }
}
