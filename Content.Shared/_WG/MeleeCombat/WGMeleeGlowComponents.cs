using Robust.Shared.Utility;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// A weapon whose melee marks take its glow: the light-strike ghosts and target marks, the heavy windup's mode mark and
/// the released sweep draw in its first recolourable (WGGags) colour instead of the mode's. The windup wedge, guard,
/// parry, clash and status colours stay as they are.
/// </summary>
[RegisterComponent]
public sealed partial class WGMeleeTintFromGagsComponent : Component;

/// <summary>
/// A crescent that replays a slash a beat behind it, around the swinger and turned to the swing, in the weapon's first
/// recolourable colour (white without one). Thrusts and blunt strikes leave none.
/// </summary>
[RegisterComponent]
public sealed partial class WGMeleeEchoComponent : Component
{
    /// <summary>The frames, drawn facing north and sweeping left to right with the swinger at the centre.</summary>
    [DataField(required: true)]
    public SpriteSpecifier.Rsi Sprite = default!;

    /// <summary>Seconds after the strike the echo starts, about when the swing's own arc ends.</summary>
    [DataField]
    public float Delay = 0.07f;

    /// <summary>Seconds the frames take.</summary>
    [DataField]
    public float Duration = 0.24f;

    /// <summary>Also echo a released heavy swing.</summary>
    [DataField]
    public bool Heavy;
}
