using System.Numerics;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Robust.Server.GameObjects;
using Robust.Server.GameStates;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Content.Shared._WG.Liquids;

namespace Content.Server._WG.Liquids;

/// <summary>Include nearby exposed seabed bodies in a surface observer's visibility set.</summary>
public sealed partial class WGSeabedViewSystem : EntitySystem
{
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _time = default!;

    private const int Limit = 64;
    private const SlotFlags Worn = SlotFlags.WITHOUT_POCKET &
        ~(SlotFlags.IDCARD | SlotFlags.WALLET | SlotFlags.SUITSTORAGE | SlotFlags.PREVENTEQUIP);
    private readonly Dictionary<EntityUid, List<EntityUid>> _views = new();
    private readonly HashSet<EntityUid> _near = new();
    private readonly List<(int Rank, float Distance, EntityUid Body)> _candidates = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ActorComponent, ExpandPvsEvent>(OnExpand);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _next)
            return;
        _next = _time.CurTime + TimeSpan.FromSeconds(0.25);

        foreach (var list in _views.Values)
            list.Clear();
        var viewers = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (viewers.MoveNext(out var uid, out _, out var xf))
        {
            if (xf.MapUid is not { } surface || !TryComp<WGOceanLayerComponent>(surface, out var ocean) ||
                ocean.Submerged || !TryComp<MapGridComponent>(surface, out var grid) ||
                !TryComp<MapGridComponent>(ocean.Other, out var bed) || TerminatingOrDeleted(ocean.Other))
                continue;

            var centre = _transform.GetWorldPosition(xf);
            var box = Box2.CenteredAround(centre, new Vector2(32f));
            _candidates.Clear();
            _near.Clear();
            _lookup.GetEntitiesIntersecting(ocean.Other, box, _near, LookupFlags.Uncontained | LookupFlags.Approximate);
            foreach (var body in _near)
            {
                if (!HasComp<PhysicsComponent>(body) || !TryComp(body, out TransformComponent? target) ||
                    target.ParentUid != ocean.Other || !box.Contains(target.LocalPosition))
                    continue;
                var cell = target.LocalPosition.Floored();
                if (_water.SeabedViewDepth((surface, grid), cell) <= 0f || _water.SubmergedRoof(bed, cell))
                    continue;
                var rank = HasComp<MobStateComponent>(body) ? 0 :
                    TryComp<PointLightComponent>(body, out var light) && light.Enabled ? 1 : 2;
                _candidates.Add((rank, Vector2.DistanceSquared(centre, target.LocalPosition), body));
            }
            if (_candidates.Count == 0)
                continue;
            if (_candidates.Count > Limit)
                _candidates.Sort(static (a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) :
                    a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Body.Id.CompareTo(b.Body.Id));
            if (!_views.TryGetValue(uid, out var list))
                _views.Add(uid, list = new List<EntityUid>());
            for (var i = 0; i < Math.Min(Limit, _candidates.Count); i++)
                list.Add(_candidates[i].Body);
        }

        foreach (var (uid, view) in _views)
        {
            if (view.Count == 0)
                _views.Remove(uid);
        }
    }

    /// <summary>Include the direct equipment needed to build a diver's sprite, without expanding storage.</summary>
    private void OnExpand(Entity<ActorComponent> ent, ref ExpandPvsEvent args)
    {
        if (!_views.TryGetValue(ent.Owner, out var list) ||
            !TryComp<WGOceanLayerComponent>(Transform(ent).MapUid, out var ocean) || ocean.Submerged ||
            !TryComp<MapGridComponent>(ocean.Other, out var bed))
            return;
        foreach (var uid in list)
        {
            // A diver can enter a room between visibility samples.
            if (TerminatingOrDeleted(uid) || !TryComp(uid, out TransformComponent? target) ||
                target.ParentUid != ocean.Other || _water.SubmergedRoof(bed, target.LocalPosition.Floored()))
                continue;

            var visible = args.Entities ??= new List<EntityUid>(list.Count);
            visible.Add(uid);
            if (!HasComp<MobStateComponent>(uid))
                continue;

            // Read the current slots, since gear can change between visibility samples.
            var slots = _inventory.GetSlotEnumerator(uid, Worn);
            while (slots.NextItem(out var item))
            {
                if (HasComp<ClothingComponent>(item))
                    visible.Add(item);
            }

            if (!TryComp<HandsComponent>(uid, out var hands) || !hands.ShowInHands)
                continue;
            foreach (var hand in hands.Hands.Values)
            {
                if (hand.HeldEntity is { } held)
                    visible.Add(held);
            }
        }
    }
}
