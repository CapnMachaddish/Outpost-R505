using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.Components;
using Content.Server.Forensics;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceMoth;
using Content.Shared._WG.RMCCore.Vents;
using Content.Shared._WG.Xenonids.Burrow;
using Content.Shared.Actions;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Eye;
using Content.Shared.Fluids;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceMoth;

/// <summary>
/// A moth shakes its wings, and the dust settles on the people, the items and the floor right beside it. It lies on top
/// of a cloak as well, which the price is set for: the reach of an arm, five minutes' wait and a minute without flight.
/// It does nothing but glitter, and water or soap takes it off at once.
/// </summary>
public sealed partial class WGWingDustSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMothBodySystem _body = default!;

    /// <summary>What washes the dust off when it touches it.</summary>
    private static readonly string[] Washes = { "Water", "Holywater", "SpaceCleaner", "SoapReagent" };

    /// <summary>How far the specks lie from the middle of a person. An item and a floor have their own.</summary>
    private const float BodySpread = 0.35f;
    private const float ItemSpread = 0.2f;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private readonly List<EntityUid> _worn = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWingDustComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGWingDustComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGWingDustComponent, WGWingDustActionEvent>(OnAction);
        SubscribeLocalEvent<WGWingDustedComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGWingDustedComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGWingDustedComponent, WGLiquidContactEvent>(OnWade);
        SubscribeLocalEvent<WGWingDustedComponent, BurrowedEvent>(OnBurrowed);
        SubscribeLocalEvent<VentCrawlingComponent, ComponentStartup>(OnEnterVent);
        SubscribeLocalEvent<WGSurfaceTouchEvent>(OnTouch);
    }

    #region Shaking

    private void OnMapInit(Entity<WGWingDustComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        _actions.SetUseDelay(ent.Comp.ActionEntity, ent.Comp.Wait);
    }

    private void OnShutdown(Entity<WGWingDustComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGWingDustComponent> ent, ref WGWingDustActionEvent args)
    {
        // Handled, the action starts its own use delay, so a refused try must leave it unhandled.
        if (!args.Handled)
            args.Handled = TryShake(ent);
    }

    /// <summary>Shakes the wings over everything beside the moth and the moth itself, or says why not.</summary>
    public bool TryShake(Entity<WGWingDustComponent> ent)
    {
        if (Refusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var now = _timing.CurTime;
        ent.Comp.NextShake = now + ent.Comp.Wait;
        ent.Comp.BareUntil = now + ent.Comp.Bare;
        Dirty(ent);

        var color = WingColor(ent);
        var until = now + ent.Comp.Glitter;
        Spawn(ent.Comp.Puff, _transform.GetMapCoordinates(ent.Owner));
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-wing-dust-shake", ("user", Identity.Entity(ent, EntityManager))), ent);

        var dusted = Beside(ent);
        foreach (var target in dusted)
        {
            Dust(target, color, until, HasComp<MobStateComponent>(target) ? BodySpread : ItemSpread);
            if (target != ent.Owner && HasComp<MobStateComponent>(target))
                _popup.PopupEntity(Loc.GetString("wg-wing-dust-on-you"), target, target);
        }

        DustFloor(ent, color, until);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(ent.Owner):user} shook wing dust over {dusted.Count - 1} others at {Transform(ent).Coordinates}");
        return true;
    }

    private string? Refusal(Entity<WGWingDustComponent> ent)
    {
        if (_body.Refusal(ent) is { } refusal)
            return refusal;

        if (TryComp<CEZFlyerComponent>(ent, out var wings) && wings.Active)
            return "wg-wing-dust-flying";

        if (_inventory.TryGetSlotEntity(ent, "outerClothing", out var suit) && HasComp<PressureProtectionComponent>(suit))
            return "wg-wing-dust-suit";

        return _timing.CurTime < ent.Comp.NextShake ? "wg-wing-dust-too-soon" : null;
    }

    /// <summary>The moth, and the people and items in reach with nothing solid between, nearest first. Cloaked ones count.</summary>
    private List<EntityUid> Beside(Entity<WGWingDustComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent.Owner);
        var found = new List<(EntityUid Uid, float Distance)>();

        // An item at rest stops colliding, so it is among the sundries.
        foreach (var uid in _lookup.GetEntitiesInRange(here, ent.Comp.Reach, LookupFlags.Uncontained))
        {
            if (uid == ent.Owner || TerminatingOrDeleted(uid)
                || !HasComp<MobStateComponent>(uid) && !HasComp<ItemComponent>(uid)
                || _container.IsEntityInContainer(uid) || IsOutOfSight(uid))
                continue;

            var distance = (_transform.GetWorldPosition(uid) - here.Position).Length();
            if (distance <= ent.Comp.Reach && _interaction.InRangeUnobstructed(ent.Owner, uid, ent.Comp.Reach))
                found.Add((uid, distance));
        }

        var beside = found.OrderBy(other => other.Distance).Take(ent.Comp.MaxDusted).Select(other => other.Uid).ToList();
        beside.Insert(0, ent.Owner);
        return beside;
    }

    /// <summary>
    /// Whether something isn't there to be dusted: under the ground, in a pipe, or on a layer ordinary eyes don't see. A
    /// cloak is not that, however well it hides.
    /// </summary>
    private bool IsOutOfSight(EntityUid uid)
    {
        return HasComp<VentCrawlingComponent>(uid)
               || TryComp<XenoBurrowComponent>(uid, out var burrow) && (burrow.Active || burrow.Tunneling)
               || TryComp<VisibilityComponent>(uid, out var seen) && (seen.Layer & (int) VisibilityFlags.Normal) == 0;
    }

    private void DustFloor(Entity<WGWingDustComponent> ent, Color color, TimeSpan until)
    {
        if (Transform(ent).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var here = _transform.GetMapCoordinates(ent.Owner);
        var middle = _map.TileIndicesFor(gridUid, grid, here);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var tile = middle + new Vector2i(x, y);
                if (!_map.TryGetTileRef(gridUid, grid, tile, out var floor) || floor.Tile.IsEmpty)
                    continue;

                var center = _map.GridTileToLocal(gridUid, grid, tile);
                if ((_transform.ToMapCoordinates(center).Position - here.Position).Length() > ent.Comp.Reach
                    || !_interaction.InRangeUnobstructed(ent.Owner, center, ent.Comp.Reach))
                    continue;

                // A floor holds one layer: a second shake renews it.
                var old = _lookup.GetEntitiesInRange<WGWingDustedComponent>(center, 0.1f, LookupFlags.Sundries)
                    .Where(dust => IsFloorDust(dust))
                    .Select(dust => (EntityUid?) dust.Owner)
                    .FirstOrDefault();
                Dust(old ?? SpawnAttachedTo(ent.Comp.Floor, center), color, until);
            }
        }
    }

    /// <summary>Puts dust on something, or renews it.</summary>
    /// <param name="spread">How far the specks lie from its middle, or null to leave that as it is.</param>
    public void Dust(EntityUid target, Color color, TimeSpan until, float? spread = null)
    {
        var dust = EnsureComp<WGWingDustedComponent>(target);
        dust.Color = color;
        dust.Until = until;
        dust.Spread = spread ?? dust.Spread;
        Dirty(target, dust);
    }

    /// <summary>The first color of the wings, or of the body if it has none, made light enough to glitter.</summary>
    private Color WingColor(EntityUid uid)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var looks))
            return Color.White;

        var color = looks.SkinColor;
        foreach (var category in new[] { MarkingCategories.Wings, MarkingCategories.Tail })
        {
            if (!looks.MarkingSet.TryGetCategory(category, out var wings) || wings.Count == 0 || wings[0].MarkingColors.Count == 0)
                continue;

            color = wings[0].MarkingColors[0];
            break;
        }

        return Color.InterpolateBetween(color.WithAlpha(1f), Color.White, 0.35f);
    }

    #endregion

    #region Wearing and washing off

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _worn.Clear();
        var query = EntityQueryEnumerator<WGWingDustedComponent>();
        while (query.MoveNext(out var uid, out var dust))
        {
            if (_timing.CurTime >= dust.Until || IsOutOfSight(uid))
                _worn.Add(uid);
        }

        foreach (var uid in _worn)
            Undust(uid);
    }

    /// <summary>Takes the dust off something. On a floor the dust is all there is.</summary>
    private void Undust(EntityUid uid)
    {
        if (IsFloorDust(uid))
            QueueDel(uid);
        else
            RemComp<WGWingDustedComponent>(uid);
    }

    private bool IsFloorDust(EntityUid uid)
    {
        return !HasComp<MobStateComponent>(uid) && !HasComp<ItemComponent>(uid);
    }

    private void OnBurrowed(Entity<WGWingDustedComponent> ent, ref BurrowedEvent args)
    {
        if (args.burrowed)
            Undust(ent);
    }

    private void OnEnterVent(Entity<VentCrawlingComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<WGWingDustedComponent>(ent))
            Undust(ent);
    }

    private void OnTouch(ref WGSurfaceTouchEvent args)
    {
        if (HasComp<WGWingDustedComponent>(args.Target) && !TerminatingOrDeleted(args.Target) && Cleans(args.Mixture))
            Undust(args.Target);
    }

    private void OnWade(Entity<WGWingDustedComponent> ent, ref WGLiquidContactEvent args)
    {
        if (args.Column.Depth > 0f && !args.Column.Frozen)
            Undust(ent);
    }

    /// <summary>Soap, or a rag or mop with water in it, takes the dust off with a click.</summary>
    private void OnInteractUsing(Entity<WGWingDustedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Cleans(args.Used))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-wing-dust-wiped", ("target", Identity.Entity(ent, EntityManager))), ent, args.User);
        Undust(ent);
    }

    private bool Cleans(EntityUid tool)
    {
        if (HasComp<AbsorbentComponent>(tool))
            return _solutions.TryGetSolution(tool, AbsorbentComponent.SolutionName, out _, out var held) && Cleans(held);

        return HasComp<CleansForensicsComponent>(tool);
    }

    private static bool Cleans(Solution mixture)
    {
        return Washes.Any(reagent => mixture.GetTotalPrototypeQuantity(reagent) > 0);
    }

    private void OnExamined(Entity<WGWingDustedComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-wing-dust-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    #endregion
}
