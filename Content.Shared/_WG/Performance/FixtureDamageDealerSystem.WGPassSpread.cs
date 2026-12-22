using Content.Shared._WG.Performance;
using Robust.Shared.Timing;

namespace Content.Shared._Mono.Fixtures;

public sealed partial class FixtureDamageDealerSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>Seconds one pass's dealers are shared out over; the rest of the second is slack.</summary>
    private const float WGPassSeconds = 0.5f;

    private readonly WGPassShare<Entity<FixtureDamageDealerComponent>> _wgPass = new();

    /// <summary>
    /// The dealers to run this tick. The timer still starts a pass once a second; each dealer then runs at the same
    /// place in every pass, so it deals as often as before.
    /// </summary>
    private List<Entity<FixtureDamageDealerComponent>> WGDealersDue(float frameTime)
    {
        if (_updateTimer <= _updateCooldown)
        {
            _updateTimer += frameTime;
        }
        else
        {
            _updateTimer -= _updateCooldown;
            _wgPass.Start(_entities, WGTickSpread.Period(_wgTiming, WGPassSeconds));
        }

        return _wgPass.Take();
    }
}
