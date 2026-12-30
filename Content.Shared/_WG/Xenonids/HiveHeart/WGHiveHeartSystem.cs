using Content.Shared._WG.Xenonids.Hive;

namespace Content.Shared._WG.Xenonids.HiveHeart;

/// <summary>Works out the weed regen multiplier a xeno gets from nearby <see cref="WGHiveHeartComponent"/>s.</summary>
public sealed partial class WGHiveHeartSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;

    /// <summary>The largest radius any heart uses; the lookup range.</summary>
    private const float MaxRadius = 16f;

    private readonly HashSet<Entity<WGHiveHeartComponent>> _hearts = new();

    /// <summary>The strongest multiplier among the hearts in range that the xeno may draw on, or 1.</summary>
    public float GetMultiplier(EntityUid xeno)
    {
        var xform = Transform(xeno);
        if (xform.MapUid == null)
            return 1f;

        var position = _transform.GetWorldPosition(xform);
        _hearts.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, MaxRadius, _hearts, LookupFlags.Static | LookupFlags.Dynamic);

        var best = 1f;
        foreach (var heart in _hearts)
        {
            if (_hive.HasHive(heart.Owner) && !_hive.FromSameHive(xeno, heart.Owner))
                continue;

            var distance = (_transform.GetWorldPosition(heart) - position).Length();
            if (distance >= heart.Comp.Radius)
                continue;

            var multiplier = 1f + (heart.Comp.Multiplier - 1f) * (1f - distance / heart.Comp.Radius);
            best = MathF.Max(best, multiplier);
        }

        return best;
    }
}
