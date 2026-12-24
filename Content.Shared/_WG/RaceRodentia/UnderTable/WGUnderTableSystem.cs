using Content.Shared._DV.Abilities;
using Content.Shared._WG.Stealth;
using Content.Shared.Alert;
using Content.Shared.Climbing.Components;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._WG.RaceRodentia.UnderTable;

/// <summary>
/// Going flat: whoever starts to sneak with empty hands and nothing on their back passes under tables, and nothing
/// else. They can't use, take, throw or hit anything until they stand up, which there is no room for under a table, not
/// even after lying down there. Predicted; what others do to end it is decided by the server.
/// </summary>
public sealed partial class WGUnderTableSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedBroadphaseSystem _broadphase = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedCrawlUnderObjectsSystem _crawl = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    /// <summary>Added to a body's own radius when looking for a table over it, as standing up makes it a little wider.</summary>
    private const float Slack = 0.03f;

    /// <summary>How far from the middle of a table a body under it is noticed.</summary>
    private const float TailRange = 0.5f;

    private readonly HashSet<Entity<WGCrawlTableComponent>> _found = new();
    private readonly HashSet<EntityUid> _tables = new();
    private readonly HashSet<Entity<WGUnderTableComponent>> _bodies = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGUnderTableComponent, WGSneakAttemptEvent>(OnSneakAttempt);
        SubscribeLocalEvent<WGUnderTableComponent, WGSneakChangedEvent>(OnSneakChanged);
        SubscribeLocalEvent<WGUnderTableComponent, StandAttemptEvent>(OnStandAttempt);
        SubscribeLocalEvent<WGUnderTableComponent, WGStandUpAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGUnderTableComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGUnderTableComponent, PreventCollideEvent>(OnCollide);

        SubscribeLocalEvent<WGUnderTableComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGUnderTableComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<WGUnderTableComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGUnderTableComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGUnderTableComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGUnderTableComponent, ShotAttemptedEvent>(OnShoot);

        SubscribeLocalEvent<WGUnderTableComponent, DidEquipHandEvent>(OnEquipHand);
        SubscribeLocalEvent<WGUnderTableComponent, DidEquipEvent>(OnEquip);
        SubscribeLocalEvent<WGUnderTableComponent, PullStartedMessage>(OnPulled);

        SubscribeLocalEvent<WGCrawlTableComponent, ExaminedEvent>(OnTableExamined);
    }

    /// <summary>Makes each table solid again to whoever was got up under it, once they are out from under that one.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<WGUnderTableComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Leaving.Count == 0)
                continue;

            FindTables(uid);
            if (comp.Leaving.RemoveWhere(table => !_tables.Contains(table)) == 0)
                continue;

            Dirty(uid, comp);
            Refilter(uid);
        }
    }

    #region Going flat and getting up

    private void OnSneakAttempt(Entity<WGUnderTableComponent> ent, ref WGSneakAttemptEvent args)
    {
        if (args.Enabled || !ent.Comp.Flat || !IsUnderTable(ent))
            return;

        args.Cancelled = true;
        _popup.PopupClient(Loc.GetString("wg-rodentia-flat-no-room"), ent, ent);
    }

    /// <summary>There is no more room for a body that lies there, whatever put it down. The server alone stands bodies up.</summary>
    private void OnStandAttempt(Entity<WGUnderTableComponent> ent, ref StandAttemptEvent args)
    {
        if (args.Cancelled || !IsUnderTable(ent))
            return;

        args.Cancel();
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("wg-rodentia-flat-no-room"), ent, ent);
    }

    private void OnSneakChanged(Entity<WGUnderTableComponent> ent, ref WGSneakChangedEvent args)
    {
        // Climbing is for whoever stands. The sneak system's own check never hears of a climb.
        if (TryComp<ClimbingComponent>(ent, out var climbing) && climbing.CanClimb == args.Enabled)
        {
            climbing.CanClimb = !args.Enabled;
            Dirty(ent, climbing);
        }

        if (!args.Enabled)
        {
            GetUp(ent);
            return;
        }

        if (WhyNotFlat(ent) is { } reason)
        {
            _popup.PopupClient(Loc.GetString(reason), ent, ent);
            return;
        }

        ent.Comp.Flat = true;
        ent.Comp.Leaving.Clear();
        Dirty(ent);
        _alerts.ShowAlert(ent, ent.Comp.Alert);
        Refilter(ent);
    }

    /// <summary>What keeps a sneaking body from going flat, or null if it can.</summary>
    public string? WhyNotFlat(Entity<WGUnderTableComponent> ent)
    {
        if (TryComp<PullableComponent>(ent, out var pullable) && pullable.BeingPulled)
            return "wg-rodentia-flat-pulled";

        foreach (var _ in _hands.EnumerateHeld(ent))
        {
            return "wg-rodentia-flat-hands";
        }

        if (_inventory.TryGetSlotEntity(ent, "back", out _))
            return "wg-rodentia-flat-back";

        return _inventory.TryGetSlotEntity(ent, "outerClothing", out var outer) && _whitelist.IsWhitelistPass(ent.Comp.Bulky, outer.Value)
            ? "wg-rodentia-flat-suit"
            : null;
    }

    private void GetUp(Entity<WGUnderTableComponent> ent)
    {
        if (!ent.Comp.Flat)
            return;

        ent.Comp.Flat = false;
        ent.Comp.Leaving.Clear();
        if (IsUnderTable(ent))
            ent.Comp.Leaving.UnionWith(_tables);

        Dirty(ent);
        _alerts.ClearAlert(ent, ent.Comp.Alert);
        Refilter(ent);
    }

    /// <summary>Someone else got the body up, table or no table.</summary>
    private void ForceUp(Entity<WGUnderTableComponent> ent)
    {
        if (_net.IsClient || !ent.Comp.Flat)
            return;

        GetUp(ent);
        if (TryComp<CrawlUnderObjectsComponent>(ent, out var crawl))
            _crawl.TrySetEnabled((ent, crawl), false);
    }

    private void OnAlert(Entity<WGUnderTableComponent> ent, ref WGStandUpAlertEvent args)
    {
        if (!args.Handled && TryComp<CrawlUnderObjectsComponent>(ent, out var crawl))
            args.Handled = _crawl.TrySetEnabled((ent, crawl), false);
    }

    private void OnEquipHand(Entity<WGUnderTableComponent> ent, ref DidEquipHandEvent args)
    {
        ForceUp(ent);
    }

    private void OnEquip(Entity<WGUnderTableComponent> ent, ref DidEquipEvent args)
    {
        if (ent.Comp.Flat && WhyNotFlat(ent) != null)
            ForceUp(ent);
    }

    /// <summary>Dragged out by the tail.</summary>
    private void OnPulled(Entity<WGUnderTableComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            ForceUp(ent);
    }

    #endregion

    #region Under the table

    private void OnState(Entity<WGUnderTableComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refilter(ent);
    }

    /// <summary>
    /// Any open table lets a flat body by, and otherwise only those it is still coming out from under. A climb keeps
    /// feeling the table it is on, through a fixture that isn't hard.
    /// </summary>
    private void OnCollide(Entity<WGUnderTableComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && args.OurFixture.Hard
            && (ent.Comp.Flat && IsOpenTable(args.OtherEntity) || ent.Comp.Leaving.Contains(args.OtherEntity)))
            args.Cancelled = true;
    }

    private bool IsOpenTable(EntityUid uid)
    {
        return TryComp<WGCrawlTableComponent>(uid, out var table) && table.Open;
    }

    /// <summary>
    /// Whether a table that can be crawled under is over any part of a body. One that climbed is on top of it.
    /// </summary>
    public bool IsUnderTable(EntityUid uid)
    {
        FindTables(uid);
        return _tables.Count > 0 && !(TryComp<ClimbingComponent>(uid, out var climbing) && climbing.IsClimbing);
    }

    /// <summary>Puts the open tables that overlap a body in <see cref="_tables"/>.</summary>
    private void FindTables(EntityUid uid)
    {
        _found.Clear();
        _tables.Clear();
        if (!TryComp<FixturesComponent>(uid, out var fixtures) || _containers.IsEntityInContainer(uid))
            return;

        var radius = 0f;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && fixture.Shape is PhysShapeCircle circle)
                radius = MathF.Max(radius, circle.Radius);
        }

        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, radius + Slack, _found, LookupFlags.Uncontained);
        foreach (var table in _found)
        {
            if (table.Comp.Open)
                _tables.Add(table);
        }
    }

    /// <summary>Has the physics ask again what this body collides with.</summary>
    private void Refilter(EntityUid uid)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide || !TryComp<FixturesComponent>(uid, out var fixtures))
            return;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            _broadphase.Refilter(uid, fixture);
        }
    }

    /// <summary>The tail sticks out.</summary>
    private void OnTableExamined(Entity<WGCrawlTableComponent> ent, ref ExaminedEvent args)
    {
        if (_net.IsClient || !ent.Comp.Open || !args.IsInDetailsRange)
            return;

        _bodies.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, TailRange, _bodies);
        foreach (var body in _bodies)
        {
            if (!body.Comp.Flat || body.Owner == args.Examiner || _cloaks.IsCloaked(body))
                continue;

            args.PushMarkup(Loc.GetString("wg-rodentia-flat-tail"));
            return;
        }
    }

    #endregion

    #region Within reach of others

    /// <summary>
    /// The draw depth a click counts for. The table's picture covers a flat body, so without this nobody could click,
    /// examine or aim at it. What lies on the table still comes first, and someone cloaked isn't given away.
    /// </summary>
    public int ClickDepth(EntityUid uid, int depth)
    {
        return TryComp<WGUnderTableComponent>(uid, out var comp) && comp.Flat && !_cloaks.IsCloaked(uid)
            ? Math.Max(depth, (int) DrawDepth.DrawDepth.SmallObjects)
            : depth;
    }

    /// <summary>
    /// The body that a wide swing reaches under the tables it meets first, if any. The hits of the ray are in order of
    /// distance, and without this it would end at the table's edge.
    /// </summary>
    public EntityUid? HitUnderTable(List<RayCastResults> hits)
    {
        foreach (var hit in hits)
        {
            if (TryComp<WGUnderTableComponent>(hit.HitEntity, out var comp) && (comp.Flat || comp.Leaving.Count > 0))
                return hit.HitEntity;

            if (!IsOpenTable(hit.HitEntity))
                return null;
        }

        return null;
    }

    #endregion

    #region Hands off

    /// <summary>
    /// Whether the hands are no use: flat, or up on their feet with a table still over them. A body lying there follows
    /// the rules for lying down.
    /// </summary>
    private bool IsHandsOff(Entity<WGUnderTableComponent> ent)
    {
        return ent.Comp.Flat || ent.Comp.Leaving.Count > 0 && !_standing.IsDown(ent);
    }

    /// <summary>Actions without a target, such as standing up again, still work.</summary>
    private void OnInteract(Entity<WGUnderTableComponent> ent, ref InteractionAttemptEvent args)
    {
        if (IsHandsOff(ent) && args.Target != null && args.Target != ent.Owner)
            args.Cancelled = true;
    }

    private void OnUse(Entity<WGUnderTableComponent> ent, ref UseAttemptEvent args)
    {
        if (IsHandsOff(ent))
            args.Cancel();
    }

    private void OnPickup(Entity<WGUnderTableComponent> ent, ref PickupAttemptEvent args)
    {
        if (IsHandsOff(ent))
            args.Cancel();
    }

    private void OnThrow(Entity<WGUnderTableComponent> ent, ref ThrowAttemptEvent args)
    {
        if (IsHandsOff(ent))
            args.Cancel();
    }

    private void OnAttack(Entity<WGUnderTableComponent> ent, ref AttackAttemptEvent args)
    {
        if (IsHandsOff(ent))
            args.Cancel();
    }

    private void OnShoot(Entity<WGUnderTableComponent> ent, ref ShotAttemptedEvent args)
    {
        if (IsHandsOff(ent))
            args.Cancel();
    }

    #endregion
}
