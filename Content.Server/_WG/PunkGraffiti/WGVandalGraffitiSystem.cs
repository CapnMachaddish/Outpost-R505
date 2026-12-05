using Content.Server.Spawners.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PunkGraffiti;

/// <summary>Lets a punk tag a spot with holo graffiti once, instead of stacking a new tag there every few minutes.</summary>
public sealed class WGVandalGraffitiSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly HashSet<EntityUid> _nearby = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGVandalGraffitiComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<WGVandalGraffitiComponent> ent, ref MapInitEvent args)
    {
        var coordinates = Transform(ent).Coordinates;
        if (!HasGraffitiNear(coordinates, ent.Comp.Spawner, ent.Comp.Range))
            SpawnAtPosition(ent.Comp.Spawner, coordinates);

        QueueDel(ent);
    }

    /// <summary>Whether anything the graffiti spawner can spawn stands within range of a spot.</summary>
    public bool HasGraffitiNear(EntityCoordinates coordinates, EntProtoId spawner, float range)
    {
        if (!_proto.TryIndex(spawner, out var proto)
            || !proto.TryGetComponent<RandomSpawnerComponent>(out var random, EntityManager.ComponentFactory))
            return false;

        _nearby.Clear();
        _lookup.GetEntitiesInRange(coordinates, range, _nearby);
        foreach (var uid in _nearby)
        {
            if (MetaData(uid).EntityPrototype?.ID is { } id && random.Prototypes.Contains(new EntProtoId(id)))
                return true;
        }

        return false;
    }
}
