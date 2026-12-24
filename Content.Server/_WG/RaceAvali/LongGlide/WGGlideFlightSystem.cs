using Content.Server._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.RaceAvali.LongGlide;
using Content.Shared.Damage.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceAvali.LongGlide;

/// <summary>Turns a flight that is about to run out of breath into a glide, for a flyer that is ready for one.</summary>
public sealed partial class WGGlideFlightSystem : EntitySystem
{
    [Dependency] private CEZFlightSystem _flight = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGGlideSystem _glide = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    /// <summary>Stamina left at which the wings stop beating. At none, the flyer is stunned and can't glide.</summary>
    private const float LastBreath = 6f;

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGGlideComponent, CEZFlyerComponent, StaminaComponent>();
        while (query.MoveNext(out var uid, out var glide, out var flyer, out var stamina))
        {
            if (!glide.Ready || !flyer.Active || stamina.StaminaDamage < stamina.CritThreshold - LastBreath
                || !_glide.CanOpen((uid, glide)))
                continue;

            _flight.DeactivateFlight((uid, flyer));
            _glide.TryOpen((uid, glide));
        }
    }
}
