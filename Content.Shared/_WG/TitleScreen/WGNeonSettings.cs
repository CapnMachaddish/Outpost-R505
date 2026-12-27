using Robust.Shared.Serialization;

namespace Content.Shared._WG.TitleScreen;

/// <summary>The effects the lobby title's neon rule can play.</summary>
public enum WGNeonEffect : byte
{
    /// <summary>A cream highlight runs the length of the tube once. Random.</summary>
    Sweep,

    /// <summary>The tube dips twice and settles, like neon catching. Random, and once as the lobby opens.</summary>
    Stutter,

    /// <summary>Fine ticks fade in above and below the tube, hold and fade out. Random.</summary>
    Ticks,

    /// <summary>A pulse runs out both ways from under the pointer when it comes onto the title.</summary>
    Pulse,

    /// <summary>The drift speeds up and the bloom brightens when the player presses Join Round, then eases back.</summary>
    Charge,
}

/// <summary>How the lobby's neon rule behaves, set from the SSymphony panel and the same for every player.</summary>
[Serializable, NetSerializable]
public sealed class WGNeonSettings
{
    /// <summary>Whether the colours drift along the tube.</summary>
    public bool Drift = true;

    /// <summary>Seconds for the colours to travel the whole rule once.</summary>
    public float DriftSeconds = 30f;

    /// <summary>Whether the tube has its bloom.</summary>
    public bool Glow = true;

    /// <summary>How often the random effects come: 1 is normal, 2 twice as often, 0 never.</summary>
    public float RandomRate = 1f;

    /// <summary>The effects that may play; a disabled one plays only when the panel forces it.</summary>
    public HashSet<WGNeonEffect> Enabled = new(WGNeonTimings.All);

    public WGNeonSettings Clone()
    {
        return new WGNeonSettings
        {
            Drift = Drift,
            DriftSeconds = DriftSeconds,
            Glow = Glow,
            RandomRate = RandomRate,
            Enabled = new HashSet<WGNeonEffect>(Enabled),
        };
    }
}

/// <summary>The neon rule's settings, sent on joining and whenever the panel changes them.</summary>
[Serializable, NetSerializable]
public sealed class WGNeonSettingsEvent : EntityEventArgs
{
    public WGNeonSettings Settings;

    public WGNeonSettingsEvent(WGNeonSettings settings)
    {
        Settings = settings;
    }
}

/// <summary>Plays one effect on every client's rule now, whether or not it is enabled.</summary>
[Serializable, NetSerializable]
public sealed class WGNeonTriggerEvent : EntityEventArgs
{
    public WGNeonEffect Effect;

    public WGNeonTriggerEvent(WGNeonEffect effect)
    {
        Effect = effect;
    }
}

/// <summary>Timings and shapes of the neon rule's effects, kept apart from drawing so they can be tested.</summary>
public static class WGNeonTimings
{
    /// <summary>Every effect, in the panel's order.</summary>
    public static readonly WGNeonEffect[] All =
    {
        WGNeonEffect.Sweep, WGNeonEffect.Stutter, WGNeonEffect.Ticks, WGNeonEffect.Pulse, WGNeonEffect.Charge,
    };

    public const float MinDriftSeconds = 8f;
    public const float MaxDriftSeconds = 180f;
    public const float MaxRandomRate = 4f;

    /// <summary>The panel's name for an effect.</summary>
    public static string Id(WGNeonEffect effect) => effect.ToString().ToLowerInvariant();

    /// <summary>The effect a panel name stands for.</summary>
    public static bool TryParse(string id, out WGNeonEffect effect)
    {
        foreach (var candidate in All)
        {
            if (Id(candidate) != id)
                continue;
            effect = candidate;
            return true;
        }

        effect = default;
        return false;
    }

    /// <summary>Whether the effect comes on its own, rather than from the player's pointer or a button.</summary>
    public static bool IsRandom(WGNeonEffect effect) => effect is WGNeonEffect.Sweep or WGNeonEffect.Stutter or WGNeonEffect.Ticks;

    /// <summary>Seconds an effect lasts.</summary>
    public static float Duration(WGNeonEffect effect) => effect switch
    {
        WGNeonEffect.Sweep => 1.2f,
        WGNeonEffect.Stutter => 0.32f,
        WGNeonEffect.Ticks => 2f,
        WGNeonEffect.Pulse => 0.7f,
        _ => 0.8f,
    };

    /// <summary>The shortest and longest wait between two plays of a random effect, at the normal rate.</summary>
    public static (float Min, float Max) Interval(WGNeonEffect effect) => effect switch
    {
        WGNeonEffect.Sweep => (45f, 90f),
        WGNeonEffect.Stutter => (180f, 420f),
        _ => (120f, 240f),
    };

    /// <summary>
    /// The wait before the next play of a random effect, from a roll between 0 and 1; null when the rate is zero or the
    /// effect isn't random.
    /// </summary>
    public static float? NextWait(WGNeonEffect effect, float rate, float roll)
    {
        if (!IsRandom(effect) || rate <= 0)
            return null;
        var (min, max) = Interval(effect);
        return (min + (max - min) * Math.Clamp(roll, 0f, 1f)) / MathF.Min(rate, MaxRandomRate);
    }

    /// <summary>How fast random waits run down: the rate, capped at <see cref="MaxRandomRate"/>, and 0 when it's off.</summary>
    public static float RateScale(float rate) => rate <= 0 ? 0f : MathF.Min(rate, MaxRandomRate);

    /// <summary>The tube's brightness through a stutter, from 0 to 1 of its length: two dips, then steady.</summary>
    public static float StutterBrightness(float t)
    {
        return t switch
        {
            < 0.15f => 0.25f,
            < 0.3f => 1f,
            < 0.5f => 0.45f,
            _ => 1f,
        };
    }

    /// <summary>How strongly the ticks show through their run: in over the first fifth, out over the last quarter.</summary>
    public static float TicksStrength(float t)
    {
        if (t <= 0 || t >= 1)
            return 0;
        return MathF.Min(1f, MathF.Min(t / 0.2f, (1f - t) / 0.25f));
    }

    /// <summary>Where the sweep's highlight is centred, as a share of the width (it starts and ends off the rule).</summary>
    public static float SweepCentre(float t)
    {
        var eased = t * t * (3f - 2f * t);
        return -0.1f + 1.2f * eased;
    }

    /// <summary>How much a charge adds, 1 at the press falling smoothly to 0.</summary>
    public static float ChargeStrength(float t)
    {
        if (t < 0 || t >= 1)
            return 0;
        var left = 1f - t;
        return left * left;
    }

    /// <summary>How far a charge carries the colours along the rule in all, in lengths of the texture.</summary>
    public const float ChargeDistance = 1f;

    /// <summary>
    /// How far a charge moves the colours between two points of its run (0 at the press, 1 at its end), as lengths of the
    /// texture; quickest at the press, and over the whole run exactly <see cref="ChargeDistance"/>.
    /// </summary>
    public static float ChargeTravel(float from, float to)
    {
        static float Left(float t) => MathF.Pow(1f - Math.Clamp(t, 0f, 1f), 3f);
        return ChargeDistance * (Left(from) - Left(to));
    }
}
