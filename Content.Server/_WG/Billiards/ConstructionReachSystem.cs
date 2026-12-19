using System.Linq;
using Content.Shared._WG.Billiards;

namespace Content.Server._WG.Billiards;

/// <summary>Measures construction reach to the nearest tile of a <see cref="TilesNotBlocked"/> footprint.</summary>
public sealed partial class ConstructionReachSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGConstructionReachEvent>(OnReach);
    }

    private void OnReach(ref WGConstructionReachEvent args)
    {
        if (args.Prototype.Conditions.OfType<TilesNotBlocked>().FirstOrDefault() is not { Tiles.Count: > 0 } footprint)
            return;

        var user = _transform.GetMapCoordinates(args.User).Position;
        var rotation = args.Rotation.GetCardinalDir().ToAngle();
        var target = args.Target;
        args.Target = footprint.Tiles
            .Select(tile => target.Offset(rotation.RotateVec(tile)))
            .MinBy(spot => (_transform.ToMapCoordinates(spot).Position - user).LengthSquared());
    }
}
