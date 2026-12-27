namespace Content.Server._WG.NpcCrew.Components;

/// <summary>A crewman assigned to operate a ship's gunnery console.</summary>
[RegisterComponent]
public sealed partial class WGGunnerDutyComponent : Component
{
    [DataField] public EntityUid? Console;
    [DataField] public float Range = 3000f;

    /// <summary>The farthest the ship's guns can hit, from their ammunition; unlimited until measured.</summary>
    [ViewVariables] public float Reach = float.MaxValue;
    [ViewVariables] public TimeSpan NextReach;
    [ViewVariables] public bool AtConsole;

    /// <summary>When the costlier checks that the gunner still holds its post next run.</summary>
    [ViewVariables] public TimeSpan NextPostCheck;

    /// <summary>When the way to the console is looked at again though nothing moved, and where both stood last time.</summary>
    [ViewVariables] public TimeSpan NextReachCheck;
    public (EntityUid Console, System.Numerics.Vector2 Gunner, System.Numerics.Vector2 At) ReachedFrom;

    /// <summary>How far off the target the guns are laid right now, by the gunner's skill.</summary>
    [ViewVariables] public System.Numerics.Vector2 AimError;
    [ViewVariables] public TimeSpan NextAimError;

    /// <summary>The ship the gunner's pack fights together; chosen before a nearer threat while it can be engaged.</summary>
    [ViewVariables] public EntityUid? Focus;

    /// <summary>A part of <see cref="Focus"/> to lay the guns on, in its own frame, such as its engines; null for the hull.</summary>
    [ViewVariables] public System.Numerics.Vector2? AimPoint;
}
