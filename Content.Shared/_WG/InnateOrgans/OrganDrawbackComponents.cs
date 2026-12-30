namespace Content.Shared._WG.InnateOrgans;

/// <summary>Blood slow to clot: a wound left alone bleeds for longer.</summary>
[RegisterComponent]
public sealed partial class WGThinBloodComponent : Component
{
    /// <summary>How many times longer a bleed takes to clot.</summary>
    [DataField]
    public float ClotTime = 2.5f;
}

/// <summary>A body that doesn't shiver, so the cold gets into it and slows it down.</summary>
[RegisterComponent]
public sealed partial class WGNoShiverComponent : Component;

/// <summary>A pump that loses hydraulic fluid, and makes none while there is enough left to lose.</summary>
[RegisterComponent]
public sealed partial class WGLeakyPumpComponent : Component
{
    /// <summary>Units lost a minute.</summary>
    [DataField]
    public float LossPerMinute = 3f;

    /// <summary>The share of its fluid at which it stops: under the line where a chassis falls, over the one where it shuts down.</summary>
    [DataField]
    public float Floor = 0.45f;

    /// <summary>The shares at which its owner is told, highest first.</summary>
    [DataField]
    public List<float> Warnings = new() { 0.75f, 0.6f };
}

/// <summary>A chassis that takes more from its cell than it should.</summary>
[RegisterComponent]
public sealed partial class WGHungryCellComponent : Component
{
    /// <summary>What it takes on top, as a share of the ordinary drain.</summary>
    [DataField]
    public float Extra = 0.5f;
}

/// <summary>Bones that break from less.</summary>
[RegisterComponent]
public sealed partial class WGGlassBonesComponent : Component
{
    /// <summary>How many times harder a hit counts for whether and how badly a bone breaks. The damage stays the same.</summary>
    [DataField]
    public float Trauma = 1.5f;
}

/// <summary>A module that can't be pulled out of the chassis bay: a fault whose points can't be had for free.</summary>
[RegisterComponent]
public sealed partial class WGFixedModuleComponent : Component;
