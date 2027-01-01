using System.Numerics;
using Content.Server._WG.Pyramid;
using Content.Shared._WG.Lattice;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Lattice;

/// <summary>The glyph swarm: missiles that overload a shield and barely mark a hull.</summary>
public sealed partial class WGLatticeSystem
{
    private static readonly EntProtoId GlyphProto = "WGLatticeGlyphMissile";

    /// <summary>Adds every anchor station, and whatever is docked at one, to a missile's spared grids.</summary>
    public void SpareAnchors(HashSet<EntityUid> spared)
    {
        var stations = EntityQueryEnumerator<WGLatticeAnchorStationComponent>();
        while (stations.MoveNext(out var station, out _))
            _shuttle.GetAllDockedShuttles(station, spared);
    }

    /// <summary>Opens the swarm on a ship: its missiles leave one after another from now on.</summary>
    private void StartSwarm(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeArmoury armoury, EntityUid target, TimeSpan now)
    {
        if (!HasComp<MapGridComponent>(target) || !InReach(target, xform, armoury.SwarmRange))
            return;

        comp.NextSwarm = now + TimeSpan.FromSeconds(armoury.SwarmEvery);
        comp.SwarmLeft = armoury.SwarmCount;
        comp.SwarmTarget = target;
        comp.NextMissile = now;
        WarnAboard(target, "wg-lattice-swarm");
        PlayAround(_transform.GetMapCoordinates(xform), armoury.GlyphLaunch, 500f, 8f);
    }

    /// <summary>Looses the next glyph missile of the swarm once its moment comes.</summary>
    private void UpdateSwarm(EntityUid station, WGLatticeAnchorStationComponent comp, TransformComponent xform,
        WGLatticeArmoury armoury, TimeSpan now)
    {
        if (comp.SwarmLeft <= 0 || now < comp.NextMissile)
            return;

        if (comp.SwarmTarget is not { } target || TerminatingOrDeleted(target) || !TryComp<MapGridComponent>(target, out var grid)
            || Transform(target).MapID != xform.MapID)
        {
            comp.SwarmLeft = 0;
            return;
        }

        comp.SwarmLeft--;
        comp.NextMissile = now + TimeSpan.FromSeconds(armoury.SwarmStep);
        var here = _transform.GetWorldPosition(Exists(comp.Core) ? comp.Core : station);
        var toward = _transform.GetWorldPosition(target) - here;
        var heading = toward.LengthSquared() > 0.01f ? Vector2.Normalize(toward) : Vector2.UnitY;
        // Launched clear of the station's hull, on the side facing the target.
        var hull = _transform.GetWorldMatrix(station).TransformBox(Comp<MapGridComponent>(station).LocalAABB);
        var origin = hull.Center + heading * (hull.Size.Length() / 2f + 8f);
        var side = comp.SwarmLeft % 2 == 0 ? 1f : -1f;
        var leave = new Angle(side * _random.NextFloat(1.1f, 2.3f)).RotateVec(heading);

        var uid = Spawn(GlyphProto, new MapCoordinates(origin + leave * _random.NextFloat(4f, 9f), xform.MapID));
        var missile = EnsureComp<WGPyramidMissileComponent>(uid);
        // Never bursts on an anchor or anything docked at one.
        SpareAnchors(missile.Spared);
        missile.Aim = HullPoint((target, grid));
        missile.Velocity = leave * armoury.SwarmSpeed;
        missile.Born = now;
        missile.Weave = _random.NextFloat(0f, MathF.Tau);
        missile.Speed = armoury.SwarmSpeed;
        missile.Turn = armoury.SwarmTurn;
        missile.Life = TimeSpan.FromSeconds(armoury.SwarmLife + Vector2.Distance(origin, _transform.GetWorldPosition(target)) / armoury.SwarmSpeed);
        missile.ShieldDamage = armoury.SwarmShieldDamage;
        missile.Explosion = armoury.SwarmExplosion;
        missile.Intensity = armoury.SwarmIntensity;
        missile.Slope = armoury.SwarmSlope;
        missile.MaxTile = armoury.SwarmMaxTile;
    }
}
