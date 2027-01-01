using Content.Server._WG.Cooking;
using Content.Shared._WG.RaceMoth;
using Content.Shared.Buckle.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceMoth;

/// <summary>
/// One lamp a moth calls its own. It carries the moth's name and a color, and while it shines, its keeper and whoever
/// sits with them gain comfort. The lamp belongs to the player, whichever body they are in, until the round ends. It is
/// an ordinary lamp in every other way: anyone can take it, switch it off or break it.
/// </summary>
public sealed partial class WGOwnLampSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMealSystem _meals = default!;

    /// <summary>The colors to pick from, each with the end of its loc id.</summary>
    public static readonly (string Name, Color Color)[] Colors =
    {
        ("amber", Color.FromHex("#FFB45A")),
        ("white", Color.FromHex("#FFF4E0")),
        ("rose", Color.FromHex("#FF9DB0")),
        ("red", Color.FromHex("#FF7A66")),
        ("green", Color.FromHex("#A6EE8C")),
        ("teal", Color.FromHex("#7FE8D2")),
        ("blue", Color.FromHex("#8EB8FF")),
        ("violet", Color.FromHex("#C49BFF")),
    };

    private static readonly VerbCategory Category = new("wg-own-lamp-category", null);

    /// <summary>Where a lamp may be worn and still be a lamp. A helmet with a light on it is a helmet.</summary>
    private const SlotFlags LampSlots = SlotFlags.BELT | SlotFlags.POCKET | SlotFlags.SUITSTORAGE;

    /// <summary>As often as a hearth gives comfort.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly Dictionary<NetUserId, Keeping> _keepers = new();
    private readonly HashSet<EntityUid> _sitters = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HandheldLightComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGOwnLampComponent, GetVerbsEvent<Verb>>(OnGetClearVerb);
        SubscribeLocalEvent<WGOwnLampComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGOwnLampComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _keepers.Clear());
    }

    #region Picking

    private void OnGetVerbs(Entity<HandheldLightComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null
            || !TryComp<WGLampKeeperComponent>(args.User, out var keeper) || !IsLamp(ent)
            || !_player.TryGetSessionByEntity(args.User, out var session))
            return;

        var user = new Entity<WGLampKeeperComponent>(args.User, keeper);
        var lamp = ent.Owner;
        var refusal = Refusal(user, session.UserId, lamp);
        for (var i = 0; i < Colors.Length; i++)
        {
            var color = Colors[i];
            args.Verbs.Add(new Verb
            {
                Category = Category,
                Text = Loc.GetString("wg-own-lamp-color-" + color.Name),
                Priority = -i,
                Disabled = refusal != null,
                Message = refusal,
                Act = () => TryPick(user, lamp, color.Color),
            });
        }

        if (!IsKeeper(session.UserId, lamp))
            return;

        args.Verbs.Add(new Verb
        {
            Category = Category,
            Text = Loc.GetString("wg-own-lamp-let-go"),
            Priority = -100,
            Act = () => LetGo(user, lamp),
        });
    }

    /// <summary>Makes a lamp the player's own in a color, or gives the one they have another color.</summary>
    public bool TryPick(Entity<WGLampKeeperComponent> user, EntityUid lamp, Color color)
    {
        if (!IsLamp(lamp) || !_player.TryGetSessionByEntity(user, out var session))
            return false;

        if (Refusal(user, session.UserId, lamp) is { } refusal)
        {
            _popup.PopupEntity(refusal, lamp, user);
            return false;
        }

        if (!IsKeeper(session.UserId, lamp))
        {
            var keeping = _keepers.GetOrNew(session.UserId);
            if (keeping.Lamp is { } old)
                RemComp<WGOwnLampComponent>(old);

            keeping.Lamp = lamp;
            keeping.NextPick = _timing.CurTime + user.Comp.Wait;

            var picked = EnsureComp<WGOwnLampComponent>(lamp);
            picked.Keeper = session.UserId;
            picked.KeeperName = Identity.Name(user, EntityManager);
        }

        SetColor((lamp, Comp<WGOwnLampComponent>(lamp)), color);
        _popup.PopupEntity(Loc.GetString("wg-own-lamp-picked", ("lamp", lamp)), lamp, user);
        return true;
    }

    /// <summary>Gives a lamp up. The wait for the next one stays as it was.</summary>
    private void LetGo(EntityUid user, EntityUid lamp)
    {
        if (!_player.TryGetSessionByEntity(user, out var session) || !IsKeeper(session.UserId, lamp))
            return;

        RemComp<WGOwnLampComponent>(lamp);
        _popup.PopupEntity(Loc.GetString("wg-own-lamp-gone", ("lamp", lamp)), lamp, user);
    }

    private bool IsKeeper(NetUserId player, EntityUid lamp)
    {
        return TryComp<WGOwnLampComponent>(lamp, out var own) && own.Keeper == player;
    }

    /// <summary>Offered on every lamp that is someone's, so it tells nobody how that someone is doing.</summary>
    private void OnGetClearVerb(Entity<WGOwnLampComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null
            || _player.TryGetSessionByEntity(args.User, out var session) && session.UserId == ent.Comp.Keeper)
            return;

        var user = args.User;
        var lamp = ent.Owner;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-own-lamp-clear"),
            Priority = -100,
            Act = () => TryClear(user, lamp),
        });
    }

    /// <summary>Takes a keeper's name off a lamp once they are dead or have left.</summary>
    public bool TryClear(EntityUid user, EntityUid lamp)
    {
        if (!TryComp<WGOwnLampComponent>(lamp, out var own))
            return false;

        if (!IsGone(own.Keeper))
        {
            _popup.PopupEntity(Loc.GetString("wg-own-lamp-kept"), lamp, user);
            return false;
        }

        RemComp<WGOwnLampComponent>(lamp);
        _popup.PopupEntity(Loc.GetString("wg-own-lamp-gone", ("lamp", lamp)), lamp, user);
        return true;
    }

    private bool IsGone(NetUserId keeper)
    {
        return !_player.TryGetSessionById(keeper, out var session) || session.Status >= SessionStatus.Disconnected
               || !_minds.TryGetMind(keeper, out _, out var mind) || _minds.IsCharacterDeadIc(mind);
    }

    /// <summary>Whether someone other than the user holds, wears or carries the lamp in a bag.</summary>
    private bool IsOnSomeoneElse(EntityUid lamp, EntityUid user)
    {
        var inside = lamp;
        while (_container.TryGetContainingContainer(inside, out var container))
        {
            inside = container.Owner;
            if (inside == user)
                return false;

            if (HasComp<MobStateComponent>(inside))
                return true;
        }

        return false;
    }

    /// <summary>Why a player can't have a lamp, in words, or null if they can or it is theirs already.</summary>
    private string? Refusal(EntityUid user, NetUserId player, EntityUid lamp)
    {
        if (IsOnSomeoneElse(lamp, user))
            return Loc.GetString("wg-own-lamp-held");

        if (TryComp<WGOwnLampComponent>(lamp, out var own))
            return own.Keeper == player ? null : Loc.GetString("wg-own-lamp-taken");

        if (!_keepers.TryGetValue(player, out var keeping) || _timing.CurTime >= keeping.NextPick)
            return null;

        var minutes = (int) Math.Ceiling((keeping.NextPick - _timing.CurTime).TotalMinutes);
        return Loc.GetString("wg-own-lamp-too-soon", ("minutes", minutes));
    }

    /// <summary>A lamp, lantern or flashlight that is carried by hand: no gun, no headgear and nobody with a light of their own.</summary>
    private bool IsLamp(EntityUid uid)
    {
        return HasComp<HandheldLightComponent>(uid) && HasComp<ItemComponent>(uid)
               && !HasComp<MobStateComponent>(uid) && !HasComp<GunComponent>(uid)
               && (!TryComp<ClothingComponent>(uid, out var worn) || (worn.Slots & ~LampSlots) == SlotFlags.NONE);
    }

    private void SetColor(Entity<WGOwnLampComponent> lamp, Color color)
    {
        lamp.Comp.Color = color;
        Dirty(lamp);

        // Nearly every lamp keeps its light out of the network. One that doesn't would send its old color.
        if (!_lights.TryGetLight(lamp, out var light) || !light.NetSyncEnabled)
            return;

        lamp.Comp.Original ??= light.Color;
        _lights.SetColor(lamp, color, light);
    }

    private void OnShutdown(Entity<WGOwnLampComponent> ent, ref ComponentShutdown args)
    {
        if (_keepers.TryGetValue(ent.Comp.Keeper, out var keeping) && keeping.Lamp == ent.Owner)
            keeping.Lamp = null;

        if (!TerminatingOrDeleted(ent) && ent.Comp.Original is { } original && _lights.TryGetLight(ent, out var light))
            _lights.SetColor(ent, original, light);
    }

    private void OnExamined(Entity<WGOwnLampComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-own-lamp-examine", ("name", FormattedMessage.EscapeText(ent.Comp.KeeperName))));
    }

    #endregion

    #region Sitting by it

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _sitters.Clear();
        var query = EntityQueryEnumerator<WGLampKeeperComponent, ActorComponent, BuckleComponent>();
        while (query.MoveNext(out var uid, out var keeper, out var actor, out var seat))
        {
            if (!_keepers.TryGetValue(actor.PlayerSession.UserId, out var keeping) || keeping.Lamp is not { } lamp
                || !Shines(lamp) || !SitsBy(uid, seat, lamp, keeper.Reach))
                continue;

            _sitters.Add(uid);
            var near = _lookup.GetEntitiesInRange<BuckleComponent>(_transform.GetMapCoordinates(lamp), keeper.Reach,
                LookupFlags.Uncontained);
            foreach (var guest in near)
            {
                if (HasComp<ActorComponent>(guest) && SitsBy(guest, guest.Comp, lamp, keeper.Reach))
                    _sitters.Add(guest);
            }
        }

        foreach (var uid in _sitters)
            _meals.SitByLamp(uid);
    }

    /// <summary>Whether a lamp is on and stands in the open, not in a bag or a hand.</summary>
    private bool Shines(EntityUid lamp)
    {
        return TryComp<HandheldLightComponent>(lamp, out var light) && light.Activated && !_container.IsEntityInContainer(lamp);
    }

    /// <summary>Whether someone awake enough to enjoy it is seated in the lamp's light.</summary>
    private bool SitsBy(EntityUid uid, BuckleComponent seat, EntityUid lamp, float reach)
    {
        if (!seat.Buckled || !_mobState.IsAlive(uid))
            return false;

        var here = _transform.GetMapCoordinates(uid);
        var there = _transform.GetMapCoordinates(lamp);
        return here.MapId == there.MapId && (here.Position - there.Position).Length() <= reach
               && _examine.InRangeUnOccluded(lamp, uid, reach);
    }

    #endregion

    /// <summary>What a player's lamp is this round, and when they may pick another.</summary>
    private sealed class Keeping
    {
        public EntityUid? Lamp;
        public TimeSpan NextPick;
    }
}
