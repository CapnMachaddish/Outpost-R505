using Content.Shared._WG.GroundCover;
using Content.Shared._WG.Liquids;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.GroundCover;

public sealed partial class WGGroundCoverSystem
{
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> PickaxeTag = "Pickaxe";
    private const string PryQuality = "Prying";

    private void InitializeIceBreak()
    {
        SubscribeLocalEvent<ToolComponent, AfterInteractEvent>(OnCutTerrain,
            before: new[] { typeof(SharedToolSystem), typeof(Content.Server._WG.Caverns.WGCavernDigSystem) });
        SubscribeLocalEvent<ToolComponent, WGCutIceEvent>(OnCutFinished);
        SubscribeLocalEvent<WGFreezableWaterComponent, InteractUsingEvent>(OnIceInteract);
        SubscribeLocalEvent<WGFreezableWaterComponent, WGIceBreakDoAfterEvent>(OnIceBroken);
    }

    private void OnCutTerrain(Entity<ToolComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target != null ||
            !_tag.HasTag(ent, PickaxeTag) && !_tool.HasQuality(ent, PryQuality))
            return;
        var click = _transform.ToMapCoordinates(args.ClickLocation);
        if (!_map.TryFindGridAt(click, out var grid, out var map))
            return;
        var cell = _map.TileIndicesFor(grid, map, click);
        if (!IsLake((grid, map), cell) || IsOpenWater(grid, cell))
            return;

        var cut = new WGCutIceEvent { Grid = GetNetEntity(grid), Cell = cell };
        var duration = TimeSpan.FromSeconds(4 / MathF.Max(0.05f, ent.Comp.SpeedModifier));
        var action = new DoAfterArgs(EntityManager, args.User, duration, cut, ent, target: ent, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        if (!_doAfter.TryStartDoAfter(action))
            return;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-ice-breaking"), args.User, args.User);
    }

    private void OnCutFinished(Entity<ToolComponent> ent, ref WGCutIceEvent args)
    {
        if (args.Cancelled || args.Handled || !TryGetEntity(args.Grid, out var grid) ||
            !TryComp<MapGridComponent>(grid, out var map) ||
            !_interaction.InRangeUnobstructed(args.User, _map.GridTileToLocal(grid.Value, map, args.Cell), popup: false) ||
            !BreakTerrainHole(grid.Value, args.Cell))
            return;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-ice-broken"), args.User, args.User);
    }

    /// <summary>Cut the same temporary fishing hole into frozen terrain as into mapped lake entities.</summary>
    public bool BreakTerrainHole(EntityUid grid, Vector2i cell)
    {
        var index = WGSnowCover.IndexIn(cell);
        if (GetIceChunk(grid, cell) is not { } chunk || !chunk.IsFrozen(index) || !chunk.Terrain.Contains(index))
            return false;
        chunk.Holes ??= new Dictionary<int, float>();
        chunk.Holes[index] = (float) HoleTime.TotalSeconds;
        ApplyIce(grid, WGSnowCover.ChunkOf(cell), chunk);
        return true;
    }

    private void OnIceInteract(Entity<WGFreezableWaterComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.Frozen
            || !_tag.HasTag(args.Used, PickaxeTag) && !_tool.HasQuality(args.Used, PryQuality))
            return;

        var speed = TryComp<ToolComponent>(args.Used, out var tool) ? tool.SpeedModifier : 1f;
        var doAfter = new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(ent.Comp.BreakSeconds / MathF.Max(speed, 0.05f)),
            new WGIceBreakDoAfterEvent(), ent, target: ent, used: args.Used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(Loc.GetString("wg-ice-breaking"), args.User, args.User);
        args.Handled = true;
    }

    private void OnIceBroken(Entity<WGFreezableWaterComponent> ent, ref WGIceBreakDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (BreakHole(ent))
            _popup.PopupEntity(Loc.GetString("wg-ice-broken"), args.User, args.User);
    }

    /// <summary>Breaks a hole in frozen water back to open water, which freezes over again after a while.</summary>
    public bool BreakHole(Entity<WGFreezableWaterComponent> ent)
    {
        if (!ent.Comp.Frozen)
            return false;

        var xform = Transform(ent);
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            if (GetIceChunk(gridUid, tile) is { } chunk)
            {
                chunk.Holes ??= new Dictionary<int, float>();
                chunk.Holes[WGSnowCover.IndexIn(tile)] = (float) HoleTime.TotalSeconds;
            }

            SetDepth(gridUid, tile, 0);
        }

        SetFrozen(ent, false);
        return true;
    }
}
