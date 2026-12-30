using Content.Server.Shuttles.Components;
using Content.Shared.Conveyor;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>
/// Marks loading bays on radars and docking screens: an airlock dock with a conveyor belt on any of the eight tiles
/// around it shows in amber. A dock whose map gave it a colour of its own keeps it.
/// </summary>
public sealed partial class WGCargoDockSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityQuery<DockingComponent> _dockQuery = default!;
    [Dependency] private EntityQuery<ConveyorComponent> _conveyorQuery = default!;

    public static readonly Color CargoColor = Color.FromHex("#B8650A");
    public static readonly Color CargoHighlight = Color.FromHex("#FFA126");

    private static readonly Color PlainColor = new DockingComponent().RadarColor;

    private readonly List<EntityUid> _around = new();

    public override void Initialize()
    {
        base.Initialize();
        // Either can be built after the other. On a loading map everything is anchored before the first map init.
        SubscribeLocalEvent<DockingComponent, MapInitEvent>(OnDockInit);
        SubscribeLocalEvent<ConveyorComponent, MapInitEvent>(OnConveyorInit);
    }

    private void OnDockInit(Entity<DockingComponent> ent, ref MapInitEvent args)
    {
        if (!Plain(ent))
            return;

        FindAround(ent);
        foreach (var uid in _around)
        {
            if (!_conveyorQuery.HasComp(uid))
                continue;

            Mark(ent);
            return;
        }
    }

    private void OnConveyorInit(Entity<ConveyorComponent> ent, ref MapInitEvent args)
    {
        FindAround(ent);
        foreach (var uid in _around)
        {
            if (_dockQuery.TryComp(uid, out var dock) && Plain(dock))
                Mark(dock);
        }
    }

    private static bool Plain(DockingComponent dock) => dock.DockType == DockType.Airlock && dock.RadarColor == PlainColor;

    private static void Mark(DockingComponent dock)
    {
        dock.RadarColor = CargoColor;
        dock.HighlightedRadarColor = CargoHighlight;
    }

    /// <summary>Lists what is anchored on an entity's tile and the eight around it.</summary>
    private void FindAround(EntityUid uid)
    {
        _around.Clear();
        var xform = Transform(uid);
        if (!xform.Anchored || !TryComp<MapGridComponent>(xform.GridUid, out var grid))
            return;

        var tile = _map.TileIndicesFor(xform.GridUid.Value, grid, xform.Coordinates);
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            var anchored = _map.GetAnchoredEntities(xform.GridUid.Value, grid, tile + new Vector2i(x, y));
            while (anchored.MoveNext(out var other))
                _around.Add(other.Value);
        }
    }
}
