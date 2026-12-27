using System;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._WG.Howitzer;

/// <summary>Tracks the reload shown on a 90 mm howitzer.</summary>
[RegisterComponent]
public sealed partial class WGHowitzerVisualsComponent : Component
{
    /// <summary>End of the cycle currently playing.</summary>
    public TimeSpan ReadyAt;
}

/// <summary>Plays recoil and loading once per shot, then turns the ready light green.</summary>
public sealed partial class WGHowitzerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGHowitzerVisualsComponent, GunComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var cycle, out var gun, out var sprite))
        {
            // Recoil sets LastFire to NextFire only when a shot actually leaves the barrel.
            var readyAt = gun.LastFire == gun.NextFire && gun.NextFire > now ? gun.NextFire : TimeSpan.Zero;
            if (cycle.ReadyAt == readyAt)
                continue;

            cycle.ReadyAt = readyAt;
            var firing = readyAt != TimeSpan.Zero;
            _sprite.LayerSetRsiState((uid, sprite), 0, firing ? "firing" : "idle");
            if (firing)
                _sprite.LayerSetAnimationTime((uid, sprite), 0, 0f);
        }
    }
}
