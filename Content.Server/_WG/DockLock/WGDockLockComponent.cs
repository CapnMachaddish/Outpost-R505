namespace Content.Server._WG.DockLock;

/// <summary>On a docking port its crew locked: it takes no new docking and its own helm won't undock it.</summary>
[RegisterComponent]
public sealed partial class WGDockLockComponent : Component
{
    /// <summary>Locked by a Judge: a clamp that also holds the ship docked to it, whose own helm can't undock either.</summary>
    [DataField]
    public bool Clamp;
}
