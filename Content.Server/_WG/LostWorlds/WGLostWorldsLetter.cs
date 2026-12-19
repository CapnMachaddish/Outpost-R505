using Content.Server._WG.Planets;
using Content.Shared._WG.Planets;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.LostWorlds;

/// <summary>
/// A found letter left lying on the ground of the world it is addressed to is replaced by its answer after a while.
/// </summary>
[RegisterComponent]
public sealed partial class WGLostWorldsLetterComponent : Component
{
    /// <summary>The world it is addressed to.</summary>
    [DataField(required: true)]
    public ProtoId<WGPlanetSurfacePrototype> World;

    /// <summary>The answer left in its place.</summary>
    [DataField(required: true)]
    public EntProtoId Reply;

    /// <summary>How long it must lie on the ground there, in seconds.</summary>
    [DataField]
    public float Seconds = 180f;

    /// <summary>How long it has lain there so far. It starts over if the letter is picked up.</summary>
    [ViewVariables]
    public float Lain;
}

/// <summary>Answers letters left on the ground of the world they are addressed to.</summary>
public sealed partial class WGLostWorldsLetterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);
    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Tick;
        var answered = new List<(EntityUid Letter, EntProtoId Reply)>();
        var letters = EntityQueryEnumerator<WGLostWorldsLetterComponent, TransformComponent>();
        while (letters.MoveNext(out var uid, out var letter, out var xform))
        {
            // Lying on the ground itself: in a hand, a bag or a ship it is only being carried.
            if (xform.MapUid is not { } map || xform.ParentUid != map || !IsGroundOf(map, letter.World))
            {
                letter.Lain = 0f;
                continue;
            }

            letter.Lain += (float) Tick.TotalSeconds;
            if (letter.Lain >= letter.Seconds)
                answered.Add((uid, letter.Reply));
        }

        foreach (var (letter, reply) in answered)
        {
            SpawnAttachedTo(reply, Transform(letter).Coordinates);
            QueueDel(letter);
        }
    }

    /// <summary>Whether a map is the ground of a built world of this surface.</summary>
    public bool IsGroundOf(EntityUid map, ProtoId<WGPlanetSurfacePrototype> world)
    {
        return TryComp<WGPlanetLayerComponent>(map, out var layer) && TryGetEntity(layer.Network, out var network)
            && TryComp<WGPlanetNetworkComponent>(network, out var net) && net.GroundMap == map && net.Surface == world;
    }
}
