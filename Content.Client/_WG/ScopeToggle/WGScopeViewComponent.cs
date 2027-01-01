using System.Numerics;

namespace Content.Client._WG.ScopeToggle;

/// <summary>The view of someone looking through a scope, or still moving back from one.</summary>
[RegisterComponent]
[Access(typeof(WGScopeViewSystem))]
public sealed partial class WGScopeViewComponent : Component
{
    /// <summary>The gun the view is moving to, or null on the way back.</summary>
    [ViewVariables]
    public EntityUid? Gun;

    /// <summary>The offset the current move started from.</summary>
    [ViewVariables]
    public Vector2 Start;

    [ViewVariables]
    public Vector2 Offset;

    /// <summary>Seconds since the current move started.</summary>
    [ViewVariables]
    public float Elapsed;
}
