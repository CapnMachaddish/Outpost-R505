namespace Content.Server._WG.Numob;

/// <summary>The home area a mob belongs to. Set by <see cref="MobAreaSystem"/>.</summary>
[RegisterComponent]
public sealed partial class MobAreaComponent : Component
{
    /// <summary>The grid the home area lies on.</summary>
    [ViewVariables]
    public EntityUid Grid;

    /// <summary>The home area, in the grid's local coordinates.</summary>
    [ViewVariables]
    public Box2 Box;
}
