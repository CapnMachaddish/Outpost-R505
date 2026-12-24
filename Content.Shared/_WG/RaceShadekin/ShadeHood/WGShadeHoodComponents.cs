namespace Content.Shared._WG.RaceShadekin.ShadeHood;

/// <summary>A cloak whose hood takes a moment to pull up. Pushing it back is quick.</summary>
[RegisterComponent]
public sealed partial class WGShadeCloakComponent : Component
{
    [DataField]
    public TimeSpan RaiseTime = TimeSpan.FromSeconds(2);

    /// <summary>The wait is over, so the next toggle puts the hood up.</summary>
    [ViewVariables]
    public bool Ready;

    /// <summary>When the hood last came down. A wait that began before then was not for putting it up.</summary>
    [ViewVariables]
    public TimeSpan LoweredAt;
}

/// <summary>
/// The hood itself. On a Shadekin's head it makes the light on them count as two steps weaker, never less than Low, and
/// covers their eyes.
/// </summary>
[RegisterComponent]
public sealed partial class WGShadeHoodComponent : Component;
