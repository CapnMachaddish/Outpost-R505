using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server.Administration.Logs;
using Content.Shared._WG.RaceRodentia.Nest;
using Content.Shared.Buckle.Components;
using Content.Shared.Database;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceRodentia.Nest;

/// <summary>
/// A nest: a bed for a few that comforts like a hearth, with a hiding place in it. Only its owner knows what is hidden
/// and gets at it freely. Anyone else has to search, which always turns up everything. However a nest ends, what was in
/// it lies on the floor.
/// </summary>
public sealed partial class WGNestSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMealSystem _meals = default!;

    /// <summary>How often lying in a nest gives comfort, the same as sitting by a hearth.</summary>
    private static readonly TimeSpan ComfortEvery = TimeSpan.FromSeconds(5);

    private static readonly VerbCategory TakeCategory = new("wg-rodentia-nest-take", null);

    private static readonly SpriteSpecifier SearchIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/magnifying-glass.svg.192dpi.png"));

    private static readonly SpriteSpecifier TearIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/xmark.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRodentiaNestComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<WGRodentiaNestComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGRodentiaNestComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGRodentiaNestComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGRodentiaNestComponent, WGNestSearchDoAfterEvent>(OnSearched);
        SubscribeLocalEvent<WGRodentiaNestComponent, WGNestTearDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGRodentiaNestComponent, DestructionEventArgs>(OnDestroyed);
    }

    private void OnInit(Entity<WGRodentiaNestComponent> ent, ref ComponentInit args)
    {
        _containers.EnsureContainer<Container>(ent, WGRodentiaNestComponent.ContainerId);
    }

    /// <summary>What is hidden in a nest.</summary>
    public Container Hidden(Entity<WGRodentiaNestComponent> ent)
    {
        return _containers.EnsureContainer<Container>(ent, WGRodentiaNestComponent.ContainerId);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGRodentiaNestComponent, StrapComponent>();
        while (query.MoveNext(out _, out var nest, out var strap))
        {
            if (now < nest.NextComfort)
                continue;

            nest.NextComfort = now + ComfortEvery;
            foreach (var sleeper in strap.BuckledEntities)
            {
                _meals.AddNestComfort(sleeper);
            }
        }
    }

    #region Whose it is

    /// <summary>Gives a nest to its builder. The one they had falls apart, and what was in it lies on the floor.</summary>
    public void Claim(EntityUid uid, EntityUid builder)
    {
        if (!TryComp<WGRodentiaNestComponent>(uid, out var nest))
            return;

        nest.Builder = builder;
        nest.Player = PlayerOf(builder);

        var old = new List<Entity<WGRodentiaNestComponent>>();
        var query = EntityQueryEnumerator<WGRodentiaNestComponent>();
        while (query.MoveNext(out var other, out var otherNest))
        {
            if (other != uid && IsOwner((other, otherNest), builder))
                old.Add((other, otherNest));
        }

        foreach (var other in old)
        {
            FallApart(other);
        }

        if (old.Count > 0)
            _popup.PopupEntity(Loc.GetString("wg-rodentia-nest-moved"), builder, builder, PopupType.Medium);
    }

    /// <summary>Whether a nest is this body's own. It goes with the player, and not with the body.</summary>
    public bool IsOwner(Entity<WGRodentiaNestComponent> ent, EntityUid user)
    {
        return ent.Comp.Player is { } player ? PlayerOf(user) == player : ent.Comp.Builder == user;
    }

    private NetUserId? PlayerOf(EntityUid uid)
    {
        return _minds.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    #endregion

    #region Hiding things

    /// <summary>Left unhandled unless it is hidden, so that a fire extinguisher or a lighter still does its work.</summary>
    private void OnInteractUsing(Entity<WGRodentiaNestComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled && HasComp<ItemComponent>(args.Used) && IsOwner(ent, args.User))
            args.Handled = TryTuck(ent, args.User, args.Used);
    }

    /// <summary>Hides what its owner holds in a nest. Nobody else is told.</summary>
    public bool TryTuck(Entity<WGRodentiaNestComponent> ent, EntityUid user, EntityUid item)
    {
        var hidden = Hidden(ent);
        var refusal = !IsOwner(ent, user) ? "wg-rodentia-nest-not-yours"
            : hidden.ContainedEntities.Count >= ent.Comp.Capacity ? "wg-rodentia-nest-full"
            : !CanHide(ent, item) ? "wg-rodentia-nest-refuse"
            : _hands.TryDropIntoContainer(user, item, hidden) ? null
            : "wg-rodentia-nest-stuck";
        if (refusal != null)
        {
            _popup.PopupEntity(Loc.GetString(refusal, ("item", item)), ent, user);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-rodentia-nest-tucked", ("item", item), ("count", hidden.ContainedEntities.Count),
            ("max", ent.Comp.Capacity)), ent, user);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user):actor} hid {ToPrettyString(item):item} in {ToPrettyString(ent.Owner):target}");
        return true;
    }

    private bool CanHide(Entity<WGRodentiaNestComponent> ent, EntityUid item)
    {
        return TryComp<ItemComponent>(item, out var comp)
               && _items.GetSizePrototype(comp.Size) <= _prototypes.Index(ent.Comp.MaxItemSize)
               && IsAllowed(ent, item);
    }

    /// <summary>Nothing on the list, and nothing on it inside the thing either.</summary>
    private bool IsAllowed(Entity<WGRodentiaNestComponent> ent, EntityUid item)
    {
        if (_whitelist.IsBlacklistPass(ent.Comp.Blacklist, item))
            return false;

        var children = Transform(item).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!IsAllowed(ent, child))
                return false;
        }

        return true;
    }

    /// <summary>The owner takes one thing back out, knowing where it is.</summary>
    public bool TryTakeOut(Entity<WGRodentiaNestComponent> ent, EntityUid user, EntityUid item)
    {
        if (!IsOwner(ent, user) || !Hidden(ent).Contains(item) || !_containers.Remove(item, Hidden(ent)))
            return false;

        _hands.PickupOrDrop(user, item);
        _audio.PlayPvs(ent.Comp.RustleSound, ent);
        return true;
    }

    /// <summary>What is hidden is for its owner to know. That a nest can hide something, everyone may read.</summary>
    private void OnExamined(Entity<WGRodentiaNestComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(IsOwner(ent, args.Examiner)
            ? Loc.GetString("wg-rodentia-nest-examine-own", ("count", Hidden(ent).ContainedEntities.Count), ("max", ent.Comp.Capacity))
            : Loc.GetString("wg-rodentia-nest-examine"));
    }

    #endregion

    #region Searching and pulling apart

    private void OnGetVerbs(Entity<WGRodentiaNestComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !args.CanComplexInteract || args.Hands == null)
            return;

        var user = args.User;
        if (IsOwner(ent, user))
        {
            foreach (var item in Hidden(ent).ContainedEntities)
            {
                args.Verbs.Add(new Verb
                {
                    Category = TakeCategory,
                    Text = Name(item),
                    Act = () => TryTakeOut(ent, user, item),
                });
            }
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-rodentia-nest-verb-search"),
            Icon = SearchIcon,
            Act = () => StartSearch(ent, user),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-rodentia-nest-verb-tear"),
            Message = Loc.GetString("wg-rodentia-nest-verb-tear-message"),
            Icon = TearIcon,
            Act = () => StartTearing(ent, user),
        });
    }

    /// <summary>Has someone go through a nest. It takes as long whether there is anything in it or not.</summary>
    public bool StartSearch(Entity<WGRodentiaNestComponent> ent, EntityUid user)
    {
        return StartWork(ent, user, new WGNestSearchDoAfterEvent(), "wg-rodentia-nest-search-start");
    }

    /// <summary>Has someone pull a nest apart.</summary>
    public bool StartTearing(Entity<WGRodentiaNestComponent> ent, EntityUid user)
    {
        return StartWork(ent, user, new WGNestTearDoAfterEvent(), "wg-rodentia-nest-tear-start");
    }

    private bool StartWork(Entity<WGRodentiaNestComponent> ent, EntityUid user, DoAfterEvent work, string message)
    {
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.SearchDelay, work, ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString(message, ("user", Identity.Entity(user, EntityManager))), ent);
        _audio.PlayPvs(ent.Comp.RustleSound, ent);
        return true;
    }

    private void OnSearched(Entity<WGRodentiaNestComponent> ent, ref WGNestSearchDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var found = Empty(ent);
        _popup.PopupEntity(Loc.GetString("wg-rodentia-nest-searched", ("count", found)), ent, args.User);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):actor} searched {ToPrettyString(ent.Owner):target} and found {found} items");
    }

    private void OnTorn(Entity<WGRodentiaNestComponent> ent, ref WGNestTearDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):actor} pulled apart {ToPrettyString(ent.Owner):target}");
        FallApart(ent);
    }

    /// <summary>Smashed or burned down.</summary>
    private void OnDestroyed(Entity<WGRodentiaNestComponent> ent, ref DestructionEventArgs args)
    {
        Empty(ent);
    }

    /// <summary>Ends a nest. Whoever lay in it is let go by the strap.</summary>
    private void FallApart(Entity<WGRodentiaNestComponent> ent)
    {
        Empty(ent);
        QueueDel(ent);
    }

    /// <summary>Everything hidden lands on the floor. Returns how much there was.</summary>
    private int Empty(Entity<WGRodentiaNestComponent> ent)
    {
        var hidden = Hidden(ent);
        var items = hidden.ContainedEntities.ToArray();
        var where = _transform.GetMoverCoordinates(ent);
        foreach (var item in items)
        {
            _containers.Remove(item, hidden, force: true, destination: where);
        }

        return items.Length;
    }

    #endregion
}
