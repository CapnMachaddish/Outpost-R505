using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Billiards;

/// <summary>
/// A flatpack whose contents span several tiles. Flatpacks only check the tile they lie on, so this checks the rest
/// before it unpacks.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGFlatpackFootprintComponent : Component
{
    /// <summary>Tile offsets from the flatpack's tile that must be free, facing south.</summary>
    [DataField(required: true)]
    public List<Vector2i> Tiles = new();
}

/// <summary>Refuses to unpack a <see cref="WGFlatpackFootprintComponent"/> flatpack unless its whole footprint is free.</summary>
public sealed class WGFlatpackFootprintSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private AnchorableSystem _anchorable = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGFlatpackFootprintComponent, InteractUsingEvent>(OnInteractUsing,
            before: new[] { typeof(SharedFlatpackSystem) });
    }

    private void OnInteractUsing(Entity<WGFlatpackFootprintComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled
            || !TryComp(ent, out FlatpackComponent? flatpack)
            || !_tool.HasQuality(args.Used, flatpack.QualityNeeded)
            || _container.IsEntityInContainer(ent)
            || flatpack.Entity is not { } contents
            || !_prototype.Resolve(contents, out var proto)
            || !proto.TryGetComponent<FixturesComponent>(out var fixtures, EntityManager.ComponentFactory))
        {
            return;
        }

        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var (layer, mask) = SharedPhysicsSystem.GetHardCollision(fixtures);
        var center = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        foreach (var offset in ent.Comp.Tiles)
        {
            var tile = center + offset;
            if (_map.TryGetTileRef(gridUid, grid, tile, out var tileRef)
                && !tileRef.Tile.IsEmpty
                && _anchorable.TileFree((gridUid, grid), tile, layer, mask))
            {
                continue;
            }

            _popup.PopupPredicted(Loc.GetString("flatpack-unpack-no-room"), ent, args.User);
            args.Handled = true;
            return;
        }
    }
}
