namespace Content.Shared._WG.Moyo;

/// <summary>
/// One torch as it moves through its moods on a client. However often the mood is switched, a new one waits for the
/// pulse in progress, then the light goes over to it in one even second before its own pulses start. So no two pulses
/// come within half a second of each other across a switch either.
/// </summary>
public sealed class WGMoyoMoodLight
{
    /// <summary>Seconds one mood takes to go over into the next.</summary>
    public const double FadeSeconds = 1.0;

    private bool _running;
    private WGMoyoMood _mood;

    /// <summary>When the mood's own pattern starts, after the fade to it.</summary>
    private double _start;

    /// <summary>The level the fade began at.</summary>
    private float _from;

    /// <summary>The clock never runs back for the light: a client's can by a hair.</summary>
    private double _now;

    /// <summary>The torch went out: the next time it is lit it starts at its mood's resting light.</summary>
    public void Reset()
    {
        _running = false;
        _now = 0;
    }

    /// <summary>The share of its energy the torch burns at now, on its way to this mood.</summary>
    public float Step(WGMoyoMood mood, double seconds, bool soft)
    {
        _now = Math.Max(_now, seconds);
        if (!_running)
        {
            _running = true;
            _mood = mood;
            _start = _now;
        }

        var level = GetLevel(soft);
        if (mood == _mood || _now < _start || !WGMoyoMoodPattern.CanLeave(_mood, _now - _start))
            return level;

        _mood = mood;
        _from = level;
        _start = _now + FadeSeconds;
        return level;
    }

    private float GetLevel(bool soft)
    {
        if (_now >= _start)
            return WGMoyoMoodPattern.GetLevel(_mood, _now - _start, soft);

        var left = (float) ((_start - _now) / FadeSeconds);
        return MathHelper.Lerp(WGMoyoMoodPattern.GetRest(_mood), _from, left);
    }
}