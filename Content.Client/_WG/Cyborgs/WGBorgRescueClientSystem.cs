using System.Collections.Generic;
using System.Numerics;
using Content.Client._CE.ZLevels.Core;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceResomi.ShoulderSeat;
using Content.Shared.Buckle.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cyborgs;

/// <summary>Offsets buckled passengers according to the carrier and camera direction.</summary>
public sealed partial class WGBorgRescueClientSystem : EntitySystem
{
    private const float BackViewPatientLift = 0.4f;
    private const float SideViewPatientLift = 0.2f;

    /// <summary>Where a rider small enough for one shoulder sits, in tiles for a carrier of ordinary size.</summary>
    private static readonly Vector2 ShoulderSeat = new(0.17f, 0.42f);

    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly HashSet<EntityUid> _renderedPatients = new();
    private readonly HashSet<EntityUid> _currentPatients = new();
    private readonly Dictionary<EntityUid, int> _originalDrawDepths = new();
    private readonly Dictionary<EntityUid, Vector2> _lastSpriteOffsets = new();
    private readonly Dictionary<EntityUid, Vector2> _appliedSpriteOffsets = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(CEClientZLevelsPostAnimSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        _currentPatients.Clear();

        var query = EntityQueryEnumerator<BorgChassisComponent, StrapComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var strap, out var strapSprite))
        {
            var direction = (_transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation).GetCardinalDir();
            var patientLift = direction switch
            {
                Direction.North => BackViewPatientLift,
                Direction.East or Direction.West => SideViewPatientLift,
                _ => 0f
            };
            var drawDepth = strapSprite.DrawDepth + (direction switch
            {
                Direction.North => 2,
                Direction.South => -1,
                _ => 1
            });

            foreach (var patient in strap.BuckledEntities)
                DrawPassenger(patient, new Vector2(0f, patientLift), drawDepth);
        }

        var rides = EntityQueryEnumerator<WGShoulderRideComponent, StrapComponent, SpriteComponent>();
        while (rides.MoveNext(out var carrier, out _, out var seat, out var sprite))
        {
            var size = _shape.Metrics(carrier);
            var direction = (_transform.GetWorldRotation(carrier) + _eye.CurrentEye.Rotation).GetCardinalDir();
            foreach (var rider in seat.BuckledEntities)
            {
                if (HasComp<WGShoulderPerchComponent>(rider))
                {
                    var across = direction switch { Direction.South => 1, Direction.North => -1, _ => 0 };
                    DrawPassenger(rider, new Vector2(across * ShoulderSeat.X * size.Width, ShoulderSeat.Y * size.Height), sprite.DrawDepth + 1);
                    continue;
                }

                var shoulders = size.Height >= 1.5f * _shape.Metrics(rider).Height;
                var side = direction switch { Direction.East => -1, Direction.West => 1, _ => 0 };
                var offset = new Vector2(shoulders ? 0f : side * 0.18f * size.Width,
                    (shoulders ? 0.36f : 0.23f) * size.Height);
                DrawPassenger(rider, offset, sprite.DrawDepth + (direction == Direction.South ? -1 : 1));
            }
        }

        foreach (var patient in _renderedPatients)
        {
            if (_currentPatients.Contains(patient))
                continue;

            RestorePatientVisuals(patient);
        }

        _renderedPatients.Clear();
        foreach (var patient in _currentPatients)
            _renderedPatients.Add(patient);
    }

    private void DrawPassenger(EntityUid patient, Vector2 offset, int drawDepth)
    {
        if (!TryComp<BuckleComponent>(patient, out _)
            || !TryComp<SpriteComponent>(patient, out var patientSprite))
            return;

        _originalDrawDepths.TryAdd(patient, patientSprite.DrawDepth);

        var originalOffset = patientSprite.Offset;
        if (_lastSpriteOffsets.TryGetValue(patient, out var lastOffset)
            && lastOffset == patientSprite.Offset
            && _appliedSpriteOffsets.TryGetValue(patient, out var lastApplied))
        {
            originalOffset -= lastApplied;
        }

        var spriteOffset = originalOffset + offset;
        if (patientSprite.Offset != spriteOffset)
            _sprite.SetOffset((patient, patientSprite), spriteOffset);

        _lastSpriteOffsets[patient] = spriteOffset;
        _appliedSpriteOffsets[patient] = offset;

        if (patientSprite.DrawDepth != drawDepth)
            _sprite.SetDrawDepth((patient, patientSprite), drawDepth);

        _currentPatients.Add(patient);
    }

    private void RestorePatientVisuals(EntityUid patient)
    {
        if (!_originalDrawDepths.TryGetValue(patient, out var original))
            return;

        if (TryComp<SpriteComponent>(patient, out var patientSprite))
        {
            _sprite.SetDrawDepth((patient, patientSprite), original);
            if (_lastSpriteOffsets.TryGetValue(patient, out var lastOffset)
                && patientSprite.Offset == lastOffset
                && _appliedSpriteOffsets.TryGetValue(patient, out var appliedOffset))
            {
                _sprite.SetOffset((patient, patientSprite), patientSprite.Offset - appliedOffset);
            }
        }

        _originalDrawDepths.Remove(patient);
        _lastSpriteOffsets.Remove(patient);
        _appliedSpriteOffsets.Remove(patient);
    }
}
