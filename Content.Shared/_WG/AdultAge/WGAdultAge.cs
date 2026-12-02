using Content.Shared.Humanoid.Prototypes;

namespace Content.Shared._WG.AdultAge;

/// <summary>
/// Every character is at least 18, whatever its species' own age range says. A synthetic species may list a lower
/// minimum (an IPC's "age" is how long it has run), but the server never keeps a character below this age.
/// </summary>
public static class WGAdultAge
{
    /// <summary>The youngest any character may be.</summary>
    public const int Minimum = 18;

    /// <summary>The species' minimum age, never below <see cref="Minimum"/>.</summary>
    public static int MinAge(SpeciesPrototype species)
    {
        return Math.Max(species.MinAge, Minimum);
    }

    /// <summary>The species' maximum age, never below <see cref="Minimum"/>.</summary>
    public static int MaxAge(SpeciesPrototype species)
    {
        return Math.Max(species.MaxAge, Minimum);
    }

    /// <summary>The age clamped to the species' range, with the range never reaching below <see cref="Minimum"/>.</summary>
    public static int Clamp(int age, SpeciesPrototype species)
    {
        return Math.Clamp(age, MinAge(species), MaxAge(species));
    }

    /// <summary>The age with no species to go by: at least <see cref="Minimum"/>.</summary>
    public static int Clamp(int age)
    {
        return Math.Max(age, Minimum);
    }
}
