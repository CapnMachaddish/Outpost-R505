using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using JetBrains.Annotations;
using Robust.Shared.Map;

namespace Content.Shared._WG.Billiards;

/// <summary>Construction condition: every tile of a multi-tile footprint, turned with the build direction, is free.</summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class TilesNotBlocked : IConstructionCondition
{
    private static readonly TileNotBlocked Tile = new();

    /// <summary>Tile offsets from the placed tile, facing south.</summary>
    [DataField(required: true)]
    public List<Vector2i> Tiles = new();

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        var rotation = direction.ToAngle();
        foreach (var tile in Tiles)
        {
            if (!Tile.Condition(user, location.Offset(rotation.RotateVec(tile)), direction))
                return false;
        }

        return true;
    }

    public ConstructionGuideEntry GenerateGuideEntry()
    {
        return Tile.GenerateGuideEntry();
    }
}
