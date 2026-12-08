using System.Linq;
using Content.Server._WG.Caverns;
using Content.Shared._WG.Contracts;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Cavern contracts: a chamber in a world's cavern, a short walk from its gate mouth, instead of a surface site.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGCavernMouthSystem _cavernMouths = default!;

    /// <summary>Tiles round the gate held while a chamber is picked, and walked through to find one.</summary>
    private const int CavernReach = 40;

    /// <summary>Steps on foot from the gate's landing to a chamber's middle.</summary>
    private const int CavernMinWalk = 12;
    private const int CavernMaxWalk = 30;

    /// <summary>Half the width of a cavern chamber's bounds.</summary>
    private const int ChamberHalf = 9;

    /// <summary>Whether a world has a cavern a contract could claim a chamber in.</summary>
    private bool HasCavern(EntityUid ground)
    {
        return TryComp<WGCavernGroundComponent>(ground, out var link) && _cavernMouths.GetGate((ground, link)) != null
               && HasComp<MapGridComponent>(link.Cavern);
    }

    /// <summary>Claims a chamber in the contract's world's cavern and arms it with natives; the cavern's grid, or null.</summary>
    private Entity<MapGridComponent>? ClaimCavern(WGContract contract, WGContractPlanet planet, int tier, bool boss)
    {
        if (contract.PlanetGround is not { } picked || !HasCavern(picked))
        {
            if (!RollPlanet(contract, planet))
                return null;
        }

        var ground = contract.PlanetGround!.Value;
        if (ExcludedWorlds.Contains(contract.PlanetWorld ?? string.Empty) || !TryComp<WGCavernGroundComponent>(ground, out var link)
            || _cavernMouths.GetGate((ground, link)) is not { } gate || !TryComp<MapGridComponent>(link.Cavern, out var grid)
            || !TryComp<BiomeComponent>(link.Cavern, out var biome))
            return null;

        var cavern = link.Cavern;
        var reach = new Box2i(gate.Origin - new Vector2i(CavernReach, CavernReach), gate.Origin + new Vector2i(CavernReach, CavernReach));
        // Nobody may be down there yet: hold the rock round the gate so the walk and the spawns find it standing.
        var held = _biome.WgHoldArea((cavern, biome, grid), reach);
        if (ChamberNear((cavern, grid), gate.Origin, reach) is not { } middle)
        {
            // Holds are not counted: rock another contract holds here stays held.
            var shared = _contracts.Values.Where(c => c != contract && c.CavernGrid == cavern).SelectMany(c => c.HeldChunks).ToHashSet();
            _biome.WgReleaseChunks(cavern, held.Where(chunk => !shared.Contains(chunk)));
            return null;
        }

        contract.CavernGrid = cavern;
        contract.HeldChunks = held;
        contract.SiteBounds = new Box2i(middle - new Vector2i(ChamberHalf, ChamberHalf), middle + new Vector2i(ChamberHalf, ChamberHalf));
        contract.SiteFocus = middle;
        contract.Site = _transform.ToMapCoordinates(_map.GridTileToLocal(cavern, grid, middle));
        SpawnNatives(contract, (cavern, grid), planet.Hostiles, tier, boss);
        return (cavern, grid);
    }

    /// <summary>A random open tile a short walk from the gate's landing, through the cavern's open floor.</summary>
    private Vector2i? ChamberNear(Entity<MapGridComponent> cavern, Vector2i landing, Box2i reach)
    {
        var steps = new Dictionary<Vector2i, int> { [landing] = 0 };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(landing);
        var candidates = new List<Vector2i>();
        while (queue.TryDequeue(out var at))
        {
            var walked = steps[at];
            if (walked >= CavernMinWalk)
                candidates.Add(at);
            if (walked >= CavernMaxWalk)
                continue;

            foreach (var step in Steps)
            {
                var next = at + step;
                if (!reach.Contains(next) || steps.ContainsKey(next) || !_map.TryGetTileRef(cavern, cavern.Comp, next, out var tile)
                    || _turf.IsSpace(tile) || _turf.IsTileBlocked(cavern, next, CollisionGroup.Impassable, cavern.Comp))
                    continue;

                steps[next] = walked + 1;
                queue.Enqueue(next);
            }
        }

        return candidates.Count == 0 ? null : _random.Pick(candidates);
    }

    /// <summary>Gives a cavern chamber back: its rock may unload again, and what was left in it goes unless someone is there.</summary>
    private void ReleaseCavern(WGContract contract)
    {
        if (contract.CavernGrid is not { } cavern)
            return;

        var shared = _contracts.Values.Where(c => c != contract && c.CavernGrid == cavern).SelectMany(c => c.HeldChunks).ToHashSet();
        _biome.WgReleaseChunks(cavern, contract.HeldChunks.Where(chunk => !shared.Contains(chunk)));
        contract.HeldChunks.Clear();

        var watched = contract.Site is { } site && PlayerNear(site, SiteKeepRange, living: true);
        foreach (var uid in contract.Spawned.Concat(contract.Targets).Concat(contract.Anomalies))
        {
            if (!watched && !TerminatingOrDeleted(uid))
                QueueDel(uid);
        }

        contract.Spawned.Clear();
        contract.Targets.Clear();
        contract.Anomalies.Clear();
        contract.CavernGrid = null;
        contract.SiteFocus = null;
    }
}
