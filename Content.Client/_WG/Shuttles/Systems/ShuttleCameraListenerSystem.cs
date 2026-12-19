using System.Numerics;
using Content.Shared._WG.Shuttles;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Client._WG.Shuttles.Systems;

/// <summary>
/// Keeps positional sound centred on the pilot's body while a ship camera view carries their eye away.
/// The engine listens from the eye, so each sound is judged from the body and placed to match.
/// Always takes over the engine's per-sound pass, which turns a sound up before checking its range or placing it: an
/// unplaced source sits at the map origin, so anyone standing there heard blips of far-off sounds (CC is at the origin).
/// </summary>
/// <remarks>
/// The engine also turns a sound up, range unchecked, each time its state arrives, until the next pass. The lobby listens
/// from the origin too, so a sound that can't be heard is kept <see cref="Away"/>, where full volume is still silent.
/// </remarks>
public sealed partial class ShuttleCameraListenerSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    /// <summary>Where a sound nobody here should hear is kept, far past any sound's range.</summary>
    public static readonly Vector2 Away = new(1_000_000f, 1_000_000f);

    private EntityQuery<PhysicsComponent> _physicsQuery;
    private MapCoordinates _body;
    private Vector2 _shift;

    /// <summary>Whether sound is being heard from the pilot's body instead of the camera.</summary>
    public bool Active { get; private set; }

    /// <summary>Where positional sound is heard from: the body in a camera view, otherwise the eye.</summary>
    public MapCoordinates GetListener() => Active ? _body : _audio.GetListenerCoordinates();

    /// <summary>What to add to a sound's world position so the eye-bound engine listener hears it from the body.</summary>
    public Vector2 SourceShift => Active ? _shift : Vector2.Zero;

    public override void Initialize()
    {
        base.Initialize();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        // The body's position has to be in hand before the audio system's parallel pass reads it.
        UpdatesBefore.Add(typeof(AudioSystem));
        UpdatesOutsidePrediction = true;
        _audio.ProcessStreamOverride += Process;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _audio.ProcessStreamOverride -= Process;
        Active = false;
    }

    /// <summary>
    /// Keeps sounds that have just arrived away until the audio pass has judged them. A global sound has no place and is
    /// never given one: music is stereo, and a Debug client asserts when a stereo source is placed.
    /// </summary>
    public override void Update(float frameTime)
    {
        var query = AllEntityQuery<AudioComponent>();
        while (query.MoveNext(out var audio))
        {
            if (!audio.Started && !audio.Global)
                audio.Position = Away;
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_player.LocalEntity is not { } pilot ||
            !TryComp<ShuttleCameraComponent>(pilot, out var camera) || camera.View == ShuttleCameraView.Helm ||
            !TryComp(pilot, out TransformComponent? xform) || xform.MapID == MapId.Nullspace)
        {
            Active = false;
            return;
        }

        _body = _xform.GetMapCoordinates(pilot, xform);
        _shift = _eye.CurrentEye.Position.Position - _body.Position;
        Active = true;
    }

    /// <summary>
    /// Judges one sound from the body: false beyond its range, otherwise where the eye-bound listener must be told it is.
    /// </summary>
    public static bool TryPlace(Vector2 body, Vector2 shift, Vector2 source, float maxDistance, float zOffset,
        out Vector2 placed, out Vector2 delta, out float distance)
    {
        delta = source - body;
        distance = delta.Length();
        placed = default;
        if (MathF.Sqrt(distance * distance + zOffset * zOffset) > maxDistance)
            return false;

        if (distance > 0f && distance < 0.01f)
        {
            source = body;
            delta = Vector2.Zero;
            distance = 0f;
        }

        placed = source + shift;
        return true;
    }

    /// <summary>
    /// Whether a positional sound on one map can be heard from another. Never from nullspace, where the lobby listens and
    /// where the client keeps whatever it has lost the place of.
    /// </summary>
    public static bool SharesMap(MapId listener, MapId source)
    {
        return listener != MapId.Nullspace && listener == source;
    }

    private static void Silence(AudioComponent component)
    {
        component.Gain = 0f;
        component.Position = Away;
    }

    /// <summary>The engine's own per-sound pass, heard from the listener and turned up last. Runs on the audio job's threads.</summary>
    private void Process(EntityUid entity, AudioComponent component, TransformComponent xform, MapCoordinates eye)
    {
        var listener = Active ? _body : eye;
        var shift = Active ? _shift : Vector2.Zero;
        if (!component.Started)
        {
            component.Started = true;
            component.StartPlaying();
        }

        if (component.Global)
        {
            // Only ever turned down, as the engine does: it is heard from wherever the listener is.
            if (xform.MapID != MapId.Nullspace && listener.MapId != xform.MapID)
            {
                component.Gain = 0f;
                return;
            }

            component.Volume = component.Params.Volume;
            return;
        }

        if (!SharesMap(listener.MapId, xform.MapID))
        {
            Silence(component);
            return;
        }

        var parent = xform.ParentUid;
        // A grid whose physics hasn't arrived (or is mid-teardown) logs an error per sound per frame and resolves to the origin.
        var source = (component.Flags & AudioFlags.GridAudio) != 0x0 && _physicsQuery.TryGetComponent(parent, out var gridPhysics)
            ? _maps.GetGridPosition((parent, gridPhysics, null))
            : _xform.GetWorldPosition(entity);

        if (!TryPlace(listener.Position, shift, source, component.MaxDistance, _audio.ZOffset,
                out var placed, out var delta, out var distance))
        {
            Silence(component);
            return;
        }

        var occlusion = (component.Flags & AudioFlags.NoOcclusion) == AudioFlags.NoOcclusion
            ? 0f
            : _audio.GetOcclusion(listener, delta, distance, parent);
        component.Position = placed;

        if (_physicsQuery.TryGetComponent(parent, out var physics))
            component.Velocity = _physics.GetMapLinearVelocity(parent, physics);

        component.Volume = component.Params.Volume;
        component.Occlusion = occlusion;
    }
}
