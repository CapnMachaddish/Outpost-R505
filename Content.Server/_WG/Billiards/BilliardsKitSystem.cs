using Content.Shared._WG.Billiards;

namespace Content.Server._WG.Billiards;

/// <summary>Sets out the pieces of an unpacked multi-piece table.</summary>
public sealed class BilliardsKitSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGBilliardsKitComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<WGBilliardsKitComponent> ent, ref MapInitEvent args)
    {
        // Facing south, as WGFlatpackFootprint checks the tiles.
        var coordinates = Transform(ent).Coordinates;
        foreach (var piece in ent.Comp.Pieces)
        {
            SpawnAtPosition(piece.Id, coordinates.Offset(piece.Offset));
        }

        QueueDel(ent);
    }
}
