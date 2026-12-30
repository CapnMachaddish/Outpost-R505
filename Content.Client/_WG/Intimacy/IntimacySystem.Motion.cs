using System.Numerics;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Intimacy;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;

    private IntimacyView? _motion;
    private IntimacyView? _layerView;
    private EntityUid? _raised;
    private int _baseDepth;
    private int _appliedDepth;

    /// <summary>Override only the front sprite and respect later depth changes from other systems.</summary>
    private void UpdateLayer()
    {
        if (_layerView is not { } view || !IsOpen
            || !TryGetEntity(view.Self, out var self) || !TryGetEntity(view.PartnerBody, out var other))
        {
            RestoreDepth();
            return;
        }

        var front = view.Layer == InteractionLayer.Self ? self.Value : other.Value;
        var back = front == self.Value ? other.Value : self.Value;
        if (_raised != front)
            RestoreDepth();
        if (!TryComp<SpriteComponent>(front, out var sprite) || !TryComp<SpriteComponent>(back, out var behind))
        {
            RestoreDepth();
            return;
        }

        if (_raised == null || sprite.DrawDepth != _appliedDepth)
            _baseDepth = sprite.DrawDepth;
        _raised = front;
        _appliedDepth = Math.Max(_baseDepth, behind.DrawDepth + 1);
        if (sprite.DrawDepth != _appliedDepth)
            _sprites.SetDrawDepth((front, sprite), _appliedDepth);
    }

    private void RestoreDepth()
    {
        if (_raised is { } uid && TryComp<SpriteComponent>(uid, out var sprite)
            && sprite.DrawDepth == _appliedDepth && _baseDepth != _appliedDepth)
            _sprites.SetDrawDepth((uid, sprite), _baseDepth);
        _raised = null;
    }

    private void ClearLayer()
    {
        _layerView = null;
        RestoreDepth();
    }
    private TimeSpan? _releasedAt;
    private const float ReleaseSeconds = 0.48f;
    private readonly Lean _self = new();
    private readonly Lean _partner = new();
    private readonly Lean _furniture = new();

    private sealed class Lean
    {
        public EntityUid? Body;
        public Vector2 Baseline;
        public Vector2 Applied;
        public float Strength;
        public Vector2 Smoothed;
        public Angle BaseRotation;
        public Angle AppliedRotation;
        public float Tilt;
        public Vector2 ReleaseFrom;
        public float ReleaseTilt;
        public float Arc;
    }

    /// <summary>Start from the displayed offsets even when the pose was released mid-lift.</summary>
    private void BeginRelease(IntimacyView old)
    {
        _releasedAt = _timing.CurTime;
        var actor = old.StartedHold ? _self : _partner;
        foreach (var lean in new[] { _self, _partner })
        {
            lean.ReleaseFrom = lean.Smoothed;
            lean.ReleaseTilt = lean.Tilt;
            lean.Arc = old.Hold switch
            {
                PartnerHold.Lap when lean == actor => 0.09f,
                PartnerHold.Piggyback when lean == actor => 0.06f,
                PartnerHold.NeckLift when lean != actor => -0.035f,
                PartnerHold.Cradle when lean != actor => 0.04f,
                PartnerHold.WallSlam when lean != actor => 0.025f,
                _ => 0f,
            };
        }
    }

    /// <summary>Both clients sample the same server clock. No transform or physics changes are predicted.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        ExpireStains();
        UpdateLayer();
        _vision.Advance(frameTime);
        if (_releasedAt is { } start && (!IsOpen || (_timing.CurTime - start).TotalSeconds >= ReleaseSeconds))
            _releasedAt = null;
        if (_motion is not { } view)
        {
            if (_releasedAt != null)
            {
                if (_self.Body is { } self)
                    Apply(_self, self, null, Vector2.Zero, frameTime);
                if (_partner.Body is { } partner)
                    Apply(_partner, partner, null, Vector2.Zero, frameTime);
                Restore(_furniture);
                return;
            }
            // Pixel shift and walking offsets have come off by this point in the frame.
            if (_self.Body != null || _partner.Body != null || _furniture.Body != null)
                RestoreMotion();
            return;
        }

        var a = GetEntity(view.Self);
        var b = GetEntity(view.PartnerBody);
        var elapsed = (float) (_timing.CurTime - view.Started).TotalSeconds;
        if (!IsOpen || !Exists(a) || !Exists(b))
        {
            _motion = null;
            RestoreMotion();
            return;
        }

        var delta = _transform.GetWorldPosition(b) - _transform.GetWorldPosition(a);
        if (view.PartnerInitiated)
            delta = -delta;
        var distance = delta.Length();
        var axis = distance > 0.01f ? delta / distance : Vector2.Zero;
        var attached = view.Phase == IntimacyPhase.Attached;
        var idle = view.Phase == IntimacyPhase.Idle;
        var phase = MathF.Tau * elapsed * 1000 / (attached ? 2500 : view.IntervalMs);
        var wave = 0.5f - 0.5f * MathF.Cos(phase);
        var amount = view.Intensity switch
        {
            InteractionIntensity.Gentle => 0.02f,
            InteractionIntensity.Strong => 0.04f,
            _ => 0.03f,
        };
        var style = !attached && view.Action is { } id
            ? _proto.Index<IntimacyActionPrototype>(id).Style : InteractionStyle.Hold;
        if (idle || view.Paused)
            amount = 0;
        var side = new Vector2(axis.Y, -axis.X);
        if (distance < 0.01f)
            side = Vector2.UnitX;
        var reach = Math.Min(amount, distance * 0.2f);
        var swing = MathF.Sin(phase);
        var lift = Vector2.UnitY * amount;
        var offset = axis * reach * (0.25f + wave * 0.75f);
        var movement = style switch
        {
            InteractionStyle.Hold => offset * 0.6f + lift * (wave * 0.14f),
            InteractionStyle.Kiss => offset * (1.4f - wave) + lift * ((1 - wave) * 0.4f),
            InteractionStyle.Massage => offset + side * (amount * swing * 0.35f),
            InteractionStyle.Glide => side * (amount * swing) + offset * 0.5f,
            InteractionStyle.Tap => offset + lift * (MathF.Abs(swing) * 0.36f),
            InteractionStyle.Pulse => offset + lift * (wave * wave * 0.8f),
            InteractionStyle.Buzz => offset * 0.5f + side * (amount * swing * 0.2f),
            InteractionStyle.Chime => side * (swing * amount) + lift * (MathF.Abs(swing) * 0.8f),
            InteractionStyle.Rock => offset + lift * (wave * 0.9f),
            _ => offset + lift * (swing * 0.45f),
        };
        var lag = phase - 0.55f;
        var recoil = 0.5f - 0.5f * MathF.Cos(lag);
        var response = -axis * reach * (0.25f + recoil * 0.5f)
            + lift * (MathF.Sin(lag) * (style == InteractionStyle.Rock ? 0.62f : 0.23f))
            + side * (amount * MathF.Sin(lag) * (style == InteractionStyle.Glide ? 0.7f : 0.14f));
        var stance = view.Stance;
        var close = axis * Math.Min(distance * 0.31f, 0.24f);
        var anchor = stance switch
        {
            PairPose.Facing => close * 0.6f,
            PairPose.Embrace => close,
            PairPose.Behind => close + Vector2.UnitY * 0.07f,
            PairPose.Alongside => close * 0.4f + side * 0.055f,
            PairPose.Lap => close * 1.6f + Vector2.UnitY * 0.08f,
            PairPose.Kneeling => close * 0.6f - Vector2.UnitY * 0.11f,
            PairPose.Reclining => close * 0.5f,
            PairPose.Spooning => close + Vector2.UnitY * 0.04f,
            PairPose.Leaning => -close * 0.22f,
            PairPose.AllFours => close * 0.35f - Vector2.UnitY * 0.045f,
            _ => Vector2.Zero,
        };
        if (attached && !view.Posed || view.Embrace)
            anchor += close * 0.32f;
        var held = HoldOffsets(view, a, b);
        void Animate(Lean lean, EntityUid uid, InteractionPosture? posture, bool follow, MotionState state)
        {
            var strength = state.Level switch { MotionLevel.Subtle => 0.62f, MotionLevel.Pronounced => 1.3f, _ => 1f };
            strength *= state.Stage switch
            {
                ReactionStage.Starting => 0.75f,
                ReactionStage.Building => 1.12f,
                ReactionStage.Peak => 1.24f,
                ReactionStage.Recovery => 0.55f,
                _ => 1f,
            };
            var position = follow ? -anchor * (stance == PairPose.Lap ? 0.15f : 0.46f) : anchor;
            // The hold places the bodies. The running action still contributes its normal small motion.
            if (view.Hold != PartnerHold.None)
                position = (uid == a) == view.StartedHold ? held.Actor : held.Partner;
            var sway = (follow ? response : movement) * strength;
            // Keep the rhythmic motion small without shrinking the chosen pose.
            const float maxSway = 0.05f;
            if (sway.LengthSquared() > maxSway * maxSway)
                sway = Vector2.Normalize(sway) * maxSway;
            var tilt = posture == InteractionPosture.Standing
                ? MathF.Sin(follow ? lag : phase) * Math.Min(1f, 20f * amount * strength)
                : 0f;
            Apply(lean, uid, posture, position + sway, frameTime, tilt);
        }
        Animate(_self, a, view.Posture, view.PartnerInitiated, view.Motion);
        if (!view.Solo)
            Animate(_partner, b, view.PartnerPosture, !view.PartnerInitiated, view.PartnerMotion);
        // A body moved twice takes each offset as the base of the other and drifts away.
        if (TryGetEntity(view.Furniture, out var furniture) && furniture != a && furniture != b
            && !HasComp<WGShoulderRideComponent>(furniture))
            Apply(_furniture, furniture.Value, null, -lift * (recoil * 0.34f) + side * (swing * amount * 0.09f), frameTime);
        else
            Restore(_furniture);
    }

    /// <summary>Keep the original roles across action switches. Only move whole sprites, never physics bodies.</summary>
    private (Vector2 Actor, Vector2 Partner) HoldOffsets(IntimacyView view, EntityUid self, EntityUid partner)
    {
        if (view.Hold == PartnerHold.None)
            return default;

        var from = _transform.GetWorldPosition(view.StartedHold ? self : partner);
        var to = _transform.GetWorldPosition(view.StartedHold ? partner : self);
        var delta = to - from;
        var distance = delta.Length();
        var axis = distance > 0.01f ? delta / distance : Vector2.Zero;
        var close = axis * Math.Min(distance * 0.42f, 0.38f);
        var up = (-_eye.CurrentEye.Rotation).RotateVec(Vector2.UnitY);
        var age = Math.Max(0f, (float) (_timing.CurTime - view.HeldSince).TotalSeconds);
        switch (view.Hold)
        {
            case PartnerHold.Cradle:
                var scoop = Math.Clamp(age / 0.42f, 0f, 1f);
                return (close * 0.62f, -close + up * (0.18f * scoop + 0.06f * MathF.Sin(MathF.PI * scoop)));
            case PartnerHold.Piggyback:
                var climb = Math.Clamp(age / 0.5f, 0f, 1f);
                return (axis * Math.Min(distance * 0.8f, 0.64f) + up * (0.29f * climb + 0.08f * MathF.Sin(MathF.PI * climb)), -close * 0.2f);
            case PartnerHold.Nestle:
                return (close * 1.4f, -close * 1.4f);
            case PartnerHold.Lap:
                var hop = Math.Clamp(age / 0.45f, 0f, 1f);
                return (axis * Math.Min(distance * 0.86f, 0.66f) + up * (0.09f + 0.4f * hop * (1f - hop)), -close * 0.15f);
            case PartnerHold.NeckLift:
                return (close * 0.75f, -close + up * (0.24f * Math.Clamp(age / 0.28f, 0f, 1f)));
            case PartnerHold.WallSlam when view.HoldWall is { } net && TryGetEntity(net, out var wall)
                && Exists(wall):
                var direction = _transform.GetWorldPosition(wall.Value) - to;
                var push = direction * (0.16f + 0.13f * Math.Max(0f, 1f - age / 0.26f));
                return (close + push * 0.3f, push);
            default:
                return default;
        }
    }

    /// <summary>Ease posture changes and preserve offsets written by other effects.</summary>
    private void Apply(Lean lean, EntityUid uid, InteractionPosture? posture, Vector2 world, float frameTime,
        float tiltDegrees = 0f)
    {
        if (lean.Body != uid)
            Restore(lean);
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var strength = posture switch
        {
            InteractionPosture.Seated => 0.55f,
            InteractionPosture.Lying or InteractionPosture.Reclining => 0.3f,
            _ => 1f,
        };
        if (_releasedAt == null || posture != null)
            lean.Strength += (strength - lean.Strength) * (1f - MathF.Exp(-12f * frameTime));
        if (lean.Body == null || !SameOffset(sprite.Offset, lean.Applied))
            lean.Baseline = sprite.Offset;
        if (lean.Body == null || !SameRotation(sprite.Rotation, lean.AppliedRotation))
            lean.BaseRotation = sprite.Rotation;

        var ease = 1f - MathF.Exp(-16f * frameTime);
        if (_releasedAt is { } start && lean != _furniture)
        {
            var t = Math.Clamp((float) (_timing.CurTime - start).TotalSeconds / ReleaseSeconds, 0f, 1f);
            var blend = t * t * (3f - 2f * t);
            var up = (-_eye.CurrentEye.Rotation).RotateVec(Vector2.UnitY);
            lean.Smoothed = Vector2.Lerp(lean.ReleaseFrom, world, blend) + up * (lean.Arc * MathF.Sin(MathF.PI * t));
            lean.Tilt = lean.ReleaseTilt + (tiltDegrees - lean.ReleaseTilt) * blend;
        }
        else
        {
            lean.Smoothed = Vector2.Lerp(lean.Smoothed, world, ease);
            lean.Tilt += (tiltDegrees - lean.Tilt) * ease;
        }
        var rotation = _transform.GetWorldRotation(uid);
        if (sprite.SnapCardinals)
            rotation -= rotation.GetCardinalDir().ToAngle();
        var local = (sprite.NoRotation ? _eye.CurrentEye.Rotation : -rotation).RotateVec(lean.Smoothed);
        lean.Body = uid;
        lean.Applied = lean.Baseline + local * lean.Strength;
        lean.AppliedRotation = lean.BaseRotation + Angle.FromDegrees(lean.Tilt);
        _sprites.SetOffset((uid, sprite), lean.Applied);
        if (sprite.Rotation != lean.AppliedRotation)
            _sprites.SetRotation((uid, sprite), lean.AppliedRotation);
    }

    // Stacked visual effects can leave rounding error when subtracting their contribution.
    private static bool SameOffset(Vector2 a, Vector2 b) => Vector2.DistanceSquared(a, b) < 1e-10f;
    private static bool SameRotation(Angle a, Angle b) => Math.Abs(a.Theta - b.Theta) < 1e-5;

    private void Restore(Lean lean)
    {
        if (lean.Body is { } uid && TryComp<SpriteComponent>(uid, out var sprite))
        {
            if (SameOffset(sprite.Offset, lean.Applied))
                _sprites.SetOffset((uid, sprite), lean.Baseline);
            if (SameRotation(sprite.Rotation, lean.AppliedRotation) && sprite.Rotation != lean.BaseRotation)
                _sprites.SetRotation((uid, sprite), lean.BaseRotation);
        }
        lean.Tilt = 0;
        lean.Smoothed = Vector2.Zero;
        lean.Body = null;
        lean.Strength = 0;
    }

    private void RestoreMotion()
    {
        _releasedAt = null;
        Restore(_self);
        Restore(_partner);
        Restore(_furniture);
    }
}
