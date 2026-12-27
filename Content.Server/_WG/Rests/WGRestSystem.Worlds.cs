using System.Numerics;
using Content.Server._WG.Planets;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.CodaSong;
using Content.Shared._WG.Planets;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Rests;

/// <summary>A pocket's worlds are not built until a ship comes for one: this builds it as she nears, and gives it its song.</summary>
public sealed partial class WGRestSystem
{
    private static readonly EntProtoId PocketSinger = "WGPocketSinger";

    /// <summary>How far a pocket's singer reaches: the whole of whatever map it is on.</summary>
    private const float SongReach = 1000000f;

    /// <summary>Maps that already have their pocket's singer.</summary>
    private readonly HashSet<EntityUid> _sung = new();

    /// <summary>How many of a world's orbit ranges out a ship is when the world is built for her.</summary>
    private const float BuildReach = 2f;

    [Dependency] private WGPlanetNetworkSystem _networks = default!;

    /// <summary>Worlds that would not build, so they are not tried every tick.</summary>
    private readonly HashSet<EntityUid> _unbuildable = new();

    /// <summary>Fills a map with its pocket's song, once.</summary>
    private void Sing(EntityUid map, WGPocketComponent pocket)
    {
        if (!_sung.Add(map) || pocket.Kind is not { } kindId || !_proto.TryIndex(kindId, out var kind) || kind.Song == null)
            return;

        var singer = SpawnAttachedTo(PocketSinger, new EntityCoordinates(map, Vector2.Zero));
        var source = EnsureComp<WGSongSourceComponent>(singer);
        source.Source = kind.Song;
        source.Range = SongReach;
        source.Turned = kind.SongTurned;
        source.Presence = kind.SongNear;
        Dirty(singer, source);
    }

    /// <summary>Gives every layer of a pocket's built worlds the pocket's song, however they came to be built.</summary>
    private void SingOnWorlds()
    {
        var worlds = EntityQueryEnumerator<WGSectorPlanetComponent, TransformComponent>();
        while (worlds.MoveNext(out _, out var world, out var xform))
        {
            if (!TryComp<WGPocketComponent>(xform.MapUid, out var pocket) || !TryGetEntity(world.Network, out var network)
                || !TryComp<WGPlanetNetworkComponent>(network, out var layers))
                continue;

            Sing(layers.GroundMap, pocket);
            Sing(layers.OrbitMap, pocket);
            foreach (var layer in layers.Layers)
            {
                Sing(layer, pocket);
            }

            foreach (var layer in layers.LowerLayers)
            {
                Sing(layer, pocket);
            }
        }
    }

    /// <summary>Builds a pocket's world for the first crewed ship that comes near it, one world a tick.</summary>
    private void BuildWorlds()
    {
        SingOnWorlds();
        var aboard = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (aboard.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is not { } map || !HasComp<WGPocketComponent>(map) || xform.GridUid is not { } ship
                || !HasComp<ShuttleComponent>(ship) || !_mobs.IsAlive(uid))
                continue;

            if (TryBuildWorldNear(map, _transform.GetWorldPosition(xform)))
                return;
        }
    }

    /// <summary>Builds the unbuilt world of a pocket that a point is within reach of. Returns whether one was built.</summary>
    public bool TryBuildWorldNear(EntityUid map, Vector2 at)
    {
        var worlds = EntityQueryEnumerator<WGSectorPlanetComponent, TransformComponent>();
        while (worlds.MoveNext(out var uid, out var world, out var xform))
        {
            if (xform.MapUid != map || world.Network != null || world.Surface is not { } id || _unbuildable.Contains(uid)
                || !_proto.TryIndex(id, out var surface))
                continue;

            var reach = surface.OrbitRange * BuildReach;
            if ((_transform.GetWorldPosition(xform) - at).LengthSquared() > reach * reach)
                continue;

            if (_networks.TryBuildNetwork((uid, world), out _))
            {
                Log.Info($"{ToPrettyString(uid)} was built for a ship that came near it.");
                return true;
            }

            _unbuildable.Add(uid);
            Log.Error($"{ToPrettyString(uid)} could not be built for a ship that came near it.");
            return false;
        }

        return false;
    }
}
