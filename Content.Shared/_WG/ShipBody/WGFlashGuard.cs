namespace Content.Shared._WG.ShipBody;

/// <summary>
/// Follows a wanted brightness for one lamp or glow without ever flashing. Whatever is asked of it, by however many gestures at once, it
/// falls noticeably at most twice a second and never below its floor. Accessibility guidelines allow three flashes a second.
/// </summary>
public sealed class WGFlashGuard
{
    /// <summary>The least part of its true brightness a lamp is left with.</summary>
    public const float LampFloor = 0.35f;
    public const float LampCeiling = 1.35f;

    /// <summary>Seconds between the starts of two falls.</summary>
    public const double Gap = 0.5;

    /// <summary>A change smaller than this is no flash.</summary>
    public const float Notice = 0.1f;

    private readonly float _floor;
    private readonly float _ceiling;
    private float _peak;
    private float _trough;
    private bool _down;
    private double _fell = double.NegativeInfinity;

    public float Level { get; private set; }

    public WGFlashGuard(float rest, float floor, float ceiling)
    {
        Level = _peak = _trough = rest;
        _floor = floor;
        _ceiling = ceiling;
    }

    public static WGFlashGuard ForLamp() => new(1f, LampFloor, LampCeiling);

    public static WGFlashGuard ForGlow() => new(0f, 0f, 1f);

    /// <summary>Moves towards the wanted level, by at most <paramref name="most"/>, and returns where it got to.</summary>
    public float Step(float wanted, double now, float most)
    {
        wanted = Math.Clamp(wanted, _floor, _ceiling);
        var next = Level + Math.Clamp(wanted - Level, -most, most);
        if (_down)
        {
            _trough = MathF.Min(_trough, next);
            if (next > _trough + Notice)
            {
                _down = false;
                _peak = next;
            }
        }
        else
        {
            _peak = MathF.Max(_peak, next);
            if (next < _peak - Notice)
            {
                if (now - _fell < Gap)
                {
                    next = MathF.Min(Level, _peak - Notice);
                }
                else
                {
                    _down = true;
                    _fell = now;
                    _trough = next;
                }
            }
        }

        Level = next;
        return next;
    }

    /// <summary>Whether it could fall now without being held back.</summary>
    public bool Settled(double now) => now - _fell >= Gap;
}
