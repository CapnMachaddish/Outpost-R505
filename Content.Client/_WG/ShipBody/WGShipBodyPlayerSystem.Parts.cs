using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Client.Light.Components;
using Content.Client.Shuttles;
using Content.Shared._WG.ShipBody;
using Content.Shared.Doors.Components;
using Content.Shared.Light;
using Content.Shared.Light.Components;
using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.ShipBody;

/// <summary>
/// Writes to lamps, glows, door leaves and plumes, and gives each back as it was. The server's word on a lamp can come in the middle of a
/// gesture and overwrites it, so what was last written is kept: when a lamp shows anything else, that is its new true look. Whether a lamp is on
/// is never written, so one that is off, broken or without power stays dark.
/// </summary>
public sealed partial class WGShipBodyPlayerSystem
{
    private static readonly EntProtoId GlowId = "WGShipBodyGlow";

    /// <summary>The most a lamp's level changes in a second, and for a player who wants slow fades.</summary>
    private const float Quick = 8f;
    private const float Gentle = 0.5f;

    /// <summary>How far a door leaf moves, in tiles: two pixels.</summary>
    private const float LeafMove = 2f / 32f;
    private const float ShiverSpeed = 12f;

    private const float GlowEnergy = 5f;

    private readonly Dictionary<EntityUid, WGShipWant> _lampsUnder = new();
    private readonly Dictionary<EntityUid, WGShipWant> _lampsOver = new();
    private readonly Dictionary<EntityUid, WGShipWant> _glowWants = new();
    private readonly Dictionary<EntityUid, Vector2> _leafWants = new();
    private readonly Dictionary<EntityUid, float> _plumeWants = new();

    private readonly Dictionary<EntityUid, HeldLamp> _lamps = new();
    private readonly Dictionary<EntityUid, HeldGlow> _glows = new();
    private readonly Dictionary<EntityUid, HeldLeaf> _leaves = new();
    private readonly HashSet<EntityUid> _plumes = new();
    private readonly List<EntityUid> _done = new();

    /// <summary>Which kind of part is looked for next, and when the next look begins.</summary>
    private int _looking;
    private double _nextLook;

    /// <summary>Whether what is wanted now lies under the gestures: breath and moods.</summary>
    private bool _under;

    /// <summary>Lamps this client is changing. Tests read it.</summary>
    public int HeldLamps => _lamps.Count;

    private sealed class HeldLamp
    {
        public float TrueEnergy;
        public Color TrueColor;
        public float WroteEnergy;
        public Color WroteColor;

        /// <summary>The colour of the lamp's own glow picture, or null when it has none.</summary>
        public Color? Picture;
        public readonly WGFlashGuard Guard = WGFlashGuard.ForLamp();
    }

    private sealed class HeldGlow
    {
        public EntityUid Light;
        public Color Color;
        public readonly WGFlashGuard Guard = WGFlashGuard.ForGlow();
    }

    private sealed class HeldLeaf
    {
        public Vector2 True;
        public Vector2 Wrote;
    }

    private void BeginFrame()
    {
        _lampsUnder.Clear();
        _lampsOver.Clear();
        _glowWants.Clear();
        _leafWants.Clear();
        _plumeWants.Clear();
    }

    /// <summary>Asks a level of a lamp. Breath and mood add up; of gestures the newest wins, over both.</summary>
    private void WantLamp(EntityUid uid, WGShipWant want)
    {
        if (!_under)
        {
            _lampsOver[uid] = want;
            return;
        }

        if (_lampsUnder.TryGetValue(uid, out var below))
        {
            want.Level *= below.Level;
            if (want.Lean <= 0f)
            {
                want.Lean = below.Lean;
                want.Color = below.Color;
            }
        }

        _lampsUnder[uid] = want;
    }

    private void WantGlow(EntityUid uid, WGShipWant want)
    {
        if (want.Level > 0f)
            _glowWants[uid] = want;
    }

    private void WantLeaf(EntityUid uid, float level, bool shiver)
    {
        // Two pixels up, or from side to side. It never looks as if it opened.
        var move = shiver
            ? new Vector2(MathF.Sin((float) (_clock % 1.0) * ShiverSpeed * MathF.Tau) >= 0f ? level : -level, 0f)
            : new Vector2(0f, level);
        _leafWants[uid] = move * LeafMove;
    }

    private void WantPlume(EntityUid uid, float level) => _plumeWants[uid] = level;

    /// <summary>Writes what this frame wants, and lets go of every part nothing wants any more.</summary>
    private void EndFrame(float frameTime)
    {
        var now = _clock;
        WriteLamps(now, frameTime);
        WriteGlows(now, frameTime);
        WriteLeaves();
        WritePlumes();
    }

    private void WriteLamps(double now, float frameTime)
    {
        foreach (var uid in _lampsUnder.Keys)
        {
            Hold(uid);
        }

        foreach (var uid in _lampsOver.Keys)
        {
            Hold(uid);
        }

        _done.Clear();
        foreach (var (uid, held) in _lamps)
        {
            if (!InView(uid) || !TryComp<PointLightComponent>(uid, out var light))
            {
                _done.Add(uid);
                continue;
            }

            Listen(held, light);
            var level = 1f;
            var color = held.TrueColor;
            var lean = 0f;
            var slow = Calm;
            var wanted = false;
            if (_lampsUnder.TryGetValue(uid, out var under))
            {
                (level, color, lean) = (under.Level, under.Color, under.Lean);
                slow |= under.Slow;
                wanted = true;
            }

            if (_lampsOver.TryGetValue(uid, out var over))
            {
                level *= over.Level;
                slow |= over.Slow;
                wanted = true;
                if (over.Lean > 0f)
                    (color, lean) = (over.Color, over.Lean);
            }

            level = held.Guard.Step(level, now, (slow ? Gentle : Quick) * frameTime);
            if (!wanted && MathF.Abs(level - 1f) < 0.001f && held.Guard.Settled(now))
            {
                _done.Add(uid);
                continue;
            }

            Write(uid, light, held, held.TrueEnergy * level, lean > 0f ? Color.InterpolateBetween(held.TrueColor, color * held.TrueColor, lean) : held.TrueColor, level);
        }

        foreach (var uid in _done)
        {
            LetGo(uid);
        }
    }

    private void Hold(EntityUid uid)
    {
        if (_lamps.ContainsKey(uid) || !TryComp<PointLightComponent>(uid, out var light))
            return;

        _lamps[uid] = new HeldLamp
        {
            TrueEnergy = light.Energy,
            TrueColor = light.Color,
            WroteEnergy = light.Energy,
            WroteColor = light.Color,
            Picture = TryGetPicture(uid, out var layer) ? layer.Color : null,
        };
    }

    /// <summary>Takes whatever a lamp shows that wasn't written here for its new true look.</summary>
    private static void Listen(HeldLamp held, PointLightComponent light)
    {
        if (light.Energy != held.WroteEnergy)
            held.TrueEnergy = light.Energy;

        if (light.Color == held.WroteColor)
            return;

        held.TrueColor = light.Color;
        if (held.Picture != null)
            held.Picture = light.Color;
    }

    /// <summary>Sets a lamp as an animation does. The light system would mark it changed and have it reset every tick.</summary>
    private void Write(EntityUid uid, PointLightComponent light, HeldLamp held, float energy, Color color, float level)
    {
        if (light.Energy != energy)
            AnimationHelper.SetAnimatableProperty(light, nameof(PointLightComponent.Energy), energy);

        if (light.Color != color)
            AnimationHelper.SetAnimatableProperty(light, nameof(PointLightComponent.Color), color);

        held.WroteEnergy = energy;
        held.WroteColor = color;
        if (held.Picture is { } picture && TryGetPicture(uid, out var layer))
            _sprite.LayerSetColor(layer, picture.WithAlpha(picture.A * MathF.Min(1f, level)));
    }

    /// <summary>Gives a lamp its true look back.</summary>
    private void LetGo(EntityUid uid)
    {
        if (!_lamps.Remove(uid, out var held) || TerminatingOrDeleted(uid) || !TryComp<PointLightComponent>(uid, out var light))
            return;

        Listen(held, light);
        Write(uid, light, held, held.TrueEnergy, held.TrueColor, 1f);
    }

    private bool TryGetPicture(EntityUid uid, [NotNullWhen(true)] out SpriteComponent.Layer? layer)
    {
        layer = null;
        return TryComp<SpriteComponent>(uid, out var sprite) && _sprite.TryGetLayer((uid, sprite), PoweredLightLayers.Glow, out layer, false);
    }

    private void WriteGlows(double now, float frameTime)
    {
        foreach (var (uid, want) in _glowWants)
        {
            if (_glows.ContainsKey(uid) || !InView(uid))
                continue;

            var light = SpawnAttachedTo(GlowId, new EntityCoordinates(uid, Vector2.Zero));
            _glows[uid] = new HeldGlow { Light = light, Color = want.Color };
        }

        _done.Clear();
        foreach (var (uid, held) in _glows)
        {
            if (!InView(uid) || !TryComp<PointLightComponent>(held.Light, out var light))
            {
                _done.Add(uid);
                continue;
            }

            var slow = Calm;
            var level = 0f;
            if (_glowWants.TryGetValue(uid, out var want))
            {
                level = want.Level;
                held.Color = want.Color;
                slow |= want.Slow;
            }

            var shown = held.Guard.Step(level, now, (slow ? Gentle : Quick) * frameTime);
            if (level <= 0f && shown < 0.001f && held.Guard.Settled(now))
            {
                _done.Add(uid);
                continue;
            }

            AnimationHelper.SetAnimatableProperty(light, nameof(PointLightComponent.Energy), shown * GlowEnergy);
            AnimationHelper.SetAnimatableProperty(light, nameof(PointLightComponent.Color), held.Color);
        }

        foreach (var uid in _done)
        {
            if (_glows.Remove(uid, out var held) && !TerminatingOrDeleted(held.Light))
                Del(held.Light);
        }
    }

    private void WriteLeaves()
    {
        foreach (var (uid, move) in _leafWants)
        {
            // A door that is open or on its way is left alone, so nobody runs into one that only looked open.
            if (!TryComp<DoorComponent>(uid, out var door) || door.State != DoorState.Closed || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            if (!_leaves.TryGetValue(uid, out var held))
                _leaves[uid] = held = new HeldLeaf { True = sprite.Offset, Wrote = sprite.Offset };

            if (sprite.Offset != held.Wrote)
                held.True = sprite.Offset;

            _sprite.SetOffset((uid, sprite), held.True + move);
            held.Wrote = sprite.Offset;
        }

        _done.Clear();
        foreach (var uid in _leaves.Keys)
        {
            if (!_leafWants.ContainsKey(uid) || !TryComp<DoorComponent>(uid, out var door) || door.State != DoorState.Closed)
                _done.Add(uid);
        }

        foreach (var uid in _done)
        {
            LetGoLeaf(uid);
        }
    }

    private void LetGoLeaf(EntityUid uid)
    {
        if (_leaves.Remove(uid, out var held) && !TerminatingOrDeleted(uid) && TryComp<SpriteComponent>(uid, out var sprite)
            && sprite.Offset == held.Wrote)
            _sprite.SetOffset((uid, sprite), held.True);
    }

    private void WritePlumes()
    {
        foreach (var (uid, level) in _plumeWants)
        {
            if (!TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            _plumes.Add(uid);
            DrawPlume((uid, sprite), level > 0f, level > 0f);
        }

        _done.Clear();
        foreach (var uid in _plumes)
        {
            if (!_plumeWants.ContainsKey(uid))
                _done.Add(uid);
        }

        foreach (var uid in _done)
        {
            LetGoPlume(uid);
        }
    }

    /// <summary>Draws a thruster as the server last said it is, as ThrusterSystem does.</summary>
    private void LetGoPlume(EntityUid uid)
    {
        _plumes.Remove(uid);
        if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var on = _appearance.TryGetData<bool>(uid, ThrusterVisualState.State, out var state) && state;
        var thrusting = on && _appearance.TryGetData<bool>(uid, ThrusterVisualState.Thrusting, out var thrust) && thrust;
        DrawPlume((uid, sprite), on, thrusting);
    }

    private void DrawPlume(Entity<SpriteComponent?> thruster, bool on, bool thrusting)
    {
        Show(ThrusterVisualLayers.ThrustOn, on);
        Show(ThrusterVisualLayers.Thrusting, thrusting);
        Show(ThrusterVisualLayers.ThrustingUnshaded, thrusting);

        void Show(ThrusterVisualLayers layer, bool visible)
        {
            if (_sprite.LayerExists(thruster, layer))
                _sprite.LayerSetVisible(thruster, layer, visible);
        }
    }

    private void ReleaseAll()
    {
        foreach (var uid in _lamps.Keys.ToList())
        {
            LetGo(uid);
        }

        foreach (var held in _glows.Values)
        {
            if (!TerminatingOrDeleted(held.Light))
                Del(held.Light);
        }

        _glows.Clear();
        foreach (var uid in _leaves.Keys.ToList())
        {
            LetGoLeaf(uid);
        }

        foreach (var uid in _plumes.ToList())
        {
            LetGoPlume(uid);
        }
    }

    /// <summary>The lamps, doors and thrusters of a ship, as last looked for. A ship asked for the first time is looked at next.</summary>
    private ShipParts Parts(EntityUid ship)
    {
        if (!_parts.TryGetValue(ship, out var parts))
        {
            _parts[ship] = parts = new ShipParts();
            _nextLook = _clock;
        }

        parts.Unasked = 0f;
        return parts;
    }

    /// <summary>
    /// Goes through the lamps, doors and thrusters this client knows once a second for all ships together, one kind a frame, and sorts them by
    /// the ship they are on.
    /// </summary>
    private void LookForParts()
    {
        switch (_looking)
        {
            case 0:
                if (_parts.Count == 0 || _clock < _nextLook)
                    return;

                _nextLook = _clock + PartsAge;
                Sort<PoweredLightComponent>(parts => parts.Lamps, WGGestureScore.MostLamps);
                break;
            case 1:
                Sort<DoorComponent>(parts => parts.Doors, WGGestureScore.MostDoors);
                break;
            default:
                Sort<ThrusterComponent>(parts => parts.Thrusters, WGGestureScore.MostDoors);
                break;
        }

        _looking = (_looking + 1) % 3;
    }

    private void Sort<T>(Func<ShipParts, List<WGShipPart>> kind, int most) where T : IComponent
    {
        foreach (var parts in _parts.Values)
        {
            kind(parts).Clear();
        }

        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            // A lamp with a light of its own that moves is left alone.
            if (xform.GridUid is { } ship && _parts.TryGetValue(ship, out var parts) && !HasComp<LightBehaviourComponent>(uid))
                kind(parts).Add(new WGShipPart(uid, Place(uid, ship)));
        }

        foreach (var (ship, parts) in _parts)
        {
            if (!TerminatingOrDeleted(ship))
                Keep(kind(parts), Vector2.Transform(_eye.CurrentEye.Position.Position, _transform.GetInvWorldMatrix(ship)), most);
        }
    }

    /// <summary>Sorts parts by how near they are to the view and drops those past a limit.</summary>
    private static void Keep(List<WGShipPart> parts, Vector2 view, int most)
    {
        parts.Sort((a, b) => Vector2.DistanceSquared(a.Position, view).CompareTo(Vector2.DistanceSquared(b.Position, view)));
        if (parts.Count > most)
            parts.RemoveRange(most, parts.Count - most);
    }
}
