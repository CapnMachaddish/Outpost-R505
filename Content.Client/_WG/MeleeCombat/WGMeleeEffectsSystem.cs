using System.Numerics;
using Content.Client._WG.PixelShift;
using Content.Shared._WG.Gags;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Camera;
using Content.Shared.Weapons.Melee;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.MeleeCombat;

/// <summary>One melee effect being drawn: where it happened, which way, and since when.</summary>
public sealed class WGMeleeEffectInstance
{
    public WGMeleeEffect Effect;
    public MapId Map;

    /// <summary>Where the blow met the guard, or where the dodge or swing began.</summary>
    public Vector2 Origin;

    /// <summary>For light strikes, the point of impact (target position or forward reach).</summary>
    public Vector2 TargetPos;

    /// <summary>For sparks, from the defender toward the attacker; for a dodge or a swing, its heading.</summary>
    public Vector2 Direction;

    /// <summary>Real time it began; effects run on real time, so a predicted one starts with the frame it shows in.</summary>
    public TimeSpan Start;
    public float Duration;

    /// <summary>The dodger, for its afterimage, or the swinger.</summary>
    public EntityUid Subject;

    public EntityUid? Weapon;

    /// <summary>Varies sparks and shards between effects.</summary>
    public int Seed;

    /// <summary>A dodger's recent positions, oldest first.</summary>
    public readonly List<Vector2> Trail = new();
}

/// <summary>A slash's echo being drawn: the weapon's crescent replaying the swing a beat behind it.</summary>
public sealed class WGMeleeEchoInstance
{
    /// <summary>The swinger, whom the echo follows while it lasts.</summary>
    public EntityUid Subject;
    public MapId Map;

    /// <summary>Where the swinger stood, for when it is gone.</summary>
    public Vector2 Origin;

    /// <summary>The swing's heading.</summary>
    public Vector2 Direction;

    /// <summary>Real time the frames start, after the swing's own arc.</summary>
    public TimeSpan Start;
    public float Duration;

    /// <summary>Drawn sweeping right to left, for a weapon that swings left.</summary>
    public bool Mirrored;

    public Color Color;
    public SpriteSpecifier.Rsi Sprite = default!;
}

/// <summary>A brief client-local glint fired at a fighter's front when a heavy windup commits.</summary>
public sealed class WGMeleeCommitGlint
{
    public EntityUid Subject;
    public MapId Map;
    public Vector2 Origin;
    public TimeSpan Start;
    public float Duration;
}

/// <summary>A short directional sprite recoil jolt on a fighter that was parried, deflected, clashed or broken.</summary>
internal struct WGMeleeRecoilJolt
{
    public Vector2 WorldDirection;
    public float Strength;
    public TimeSpan Start;
    public float Duration;
}

/// <summary>
/// Collects melee effects for the overlays, drives diegetic body language (windup coil-back, guard brace and impact
/// recoil jolts) and kicks the local player's camera on heavy contacts.
/// </summary>
public sealed partial class WGMeleeEffectsSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedCameraRecoilSystem _cameraRecoil = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    /// <summary>Distance from the defender's centre to where a blow meets the guard, in tiles.</summary>
    private const float ContactReach = 0.35f;

    /// <summary>Seconds between afterimages along a dodge.</summary>
    private const float TrailInterval = 0.04f;

    /// <summary>Upstream lunge animation key; body offsets yield while a lunge plays.</summary>
    private const string MeleeLungeKey = "melee-lunge";

    private const float Pixel = 1f / 32f;

    private readonly List<WGMeleeEffectInstance> _active = new();
    private readonly List<WGMeleeCommitGlint> _commitGlints = new();
    private readonly List<WGMeleeEchoInstance> _echoes = new();
    private readonly Dictionary<EntityUid, TimeSpan> _cuedWindups = new();
    private readonly Dictionary<EntityUid, WGMeleeRecoilJolt> _recoils = new();
    private readonly Dictionary<EntityUid, Vector2> _appliedOffsets = new();
    private readonly List<EntityUid> _stale = new();

    private float _trailAccumulator;
    private int _seed;

    public IReadOnlyList<WGMeleeEffectInstance> Active => _active;
    public IReadOnlyList<WGMeleeCommitGlint> CommitGlints => _commitGlints;
    public IReadOnlyList<WGMeleeEchoInstance> Echoes => _echoes;

    public override void Initialize()
    {
        base.Initialize();

        // Pixel shift only takes itself back off a sprite nothing else has moved, so the brace goes on before it.
        UpdatesAfter.Add(typeof(WGPixelShiftRestoreSystem));
        UpdatesBefore.Add(typeof(WGPixelShiftVisualsSystem));

        // From the server for others' effects, raised locally for the ones this client predicts.
        SubscribeAllEvent<WGMeleeEffectEvent>(OnEffect);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var (uid, applied) in _appliedOffsets)
        {
            if (TryComp<SpriteComponent>(uid, out var sprite))
                _sprite.SetOffset((uid, sprite), sprite.Offset - applied);
        }

        _appliedOffsets.Clear();
        _recoils.Clear();
        _cuedWindups.Clear();
        _commitGlints.Clear();
        _echoes.Clear();
        _active.Clear();
    }

    private void OnEffect(WGMeleeEffectEvent ev)
    {
        if (!TryGetEntity(ev.Subject, out var subject) || !TryComp<TransformComponent>(subject, out var xform))
            return;

        var position = _transform.GetWorldPosition(xform);
        var instance = new WGMeleeEffectInstance
        {
            Effect = ev.Effect,
            Map = xform.MapID,
            Origin = position,
            Direction = ev.Direction,
            Start = _timing.RealTime,
            Duration = DurationOf(ev.Effect),
            Subject = subject.Value,
            Weapon = GetEntity(ev.Weapon),
            Seed = ++_seed,
        };

        EntityUid? otherEnt = null;
        var isLightStrike = ev.Effect is WGMeleeEffect.LightStrike or WGMeleeEffect.RiposteStrike;
        var defaultDir = ev.Direction.LengthSquared() > 1e-4f ? Vector2.Normalize(ev.Direction) : Vector2.UnitX;
        instance.TargetPos = position + defaultDir * 0.8f;

        // Sparks fly where the blow met the guard, between the two bodies.
        if (TryGetEntity(ev.Other, out var other) && TryComp<TransformComponent>(other, out var otherXform) &&
            otherXform.MapID == xform.MapID)
        {
            otherEnt = other;
            var otherPos = _transform.GetWorldPosition(otherXform);
            var toward = otherPos - position;
            if (isLightStrike)
            {
                instance.TargetPos = otherPos;
                if (toward.LengthSquared() > 1e-4f)
                    instance.Direction = Vector2.Normalize(toward);
            }
            else if (toward.LengthSquared() > 1e-4f && ev.Effect != WGMeleeEffect.GuardBroken &&
                     ev.Effect != WGMeleeEffect.FeintCaught)
            {
                instance.Direction = Vector2.Normalize(toward);
                instance.Origin = position + instance.Direction * ContactReach;
            }
        }

        if (ev.Effect == WGMeleeEffect.Dodged)
            instance.Trail.Add(position);

        _active.Add(instance);
        AddEcho(instance);
        ApplyImpactFeedback(ev.Effect, subject.Value, otherEnt, instance.Direction);
    }

    /// <summary>Queues the echo of a slash, for a weapon that has one.</summary>
    private void AddEcho(WGMeleeEffectInstance strike)
    {
        var heavy = strike.Effect == WGMeleeEffect.HeavyReleased;
        if (strike.Effect is not (WGMeleeEffect.LightStrike or WGMeleeEffect.RiposteStrike) && !heavy
            || strike.Weapon is not { } weapon
            || !TryComp<WGMeleeEchoComponent>(weapon, out var echo)
            || heavy && !echo.Heavy
            || _combat.CurrentMode(strike.Subject, weapon).Mark is WGMeleeModeMark.Stab or WGMeleeModeMark.Strike)
        {
            return;
        }

        _echoes.Add(new WGMeleeEchoInstance
        {
            Subject = strike.Subject,
            Map = strike.Map,
            Origin = strike.Origin,
            Direction = strike.Direction,
            Start = strike.Start + TimeSpan.FromSeconds(echo.Delay),
            Duration = echo.Duration,
            Mirrored = TryComp<MeleeWeaponComponent>(weapon, out var melee) && melee.SwingLeft,
            Color = TryComp<WGGagsComponent>(weapon, out var gags) && gags.Colors.Count > 0 ? gags.Colors[0] : Color.White,
            Sprite = echo.Sprite,
        });
    }

    private void ApplyImpactFeedback(WGMeleeEffect effect, EntityUid subject, EntityUid? other, Vector2 direction)
    {
        var dir = direction.LengthSquared() > 1e-4f ? Vector2.Normalize(direction) : Vector2.UnitX;
        var local = _player.LocalEntity;
        // The local player when it's one of the two bodies in the blow, and the way the blow throws it.
        var involved = local == subject || other != null && local == other ? local : null;
        var away = local == subject ? -dir : dir;

        switch (effect)
        {
            case WGMeleeEffect.Guarded:
                AddRecoil(subject, -dir, 1.5f * Pixel, 0.1f);
                if (local == subject)
                    _cameraRecoil.KickCamera(subject, -dir * 0.08f);
                break;

            case WGMeleeEffect.Parried:
                if (other != null)
                    AddRecoil(other.Value, dir, 4f * Pixel, 0.18f);
                AddRecoil(subject, -dir, 1.5f * Pixel, 0.1f);
                if (involved != null)
                    _cameraRecoil.KickCamera(involved.Value, away * 0.18f);
                break;

            case WGMeleeEffect.Deflected:
                if (other != null)
                    AddRecoil(other.Value, dir, 3.5f * Pixel, 0.16f);
                AddRecoil(subject, -dir, 2f * Pixel, 0.12f);
                if (involved != null)
                    _cameraRecoil.KickCamera(involved.Value, away * 0.16f);
                break;

            case WGMeleeEffect.Clashed:
                AddRecoil(subject, -dir, 4f * Pixel, 0.2f);
                if (other != null)
                    AddRecoil(other.Value, dir, 4f * Pixel, 0.2f);
                if (involved != null)
                    _cameraRecoil.KickCamera(involved.Value, away * 0.24f);
                break;

            case WGMeleeEffect.GuardBroken:
                AddRecoil(subject, -dir, 4.5f * Pixel, 0.22f);
                if (involved != null)
                    _cameraRecoil.KickCamera(involved.Value, -dir * 0.22f);
                break;

            case WGMeleeEffect.FeintCaught:
                AddRecoil(subject, -dir, 2.5f * Pixel, 0.14f);
                if (local == subject)
                    _cameraRecoil.KickCamera(subject, -dir * 0.1f);
                break;

            case WGMeleeEffect.HeavyReleased:
                if (local == subject)
                    _cameraRecoil.KickCamera(subject, dir * 0.1f);
                break;

            case WGMeleeEffect.LightStrike:
                if (other != null)
                    AddRecoil(other.Value, dir, 1.5f * Pixel, 0.09f);
                break;

            case WGMeleeEffect.RiposteStrike:
                if (other != null)
                    AddRecoil(other.Value, dir, 3f * Pixel, 0.14f);
                if (local == subject)
                    _cameraRecoil.KickCamera(subject, dir * 0.14f);
                break;
        }
    }

    private void AddRecoil(EntityUid uid, Vector2 worldDir, float strength, float duration)
    {
        _recoils[uid] = new WGMeleeRecoilJolt
        {
            WorldDirection = worldDir,
            Strength = strength,
            Start = _timing.RealTime,
            Duration = duration,
        };
    }

    private static float DurationOf(WGMeleeEffect effect)
    {
        return effect switch
        {
            WGMeleeEffect.Guarded => 0.2f,
            WGMeleeEffect.Parried => 0.35f,
            WGMeleeEffect.Deflected => 0.35f,
            WGMeleeEffect.Clashed => 0.45f,
            WGMeleeEffect.GuardBroken => 0.5f,
            WGMeleeEffect.Dodged => 0.4f,
            WGMeleeEffect.HeavyReleased => 0.25f,
            WGMeleeEffect.LightStrike => 0.16f,
            WGMeleeEffect.RiposteStrike => 0.22f,
            WGMeleeEffect.Feinted => 0.24f,
            WGMeleeEffect.FeintCaught => 0.36f,
            _ => 0.3f,
        };
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.RealTime;
        _active.RemoveAll(e => (now - e.Start).TotalSeconds > e.Duration || !Exists(e.Subject));
        _commitGlints.RemoveAll(g => (now - g.Start).TotalSeconds > g.Duration || !Exists(g.Subject));
        _echoes.RemoveAll(e => (now - e.Start).TotalSeconds > e.Duration);

        UpdateDodgeTrails(frameTime, now);
        UpdateCommitGlints(now);
        UpdateBodyLanguage(now);
    }

    private void UpdateDodgeTrails(float frameTime, TimeSpan now)
    {
        _trailAccumulator += frameTime;
        if (_trailAccumulator < TrailInterval)
            return;

        _trailAccumulator = 0f;
        foreach (var effect in _active)
        {
            // The afterimages follow the dash while it lasts, then fade where they were left.
            if (effect.Effect != WGMeleeEffect.Dodged || (now - effect.Start).TotalSeconds > effect.Duration * 0.6f)
                continue;

            effect.Trail.Add(_transform.GetWorldPosition(effect.Subject));
        }
    }

    /// <summary>Spawns a weapon-front glint the frame a visible fighter's windup crosses its commit point.</summary>
    private void UpdateCommitGlints(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGMeleeCombatantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var combatant, out var xform))
        {
            if (combatant.WindupWeapon is not { } weapon)
            {
                _cuedWindups.Remove(uid);
                continue;
            }

            if (!_combat.Committed(uid, combatant, weapon))
                continue;

            if (_cuedWindups.TryGetValue(uid, out var cuedStart) && cuedStart == combatant.WindupStart)
                continue;

            _cuedWindups[uid] = combatant.WindupStart;
            var (pos, rot) = _transform.GetWorldPositionRotation(xform);
            _commitGlints.Add(new WGMeleeCommitGlint
            {
                Subject = uid,
                Map = xform.MapID,
                Origin = pos + rot.ToWorldVec() * 0.42f,
                Start = now,
                Duration = 0.24f,
            });
        }

        _stale.Clear();
        foreach (var uid in _cuedWindups.Keys)
        {
            if (!Exists(uid))
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
            _cuedWindups.Remove(uid);
    }

    /// <summary>
    /// Applies additive sprite offsets for windup coil-back, guard brace and impact recoils, cleanly restoring each
    /// fighter's baseline offset when neutral or when a lunge animation runs.
    /// </summary>
    private void UpdateBodyLanguage(TimeSpan now)
    {
        var timeSec = (float) (now.TotalSeconds % 600d);

        // Expire finished recoils first.
        _stale.Clear();
        foreach (var (uid, recoil) in _recoils)
        {
            if (!Exists(uid) || (now - recoil.Start).TotalSeconds >= recoil.Duration)
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
            _recoils.Remove(uid);

        var combatants = EntityQueryEnumerator<WGMeleeCombatantComponent, SpriteComponent, TransformComponent>();
        while (combatants.MoveNext(out var uid, out var combatant, out var sprite, out var xform))
        {
            var desiredWorld = Vector2.Zero;

            if (!_animation.HasRunningAnimation(uid, MeleeLungeKey))
            {
                var (_, rot) = _transform.GetWorldPositionRotation(xform);
                var facing = rot.ToWorldVec();
                var side = new Vector2(-facing.Y, facing.X);

                if (combatant.WindupWeapon is { } weapon)
                {
                    var share = _combat.WindupShare(combatant);
                    // Ease-out pull-back up to 3 sprite pixels opposite the facing direction.
                    var coil = 1f - (1f - share) * (1f - share);
                    desiredWorld -= facing * (3f * Pixel * coil);

                    if (_combat.Committed(uid, combatant, weapon))
                    {
                        // Subtle high-frequency tension tremor once committed.
                        var tremor = MathF.Sin(timeSec * 55f) * 0.55f * Pixel;
                        desiredWorld += side * tremor;
                    }
                }
                else if (combatant.Guarding)
                {
                    // Tight forward defensive brace.
                    desiredWorld += facing * (1.5f * Pixel);
                }

                if (_recoils.TryGetValue(uid, out var recoil))
                {
                    var rt = Math.Clamp((float) (now - recoil.Start).TotalSeconds / recoil.Duration, 0f, 1f);
                    // Sharp initial knockback that springs smoothly back to zero.
                    var decay = (1f - rt) * (1f - rt);
                    desiredWorld += recoil.WorldDirection * (recoil.Strength * decay);
                }
            }

            var desiredLocal = desiredWorld.LengthSquared() > 1e-8f && xform.ParentUid.IsValid()
                ? (-_transform.GetWorldRotation(xform.ParentUid)).RotateVec(desiredWorld)
                : desiredWorld;

            _appliedOffsets.TryGetValue(uid, out var previous);
            if ((desiredLocal - previous).LengthSquared() <= 1e-8f)
                continue;

            _sprite.SetOffset((uid, sprite), sprite.Offset - previous + desiredLocal);
            if (desiredLocal.LengthSquared() <= 1e-8f)
                _appliedOffsets.Remove(uid);
            else
                _appliedOffsets[uid] = desiredLocal;
        }

        // Clean up any entities that lost their components or left PVS.
        _stale.Clear();
        foreach (var (uid, applied) in _appliedOffsets)
        {
            if (Exists(uid) && HasComp<WGMeleeCombatantComponent>(uid))
                continue;

            if (TryComp<SpriteComponent>(uid, out var sprite))
                _sprite.SetOffset((uid, sprite), sprite.Offset - applied);
            _stale.Add(uid);
        }

        foreach (var uid in _stale)
            _appliedOffsets.Remove(uid);
    }
}
