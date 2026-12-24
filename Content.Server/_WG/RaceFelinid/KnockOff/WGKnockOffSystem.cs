using System.Linq;
using System.Numerics;
using Content.Server._WG.Perch;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Damage.Components;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Storage.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Physics;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFelinid.KnockOff;

/// <summary>Pushes small things off tables.</summary>
[RegisterComponent]
public sealed partial class WGKnockOffComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(3);

    /// <summary>The largest item it can push.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype> MaxSize = "Small";

    /// <summary>How close the item has to be, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>When it can push the next one.</summary>
    [ViewVariables]
    public TimeSpan NextAt;
}

/// <summary>
/// Knocks a small item off a table onto the floor beside it, and tells everyone near who did it. The item is set down there
/// rather than thrown, so it hits nobody and goes no further.
/// </summary>
public sealed partial class WGKnockOffSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGFelinidBodySystem _body = default!;
    [Dependency] private WGPerchSystem _perch = default!;

    /// <summary>The furthest an item gets from where it lay to the middle of the next tile.</summary>
    private const float ReachOver = 1.7f;

    /// <summary>What an item can't be pushed through: walls, windows and railings.</summary>
    private const CollisionGroup Barriers = CollisionGroup.Impassable | CollisionGroup.InteractImpassable | CollisionGroup.MidImpassable;

    private static readonly EntProtoId PawSwipe = "WeaponArcClaw";
    private static readonly SoundSpecifier LandSound =
        new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(-6f));

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    private static readonly Vector2i[] Around = [new(0, -1), new(1, 0), new(-1, 0), new(0, 1)];

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGKnockOffComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<WGKnockOffComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var item = args.Target;
        if (!args.CanInteract || !args.CanAccess || !IsLight(ent, item) || FindTable(item) == null)
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-felinid-knock-verb"),
            Icon = Icon,
            // Done with the push, before what was touched can break.
            DoContactInteraction = false,
            Act = () => TryKnockOff(ent, item),
        });
    }

    /// <summary>Knocks an item off the table it lies on, or says why not.</summary>
    public bool TryKnockOff(Entity<WGKnockOffComponent> ent, EntityUid item)
    {
        if (!_body.CanAct(ent) || TerminatingOrDeleted(item) || !IsLight(ent, item) || FindTable(item) is not { } table)
            return false;

        EntityCoordinates? landing = null;
        var refusal = _timing.CurTime < ent.Comp.NextAt ? "wg-felinid-knock-wait"
            : !_interaction.InRangeUnobstructed(ent.Owner, item, ent.Comp.Reach) ? "wg-felinid-refuse-far"
            : (landing = FindLanding(ent, item, table)) == null ? "wg-felinid-knock-nowhere"
            : !_blocker.CanPickup(ent, item) ? "wg-felinid-knock-stuck"
            : null;
        if (refusal != null || landing is not { } where)
        {
            _popup.PopupEntity(Loc.GetString(refusal ?? "wg-felinid-knock-nowhere"), ent, ent);
            return false;
        }

        ent.Comp.NextAt = _timing.CurTime + ent.Comp.Cooldown;
        Swipe(ent, item);
        _interaction.DoContactInteraction(ent, item, null, false);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):user} knocked {ToPrettyString(item):item} off {ToPrettyString(table):table}");
        _chat.TrySendInGameICMessage(ent, Loc.GetString("wg-felinid-knock", ("item", item), ("table", table)),
            InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);

        _transform.SetCoordinates(item, where);
        _physics.SetLinearVelocity(item, Vector2.Zero);
        _audio.PlayPvs(LandSound, where);
        Spill(item, where);
        return true;
    }

    /// <summary>Whether something is a small, loose thing. Living things and anything with a mind are no toys.</summary>
    private bool IsLight(Entity<WGKnockOffComponent> ent, EntityUid uid)
    {
        return TryComp<ItemComponent>(uid, out var item) && !Transform(uid).Anchored
               && _items.GetSizePrototype(item.Size) <= _items.GetSizePrototype(ent.Comp.MaxSize)
               && !HasComp<MobStateComponent>(uid) && !HasComp<MindContainerComponent>(uid);
    }

    /// <summary>The table or shelf an item lies on; null if it is on none, or in something.</summary>
    private EntityUid? FindTable(EntityUid item)
    {
        var xform = Transform(item);
        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var anchored = _maps.GetAnchoredEntities(gridUid, grid, _maps.TileIndicesFor(gridUid, grid, xform.Coordinates));
        while (anchored.MoveNext(out var uid))
        {
            // Not machines that work on what lies on them, nor beds and operating tables, nor an open locker.
            if (TryComp<PlaceableSurfaceComponent>(uid, out var surface) && surface.IsPlaceable
                && !HasComp<ApcPowerReceiverComponent>(uid) && !HasComp<StrapComponent>(uid) && !HasComp<EntityStorageComponent>(uid))
                return uid;
        }

        return null;
    }

    /// <summary>
    /// A free tile beside the table, away from the paw if there is one. Railings stop an item as walls do, and it isn't
    /// pushed onto lava, down a chasm or over an edge.
    /// </summary>
    private EntityCoordinates? FindLanding(EntityUid user, EntityUid item, EntityUid table)
    {
        var xform = Transform(item);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var push = xform.Coordinates.Position - _transform.WithEntityId(Transform(user).Coordinates, gridUid).Position;
        foreach (var way in Around.OrderByDescending(way => Vector2.Dot(way, push)))
        {
            var beside = tile + way;
            if (!_maps.TryGetTileRef(gridUid, grid, beside, out var floor) || !_perch.IsSafeFloor(floor) || _turf.IsTileBlocked(floor, CollisionGroup.MobMask))
                continue;

            var where = _maps.GridTileToLocal(gridUid, grid, beside);
            if (_interaction.InRangeUnobstructed(item, where, ReachOver, Barriers, uid => uid == table))
                return where;
        }

        return null;
    }

    private void Swipe(EntityUid user, EntityUid item)
    {
        var xform = Transform(user);
        var local = Vector2.Transform(_transform.GetWorldPosition(item), _transform.GetInvWorldMatrix(xform));
        _melee.DoLunge(user, user, Angle.Zero, xform.LocalRotation.RotateVec(local), PawSwipe, predicted: false);
    }

    /// <summary>
    /// An open drink or beaker spills all it holds, whatever that is, as its Spill verb would: onto the floor, without
    /// splashing anyone. The glass breaks if it is the kind that does. A closed one lands whole.
    /// </summary>
    private void Spill(EntityUid item, EntityCoordinates where)
    {
        if (!HasComp<DrinkComponent>(item) || _openable.IsClosed(item) || !TryComp<SpillableComponent>(item, out var spillable)
            || !_solutions.TryGetSolution(item, spillable.SolutionName, out var soln, out var solution))
            return;

        if (solution.Volume > 0)
            _puddles.TrySpillAt(where, _solutions.SplitSolution(soln.Value, solution.Volume), out _);

        if (TryComp<DamageOnLandComponent>(item, out var land))
            _damage.TryChangeDamage(item, land.Damage, land.IgnoreResistances);
    }
}
