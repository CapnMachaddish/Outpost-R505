using System.Numerics;

namespace Content.Server.NPC.Components;

/// <summary>The bodies near a walking NPC, kept for a few ticks by its steering.</summary>
public sealed partial class NPCSteeringComponent
{
    /// <summary>Each body near the NPC, with its bounds in the NPC's parent's frame when it stands still there.</summary>
    [ViewVariables]
    public readonly List<(EntityUid Uid, Box2? Bounds)> WgNearby = new();

    /// <summary>The tick the list is looked up again.</summary>
    [ViewVariables]
    public uint WgNearbyUntil;

    /// <summary>Where the NPC stood when the list was made, in its parent's frame, and how far round it had to reach.</summary>
    [ViewVariables]
    public Vector2 WgNearbyAt;

    [ViewVariables]
    public EntityUid WgNearbyParent;

    [ViewVariables]
    public float WgNearbyRadius;
}