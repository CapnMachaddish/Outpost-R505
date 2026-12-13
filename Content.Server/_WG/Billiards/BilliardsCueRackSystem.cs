using Content.Server.Construction;
using Content.Shared._WG.Billiards;
using Content.Shared.Destructible;

namespace Content.Server._WG.Billiards;

/// <summary>
/// Empties a table's cue rack onto the floor when the table is pried up or broken, and starts a table finished from
/// its frame with an empty rack, so rebuilding one can't mint cues.
/// </summary>
public sealed class BilliardsCueRackSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGBilliardsCueRackComponent, ConstructionChangeEntityEvent>(OnChangeEntity);
        SubscribeLocalEvent<WGBilliardsCueRackComponent, DestructionEventArgs>(OnDestruction);
    }

    /// <summary>
    /// Drops the rack's cues where the table stands. A piece that no longer holds a multi-piece table's game, such as
    /// one of two tables pushed together, still drops its own.
    /// </summary>
    public void DropCues(Entity<WGBilliardsCueRackComponent> ent)
    {
        var coordinates = Transform(ent).Coordinates;
        for (var i = 0; i < ent.Comp.Cues; i++)
        {
            SpawnAtPosition(ent.Comp.Cue, coordinates);
        }

        ent.Comp.Cues = 0;
        Dirty(ent);
    }

    private void OnChangeEntity(Entity<WGBilliardsCueRackComponent> ent, ref ConstructionChangeEntityEvent args)
    {
        if (args.Old == ent.Owner)
        {
            DropCues(ent);
        }
        else if (args.New == ent.Owner)
        {
            ent.Comp.Cues = 0;
            Dirty(ent);
        }
    }

    private void OnDestruction(Entity<WGBilliardsCueRackComponent> ent, ref DestructionEventArgs args)
    {
        DropCues(ent);
    }
}
