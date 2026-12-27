using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Spawns a work post's output when a worker finishes a visit there.</summary>
public sealed partial class MobWorkOutputSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<EntityUid> _nearby = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobWorkOutputComponent, MobWorkCompletedEvent>(OnCompleted);
    }

    private void OnCompleted(Entity<MobWorkOutputComponent> ent, ref MobWorkCompletedEvent args)
    {
        var coordinates = Transform(ent).Coordinates;
        _nearby.Clear();
        _lookup.GetEntitiesInRange(coordinates, ent.Comp.Range, _nearby, LookupFlags.Dynamic | LookupFlags.Sundries);

        var count = 0;
        foreach (var uid in _nearby)
        {
            if (MetaData(uid).EntityPrototype?.ID == ent.Comp.Spawn.Id && ++count >= ent.Comp.MaxNearby)
                return;
        }

        SpawnAttachedTo(ent.Comp.Spawn, coordinates);
    }
}
