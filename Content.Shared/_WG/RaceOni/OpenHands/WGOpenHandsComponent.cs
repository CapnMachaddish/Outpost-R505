namespace Content.Shared._WG.RaceOni.OpenHands;

/// <summary>Someone whose bare hands guard as well as a weapon does, and whose heavy blow can throw people.</summary>
[RegisterComponent]
public sealed partial class WGOpenHandsComponent : Component
{
    /// <summary>
    /// Blunt damage two empty hands add to a punch. With the 5 it has and the tenth an Oni hits harder, that makes 11.
    /// From 12 a punch to a bare head can knock someone down.
    /// </summary>
    [DataField]
    public float Punch = 5f;

    /// <summary>What a bare guard costs next to a guard with a weapon.</summary>
    [DataField]
    public float GuardCost = 1f;

    /// <summary>How long a thrown person lies on their back.</summary>
    [DataField]
    public TimeSpan DownTime = TimeSpan.FromSeconds(1.5);

    /// <summary>Blunt damage from being thrown into a wall.</summary>
    [DataField]
    public float WallDamage = 10f;

    /// <summary>How fast a thrown person flies, in tiles a second.</summary>
    [DataField]
    public float Speed = 9f;

    /// <summary>How fast someone pushed walks back, in tiles a second.</summary>
    [DataField]
    public float PushSpeed = 4.5f;

    /// <summary>How far a push moves someone who isn't in a fight, in tiles.</summary>
    [DataField]
    public float GentlePush = 1f;

    /// <summary>The heaviest body that can be thrown, in times the thrower's own mass.</summary>
    [DataField]
    public float MaxMass = 1.5f;
}
