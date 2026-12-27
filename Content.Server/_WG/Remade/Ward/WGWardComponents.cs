using System.Numerics;

namespace Content.Server._WG.Remade.Ward;

/// <summary>A Monolith that is also a ship shield generator, run through the stone's Ward dial.</summary>
[RegisterComponent]
public sealed partial class WGWardComponent : Component
{
    /// <summary>The capacity the shield was last set to, so a change in the dial keeps the same share of damage.</summary>
    [ViewVariables]
    public float Capacity;

    /// <summary>Capacity and recharge state before the dial went to zero. Damage and overload keep ticking.</summary>
    public (float Capacity, bool Recharging)? Suspended;

    /// <summary>True while a rooted stone's field is up and other ships are being held out of it.</summary>
    [ViewVariables]
    public bool Walled;

    /// <summary>Ships that may go in: the stone's own and anything docked to it.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Friendly = new();

    /// <summary>The field's outline in its ship's own frame, as a centre and two radii, and the outline it came from.</summary>
    public Vector2 Centre;
    public Vector2 Radii;
    public Vector2[][]? Contours;

    /// <summary>How many times a ship has been turned back at the wall. Tests read it.</summary>
    [ViewVariables]
    public int Turned;

    [ViewVariables]
    public TimeSpan Next;

    /// <summary>Cracks from breaking guns (<see cref="WGWardBreakerComponent"/>); at the limit it shatters.</summary>
    [ViewVariables]
    public float Fracture;

    /// <summary>Cracks that shatter the field below the Crescendo.</summary>
    [DataField]
    public float FractureLimit = 100f;

    /// <summary>Cracks that shatter a rooted stone's field.</summary>
    [DataField]
    public float RootedFractureLimit = 250f;

    /// <summary>Cracks closed a second once quiet for <see cref="FractureQuiet"/>.</summary>
    [DataField]
    public float FractureMend = 4f;

    /// <summary>Seconds without a breaking hit before the cracks start to close.</summary>
    [DataField]
    public TimeSpan FractureQuiet = TimeSpan.FromSeconds(5);

    /// <summary>How long a shattered field stays down before the stone raises it again, fresh.</summary>
    [DataField]
    public TimeSpan ShatterTime = TimeSpan.FromSeconds(30);

    /// <summary>When the last breaking hit landed.</summary>
    [ViewVariables]
    public TimeSpan LastFracture;

    /// <summary>Until when the field is shattered and down.</summary>
    [ViewVariables]
    public TimeSpan ShatteredUntil;
}
