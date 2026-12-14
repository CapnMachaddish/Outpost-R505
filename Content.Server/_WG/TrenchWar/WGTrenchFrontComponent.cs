namespace Content.Server._WG.TrenchWar;

/// <summary>On a trench world's ground: the works as they were laid, for whatever runs the war over them.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGTrenchFrontComponent : Component
{
    public int Seed;

    /// <summary>The ground tile the plan's own zero lies on: the world's centre.</summary>
    public Vector2i Origin;

    public WGTrenchPlan Plan = new();

    /// <summary>Whether every tile of the plan is on the ground.</summary>
    public bool Laid;
}
