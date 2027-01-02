using System.Linq;
using System.Numerics;
using Content.Server._WG.Shards;
using Content.Server._WG.WolfWeather;
using Content.Shared._WG.WolfWeather;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Maps;
using Content.Shared.Physics;
using JetBrains.Annotations;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Events;

/// <summary>What an event is like for those who are there.</summary>
public enum WGDenTone : byte
{
    Calm,
    Strange,

    /// <summary>Somebody may get hurt. It never begins by itself, and everybody there is asked first.</summary>
    Dangerous,
}

/// <summary>Something that happens in a zone with people in it, such as a flock that settles or a night of mushrooms.</summary>
[Prototype("wgDenEvent")]
public sealed partial class WGDenEventPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>What those in the zone notice of it.</summary>
    [DataField]
    public LocId? Says;

    [DataField]
    public WGDenTone Tone = WGDenTone.Calm;

    /// <summary>The kinds of zones it can happen in. Left empty, all of them.</summary>
    [DataField]
    public List<ProtoId<WGShardKindPrototype>> Kinds = new();

    /// <summary>How likely it is beside the others. 0 leaves it to gamemasters.</summary>
    [DataField]
    public float Weight = 1f;

    [DataField]
    public int LeastPeople = 1;

    /// <summary>Whether it needs the dark.</summary>
    [DataField]
    public bool Night;

    /// <summary>Minutes until what came with it goes again, once nobody is near.</summary>
    [DataField]
    public float Minutes = 15f;

    [DataField(required: true)]
    public List<WGDenEventPart> Parts = new();
}

/// <summary>Where an event happens, and who is there.</summary>
public sealed record WGDenEventScene(EntityUid Map, IReadOnlyList<EntityUid> People, TimeSpan Lasts, Random Random);

/// <summary>One thing an event does.</summary>
[ImplicitDataDefinitionForInheritors, MeansImplicitUse]
public abstract partial class WGDenEventPart
{
    /// <summary>Does it, and gives what came with it.</summary>
    public abstract IEnumerable<EntityUid> Begin(IEntityManager entMan, WGDenEventScene scene);
}

/// <summary>Things or animals appear some way off from somebody.</summary>
public sealed partial class WGDenEventSpawn : WGDenEventPart
{
    private const int Tries = 30;

    [DataField(required: true)]
    public EntityTableSelector Table = default!;

    /// <summary>The least and the most times the table is rolled.</summary>
    [DataField]
    public Vector2i Count = new(1, 1);

    /// <summary>The least and the most tiles from that person.</summary>
    [DataField]
    public Vector2 Reach = new(8, 16);

    /// <summary>Whether all of it is in one place, as a herd is.</summary>
    [DataField]
    public bool Together;

    public override IEnumerable<EntityUid> Begin(IEntityManager entMan, WGDenEventScene scene)
    {
        var tables = entMan.System<EntityTableSystem>();
        var count = scene.Random.Next(Count.X, Count.Y + 1);
        EntityCoordinates? place = null;
        for (var i = 0; i < count; i++)
        {
            if (!Together || place == null)
                place = FindPlace(entMan, scene);
            if (place is not { } at)
                yield break;

            foreach (var id in tables.GetSpawns(Table, scene.Random))
            {
                yield return entMan.SpawnAttachedTo(id, at);
            }
        }
    }

    /// <summary>Ground that somebody could stand on. Null if there is none after some tries.</summary>
    private EntityCoordinates? FindPlace(IEntityManager entMan, WGDenEventScene scene)
    {
        var transform = entMan.System<SharedTransformSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var turf = entMan.System<TurfSystem>();
        if (scene.People.Count == 0 || !entMan.TryGetComponent(scene.Map, out MapGridComponent? grid))
            return null;

        var near = transform.GetWorldPosition(scene.People[scene.Random.Next(scene.People.Count)]);
        for (var i = 0; i < Tries; i++)
        {
            var angle = scene.Random.NextSingle() * MathF.PI * 2;
            var reach = Reach.X + scene.Random.NextSingle() * (Reach.Y - Reach.X);
            var tile = (near + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach).Floored();
            if (maps.TryGetTileRef(scene.Map, grid, tile, out var there) && !there.Tile.IsEmpty && turf.GetContentTileDefinition(there).WGLiquidDepth <= 0
                && !turf.IsTileBlocked(scene.Map, tile, CollisionGroup.MobMask))
                return new EntityCoordinates(scene.Map, tile + new Vector2(0.5f, 0.5f));
        }

        return null;
    }
}

/// <summary>The weather changes for as long as the event lasts.</summary>
public sealed partial class WGDenEventWeather : WGDenEventPart
{
    [DataField(required: true)]
    public ProtoId<WolfWeatherPrototype> Weather;

    public override IEnumerable<EntityUid> Begin(IEntityManager entMan, WGDenEventScene scene)
    {
        entMan.System<WolfWeatherSystem>().SetWeather(scene.Map, Weather, scene.Lasts);
        return Enumerable.Empty<EntityUid>();
    }
}

/// <summary>Everybody in the zone hears something, from nowhere in particular.</summary>
public sealed partial class WGDenEventSound : WGDenEventPart
{
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    public override IEnumerable<EntityUid> Begin(IEntityManager entMan, WGDenEventScene scene)
    {
        entMan.System<AudioSystem>().PlayGlobal(Sound, Filter.BroadcastMap(entMan.GetComponent<TransformComponent>(scene.Map).MapID), true);
        return Enumerable.Empty<EntityUid>();
    }
}
