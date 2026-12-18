namespace Content.Server._WG.Numob;

/// <summary>Keeps a mob from shooting, grenading or smashing a window that would vent its air into vacuum.</summary>
[RegisterComponent]
public sealed partial class MobWindowCareComponent : Component
{
    /// <summary>Whether the mob cares at all. A suicidal mob turns it off.</summary>
    [DataField]
    public bool Enabled = true;

    /// <summary>
    /// Whether the mob still cares while it stands in vacuum itself. It has no air of its own to lose.
    /// </summary>
    [DataField]
    public bool CaresInVacuum;

    /// <summary>Suppression above which the mob is under attack and fires through a venting window.</summary>
    [DataField]
    public float Suppression = 0.05f;

    /// <summary>How far past its target the mob checks for a venting window, since misses keep flying.</summary>
    [DataField]
    public float Overshoot = 8f;

    /// <summary>A venting window this close to where a thrown item lands stops the throw.</summary>
    [DataField]
    public float BlastRadius = 2f;
}
