namespace Content.Shared._WG.RaceDiona;

/// <summary>One of the nymphs a Diona's body came apart into.</summary>
[RegisterComponent]
public sealed partial class WGGestaltNymphComponent : Component
{
    /// <summary>The body it was part of, which is what its siblings have in common. Known to the server only.</summary>
    [ViewVariables]
    public EntityUid Body;
}
