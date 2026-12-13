using System.Linq;
using Content.Server._WG.EngineCompat;
using Content.Server.Atmos.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Performance;

/// <summary>The roundstart gas mix each marked tile of a grid asks of <c>fixgridatmos</c>, kept in place of its markers.</summary>
[RegisterComponent]
public sealed partial class WGAtmosFixTilesComponent : Component
{
    /// <summary>The <see cref="AtmosFixMarkerComponent.Mode"/> of each marked tile.</summary>
    [DataField]
    public Dictionary<Vector2i, int> Modes = new();
}

/// <summary>
/// Takes atmos fix markers off a grid once it is in play. Only <c>fixgridatmos</c> reads them, and a live server held
/// 18,600; the grid remembers what they said. A map being edited isn't initialised, so it keeps its markers.
/// </summary>
public sealed partial class WGAtmosFixMarkerSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGGridSplitOriginSystem _splitOrigin = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AtmosFixMarkerComponent, MapInitEvent>(OnMarkerInit);
        SubscribeLocalEvent<WGAtmosFixTilesComponent, GridSplitEvent>(OnGridSplit);
    }

    private void OnMarkerInit(Entity<AtmosFixMarkerComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } grid)
            return;

        EnsureComp<WGAtmosFixTilesComponent>(grid).Modes[_transform.GetGridTilePositionOrDefault((ent, xform))] = ent.Comp.Mode;
        QueueDel(ent);
    }

    /// <summary>A piece that breaks off takes its tiles' modes with it, as it took the markers.</summary>
    private void OnGridSplit(Entity<WGAtmosFixTilesComponent> ent, ref GridSplitEvent args)
    {
        foreach (var piece in args.NewGrids)
        {
            // A piece numbers its tiles from its own middle, not as the grid it left did.
            if (!TryComp(piece, out MapGridComponent? grid) || !_splitOrigin.TryGetOffset(piece, ent, out var offset))
                continue;

            foreach (var (tile, mode) in ent.Comp.Modes.ToArray())
            {
                if (!_map.TryGetTileRef(piece, grid, tile - offset, out var tileRef) || tileRef.Tile.IsEmpty)
                    continue;

                EnsureComp<WGAtmosFixTilesComponent>(piece).Modes[tile - offset] = mode;
                ent.Comp.Modes.Remove(tile);
            }
        }
    }

    /// <summary>Gives a hull the modes of a section merged back into it, at the section's place on the hull.</summary>
    public void Carry(WGAtmosFixTilesComponent? section, EntityUid hull, Vector2i offset)
    {
        if (section == null || section.Modes.Count == 0)
            return;

        var modes = EnsureComp<WGAtmosFixTilesComponent>(hull).Modes;
        foreach (var (tile, mode) in section.Modes)
        {
            modes[tile + offset] = mode;
        }
    }
}
