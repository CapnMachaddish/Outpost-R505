using System.Numerics;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.TidyMagnet;

/// <summary>The laser tidy magnets destroy real trash with: two beams, a flash and a puff, all drawn by the clients.</summary>
public sealed partial class WGTidyMagnetSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    /// <summary>Distance the sprites at both ends of a beam cover, so the beam between them is that much shorter.</summary>
    private const float BeamEnds = 1.5f;

    /// <summary>Destroys an item and shows it. Everything about it was checked just before.</summary>
    private void Fire(Entity<WGTidyMagnetComponent, TransformComponent> ent, Entity<MapGridComponent> grid, EntityUid item,
        TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        magnet.NextLaser = now + magnet.LaserInterval;
        magnet.BusyUntil = now + TimeSpan.FromSeconds(1);
        Note(magnet, WGTidyDeed.Lasered, PrototypeOf(item), now);

        var place = _transform.ToCoordinates(grid.Owner, _transform.GetMapCoordinates(item));
        ShowBeams(magnet, grid, xform.LocalPosition, place.Position);
        if (magnet.LaserPuff is { } puff)
            RaiseNetworkEvent(new ImpactEffectEvent(puff, GetNetCoordinates(place)), Filter.Pvs(place, entityMan: EntityManager));

        _audio.PlayPvs(magnet.LaserSound, uid);
        QueueDel(item);
    }

    /// <summary>Sends the clients two beams side by side as one of the events guns draw theirs with.</summary>
    private void ShowBeams(WGTidyMagnetComponent magnet, EntityUid grid, Vector2 from, Vector2 to)
    {
        var line = to - from;
        var length = line.Length();
        if (length < 0.1f)
            return;

        var along = line / length;
        var across = new Vector2(-along.Y, along.X);
        var angle = along.ToAngle();
        var ev = new SharedGunSystem.HitscanEvent();
        for (var side = -1; side <= 1; side += 2)
        {
            var start = from + across * side * magnet.LaserSpread;
            AddSprite(ev, magnet.LaserMuzzle, grid, start + along * 0.5f, angle, 1f);
            if (length > BeamEnds)
                AddSprite(ev, magnet.LaserBeam, grid, start + along * (length + 0.5f) / 2f, angle, length - BeamEnds);

            AddSprite(ev, magnet.LaserHit, grid, start + line, angle.FlipPositive(), 1f);
        }

        RaiseNetworkEvent(ev, Filter.Pvs(new EntityCoordinates(grid, to), entityMan: EntityManager));
    }

    private void AddSprite(SharedGunSystem.HitscanEvent ev, SpriteSpecifier? sprite, EntityUid grid, Vector2 place, Angle angle,
        float length)
    {
        if (sprite != null)
            ev.Sprites.Add((GetNetCoordinates(new EntityCoordinates(grid, place)), angle, sprite, length));
    }
}
