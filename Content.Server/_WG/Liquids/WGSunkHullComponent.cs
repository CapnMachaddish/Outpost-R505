namespace Content.Server._WG.Liquids;

/// <summary>A hull that sank this round, which rises again once it is sealed and dry. Mapped wrecks never have it.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGSunkHullComponent : Component
{
    /// <summary>Flood steps in a row the hull has been found dry.</summary>
    public int DrySteps;

    /// <summary>The line the crew were last told about what holds the hull down, so each reason is told once.</summary>
    public string? Told;
}
