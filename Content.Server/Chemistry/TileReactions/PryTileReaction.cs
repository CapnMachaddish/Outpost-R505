using Content.Server.Maps;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Construction.Components; // Mono
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components; // Mono

namespace Content.Server.Chemistry.TileReactions;

[UsedImplicitly]
[DataDefinition]
public sealed partial class PryTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        // WOLFGATE(Liquids) START: require a full dose on this tile before dismantling it
        if (reactVolume < 5)
            return FixedPoint2.Zero;
        // WOLFGATE END

        var sys = entityManager.System<TileSystem>();
        var mapSys = entityManager.System<SharedMapSystem>(); // Mono

        // Mono
        var grid = tile.GridUid;
        foreach (var ent in mapSys.GetAnchoredEntities((grid, entityManager.GetComponent<MapGridComponent>(grid)), tile.GridIndices))
        {
            // if we're not unanchorable, refuse to pry tile
            if (!entityManager.TryGetComponent<AnchorableComponent>(ent, out var anch))
                return FixedPoint2.Zero;

            if ((anch.Flags & AnchorableFlags.Unanchorable) == 0)
                return FixedPoint2.Zero;
        }

        // WOLFGATE(Caverns) START: acid never opens ground over a cavern that no tool can dig, such as Aerumna's chromite.
        if (entityManager.System<Content.Server._WG.Caverns.WGCavernDigSystem>().ResistsChemicalPrying(tile))
            return FixedPoint2.Zero;
        // WOLFGATE END

        sys.DeconstructTile(tile); // Mono - change from PryTile
        return reactVolume;
    }
}
