namespace Content.Server._WG.Cloning;

/// <summary>A body grown from a genetic record, in a pod or otherwise, and whose it is.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGGrownBodyComponent : Component
{
    [ViewVariables]
    public EntityUid Mind;

    /// <summary>Whether its owner came back in it by themselves. While it lives, no pod makes them another.</summary>
    [ViewVariables]
    public bool Gathered;
}
