using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>
/// Drags a downed host an egg's parasite could infect to the nearest grown egg and nests or leaves it there, and never
/// fights a nested host (<see cref="MobHostSystem"/>).
/// </summary>
[RegisterComponent]
public sealed partial class MobTakesHostsComponent : Component
{
    /// <summary>How far from the mob it looks for a downed host.</summary>
    [DataField]
    public float SearchRange = 12f;

    /// <summary>How far from the host an egg may be. The egg also has to lie inside the mob's leash.</summary>
    [DataField]
    public float EggRange = 30f;

    /// <summary>How close to the egg the mob lets go of the host.</summary>
    [DataField]
    public float DropRange = 1f;

    /// <summary>How long the mob fights an infected host after it hurt a xeno, before leaving it alone again.</summary>
    [DataField]
    public TimeSpan AttackMemory = TimeSpan.FromSeconds(60);

    /// <summary>How close to the host the mob takes hold of it.</summary>
    [DataField]
    public float GrabRange = 1.5f;

    /// <summary>How far from the egg a resin wall to nest the host on may stand.</summary>
    [DataField]
    public float NestRange = 2.5f;

    /// <summary>How long the mob waits on a nesting it started.</summary>
    [DataField]
    public TimeSpan NestTime = TimeSpan.FromSeconds(9);

    /// <summary>When the nesting the mob started is over.</summary>
    [ViewVariables]
    public TimeSpan NestingUntil;

    /// <summary>How often a mob with no host looks for one.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long a host the mob left at an egg, or failed to take, is passed over.</summary>
    [DataField]
    public TimeSpan LeaveTime = TimeSpan.FromSeconds(30);

    /// <summary>The host the mob is taking.</summary>
    [ViewVariables]
    public EntityUid? Host;

    /// <summary>The egg it takes the host to.</summary>
    [ViewVariables]
    public EntityUid? Egg;

    /// <summary>
    /// The free side of a nest wall by the egg, when no wall takes a nest from where the mob stood: it walks there to
    /// nest, as a player goes round to a side with room.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? NestSpot;

    /// <summary>Changes with every new host, so a plan made for an old one fails.</summary>
    [ViewVariables]
    public int Revision;

    [ViewVariables]
    public TimeSpan NextCheck;
}
