using Content.Server._WG.Performance;
using Robust.Server.GameObjects;
using Content.Shared.GameTicking;
using System.Linq;
using System.Numerics;
using Content.Shared.NPC.Components;
using Content.Shared._WG.Explosion;
using Content.Shared._WG.Performance;
using Content.Shared._WG.Numob;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.Standing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

public sealed partial class MobSensesSystem
{
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private OccluderSystem _occluder = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WGLightIndexSystem _lightIndex = default!;

    private const float StillSpeed = 0.2f;
    private const float GunshotSound = 1.4f;
    private const float MeleeSound = 1f;
    private const int MaxWalls = 3;
    private const float MeleeNoiseRange = 2f;
    private const float LightHeight = 1f;
    private const float QuietSound = 0.5f;
    private const float FootstepSound = 0.6f;
    private const float BlastSound = 2f;
    private TimeSpan _nextSoundSweep;
    private TimeSpan _nextLitSweep;
    private const int SweepAt = 256;
    private const float OpenerRange = 1.5f;
    private const float HeardAwarenessCap = 0.99f;
    private const float ConeEdgeSight = 0.3f;
    private static readonly TimeSpan LitMemory = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SoundGap = TimeSpan.FromSeconds(0.75);

    private readonly HashSet<EntityUid> _noticed = new();
    private readonly List<Entity<PointLightComponent>> _lights = new();
    private readonly List<EntityUid> _fading = new();
    private readonly HashSet<Entity<MobSensesComponent>> _hearers = new();
    private readonly HashSet<Entity<MobSensesComponent>> _watchers = new();
    private readonly Dictionary<EntityUid, (float Level, TimeSpan Until, bool Capped)> _lit = new();
    private readonly Dictionary<EntityUid, TimeSpan> _flashed = new();
    private readonly Dictionary<EntityUid, (EntityUid? Light, TimeSpan Until)> _carried = new();
    private readonly HashSet<Entity<NpcFactionMemberComponent>> _carriers = new();

    /// <summary>How long a shot is kept for muzzle reveals, longer than any mob's reveal time.</summary>
    private static readonly TimeSpan ShotMemory = TimeSpan.FromSeconds(10);
    private readonly Dictionary<EntityUid, TimeSpan> _soundAt = new();
    private readonly HashSet<Entity<MobStateComponent>> _openers = new();
    private readonly List<RayCastResults> _wallHits = new();

    private void InitializePerception()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<MobFootstepEvent>(OnFootstep);
        SubscribeLocalEvent<ExplosionShockwaveEvent>(OnBlast);
        SubscribeLocalEvent<GunComponent, BoltStateChangedEvent>(OnBolt);
        SubscribeLocalEvent<GunComponent, EntInsertedIntoContainerMessage>(OnGunLoaded);
        SubscribeLocalEvent<GunComponent, OnEmptyGunShotEvent>(OnGunEmpty);
        // Hover warnings already subscribe on DoorComponent. Use the door's position for the sound.
        SubscribeLocalEvent<TransformComponent, DoorStateChangedEvent>(OnDoor);
    }

    private void OnFootstep(ref MobFootstepEvent args)
    {
        if (_ai.Tracing)
            _ai.TraceEntity(args.Uid, "footstep", "sprint");
        Sound(args.Uid, args.Uid, FootstepSound);
    }

    private void OnBlast(ref ExplosionShockwaveEvent args)
    {
        if (_ai.Running)
            Hear(args.Epicenter, args.Cause ?? EntityUid.Invalid, BlastSound, true);
    }

    private void OnBolt(EntityUid uid, GunComponent gun, BoltStateChangedEvent args)
    {
        Sound(uid, args.User.IsValid() ? args.User : uid, QuietSound);
    }

    private void OnGunLoaded(EntityUid uid, GunComponent gun, EntInsertedIntoContainerMessage args)
    {
        if (_ai.Running && Transform(uid).ParentUid is { Valid: true } holder && HasComp<MobStateComponent>(holder))
        {
            Sound(uid, holder, QuietSound);
            Watched(holder, MobBarkKind.TargetReloading);
        }
    }

    private void OnGunEmpty(EntityUid uid, GunComponent gun, ref OnEmptyGunShotEvent args)
    {
        if (_ai.Running && Transform(uid).ParentUid is { Valid: true } holder && HasComp<MobStateComponent>(holder))
            Watched(holder, MobBarkKind.TargetDry);
    }

    /// <summary>Has one mob that fights the entity and sees it bark about what it just did.</summary>
    private void Watched(EntityUid subject, MobBarkKind kind)
    {
        var reach = LongestHearing();
        if (reach <= 0f)
            return;

        _watchers.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(subject), reach, _watchers,
            LookupFlags.Uncontained);
        foreach (var (watcher, senses) in _watchers)
        {
            if (senses.Hostile == subject && senses.HostileVisible && _bark.TryBark(watcher, kind, target: subject))
                return;
        }
    }

    private void OnDoor(EntityUid uid, TransformComponent xform, DoorStateChangedEvent args)
    {
        if (args.State == DoorState.Opening && _ai.Running)
            Sound(uid, Opener(uid, xform), QuietSound);
    }

    /// <summary>The living mob nearest the door, taken to have opened it, else the door itself.</summary>
    private EntityUid Opener(EntityUid door, TransformComponent xform)
    {
        var at = _transform.GetMapCoordinates(door, xform);
        var opener = door;
        var nearest = OpenerRange;
        _openers.Clear();
        _lookup.GetEntitiesInRange(at, OpenerRange, _openers);
        foreach (var mob in _openers)
        {
            var distance = (_transform.GetMapCoordinates(mob).Position - at.Position).Length();
            if (distance > nearest || !_mobState.IsAlive(mob.Owner, mob.Comp))
                continue;

            nearest = distance;
            opener = mob.Owner;
        }

        return opener;
    }

    /// <summary>Makes a sound at an entity, at most one per source every 0.75 seconds.</summary>
    private void Sound(EntityUid at, EntityUid source, float loudness, bool loud = false)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        if (_soundAt.TryGetValue(source, out var next) && now < next)
            return;

        if (_soundAt.Count >= SweepAt && now >= _nextSoundSweep)
        {
            _nextSoundSweep = now + SoundGap;
            SweepSounds(now);
        }

        _soundAt[source] = now + SoundGap;
        Hear(_transform.GetMapCoordinates(at), source, loudness, loud);
    }

    /// <summary>Drops sources whose gap is over, so the throttle never lapses for the ones still inside it.</summary>
    private void SweepSounds(TimeSpan now)
    {
        foreach (var (source, until) in _soundAt)
        {
            if (now >= until)
                _soundAt.Remove(source);
        }
    }

    /// <summary>Drops light reads whose second is over, so the ones still fresh are not worked out again.</summary>
    private void SweepLit(TimeSpan now)
    {
        foreach (var (uid, cached) in _lit)
        {
            if (now >= cached.Until)
                _lit.Remove(uid);
        }

        foreach (var (uid, cached) in _carried)
        {
            if (now >= cached.Until)
                _carried.Remove(uid);
        }

        foreach (var (uid, shotAt) in _flashed)
        {
            if (now - shotAt >= ShotMemory)
                _flashed.Remove(uid);
        }
    }

    /// <summary>Makes the noise of a melee fight when the blow came from close by.</summary>
    private void MeleeNoise(EntityUid victim, EntityUid attacker)
    {
        var at = _transform.GetMapCoordinates(victim);
        var from = _transform.GetMapCoordinates(attacker);
        if (at.MapId == from.MapId && (at.Position - from.Position).Length() <= MeleeNoiseRange)
            Sound(victim, attacker, MeleeSound, true);
    }

    /// <summary>
    /// The longest hearing range of any awake mob, 0 with none awake. An upper bound for lookups, worked out once per
    /// tick and including traits with unusually long hearing.
    /// </summary>
    private float LongestHearing()
    {
        var now = _timing.CurTime;
        if (_hearingSample == now)
            return _hearingRange;

        _hearingSample = now;
        _hearingRange = 0f;
        var listeners = EntityQueryEnumerator<MobSensesComponent, ActiveNPCComponent>();
        while (listeners.MoveNext(out _, out var senses, out _))
            _hearingRange = MathF.Max(_hearingRange, senses.HearingRange);

        return _hearingRange;
    }

    /// <summary>
    /// Alerts unfriendly mobs in earshot of a loud sound, and raises their awareness of a quiet one's source.
    /// </summary>
    public void Hear(MapCoordinates origin, EntityUid source, float loudness, bool loud)
    {
        if (origin.MapId == MapId.Nullspace)
            return;

        var now = _timing.CurTime;
        var reach = LongestHearing();
        if (reach <= 0f)
            return;

        _hearers.Clear();
        _lookup.GetEntitiesInRange(origin, reach * loudness, _hearers, LookupFlags.Uncontained);
        var fight = loud && TryComp<MobSensesComponent>(source, out var fighter) && fighter.Hostile != null ? fighter : null;
        foreach (var (listener, senses) in _hearers)
        {
            // A quiet sound only matters to a mob with no hostile yet.
            if (listener == source
                || senses.HearingRange <= 0f
                || (loud ? now < senses.NextHeard : senses.Hostile != null)
                || !HasComp<ActiveNPCComponent>(listener))
                continue;

            var own = _transform.GetMapCoordinates(listener);
            var range = senses.HearingRange * loudness;
            var distance = (own.Position - origin.Position).Length();
            if (distance > range || !_mobState.IsAlive(listener))
                continue;

            // The cheap checks first, so allies, such as squad mates sprinting past, cost no wall ray.
            var friendly = Exists(source) && _ai.IsAlly(listener, source);
            if (friendly && (fight == null || !senses.HearAllies)
                // A quiet sound from a mob alerts only those hostile to it, not to neutral critters or crew.
                || !loud && HasComp<MobStateComponent>(source) && !IsHostileTo(listener, source)
                || distance > range * senses.WallHearing
                && distance > range * MathF.Pow(senses.WallHearing, Walls(own, origin)))
            {
                if (_ai.Tracing)
                    _ai.TraceNote(listener, "heard", $"{SourceId(source)} ignored at {distance:F1} of {range:F1}");
                continue;
            }

            if (_ai.Tracing)
                _ai.TraceNote(listener, "heard", $"{SourceId(source)} {(loud ? "loud" : "quiet")} at {distance:F1}");

            if (senses.Resting)
            {
                if (loud && loudness >= senses.RestWakeLoudness && senses.RestWakeAt == TimeSpan.Zero)
                {
                    senses.RestWakeAt = now + senses.RestWakeDelay;
                    senses.RestWakeOrigin = origin;
                }

                continue;
            }

            if (friendly)
            {
                senses.NextHeard = now + senses.AlertCooldown;
                Tell((listener, senses), _ai.ToMap(fight!.HostilePosition), null, fight.Hostile, now);
                continue;
            }

            if (loud)
            {
                _dormant.Heard(listener, loudness);
                senses.NextHeard = now + senses.AlertCooldown;
                senses.LoudUntil = now + senses.LoudMemory;
                SetAlert(listener, senses, origin, now, MobAlertKind.Loud);
                continue;
            }

            SetAlert(listener, senses, origin, now, MobAlertKind.Quiet);
            if (Exists(source) && Find(senses.Known, source) == null)
                senses.Awareness[source] = MathF.Min(HeardAwarenessCap,
                    senses.Awareness.GetValueOrDefault(source) + senses.HeardAwareness);
        }
    }

    /// <summary>Whether the listener is hostile to the source: aggro on it, or hostile to one of its factions.</summary>
    public bool IsHostileTo(EntityUid listener, EntityUid source)
    {
        if (_ai.IsAlly(listener, source) || _faction.IsIgnored(listener, source))
            return false;

        if (_faction.GetHostiles(listener).Contains(source))
            return true;

        if (!TryComp<NpcFactionMemberComponent>(source, out var member))
            return false;

        foreach (var faction in member.Factions)
        {
            if (_faction.IsFactionHostile(faction, listener))
                return true;
        }

        return false;
    }

    /// <summary>How many walls stand between two points, counted up to <see cref="MaxWalls"/>.</summary>
    private int Walls(MapCoordinates from, MapCoordinates to)
    {
        var delta = to.Position - from.Position;
        var length = delta.Length();
        if (length < 0.01f)
            return 0;

        _ai.Tally(NumobStat.Rays);
        _occluder.IntersectRay(_wallHits, from.MapId, new Ray(from.Position, delta / length), length);
        return Math.Min(_wallHits.Count, MaxWalls);
    }

    /// <summary>Adds to the mob's awareness of a hostile it can see. True once the hostile is noticed.</summary>
    private bool Notice(EntityUid uid,
        MobSensesComponent senses,
        EntityUid hostile,
        MapCoordinates own,
        MapCoordinates position,
        float distance,
        float vision,
        Vector2 facing,
        float step,
        TimeSpan now)
    {
        var score = SightScore(senses, hostile, own, position, distance, facing, now);
        if (score <= 0f)
            return false;

        if (now < senses.BracedUntil)
        {
            senses.Awareness.Remove(hostile);
            return true;
        }

        var time = MathHelper.Lerp(senses.NoticeNear, senses.NoticeFar,
            vision > 0f ? Math.Clamp(distance / vision, 0f, 1f) : 0f);
        if (now < senses.TenseUntil)
            time *= senses.TenseNotice;
        else
            time *= _memory.Notice(uid);

        var before = senses.Awareness.GetValueOrDefault(hostile);
        var value = time > 0f ? before + score * step / time : 1f;
        if (value >= 1f)
        {
            senses.Awareness.Remove(hostile);
            return true;
        }

        senses.Awareness[hostile] = value;
        _noticed.Add(hostile);
        if (before < senses.SuspectAt && value >= senses.SuspectAt)
            SetAlert(uid, senses, position, now, MobAlertKind.Quiet);

        return false;
    }

    /// <summary>How well the mob sees a hostile it has a clear line to, from 0 to about 1.3.</summary>
    private float SightScore(MobSensesComponent senses, EntityUid hostile, MapCoordinates own, MapCoordinates position,
        float distance, Vector2 facing, TimeSpan now)
    {
        var score = 1f;
        if (senses.VisionAngle > 0f && senses.VisionAngle < 360f && distance > senses.CloseRange)
        {
            var to = position.Position - own.Position;
            var half = senses.VisionAngle / 2f;
            var angle = MathF.Abs((float) Angle.ShortestDistance(facing.ToWorldAngle(), to.ToWorldAngle()).Degrees);
            if (angle > half)
                return 0f;

            var inner = half / 2f;
            if (angle > inner)
                score = MathHelper.Lerp(1f, ConeEdgeSight, (angle - inner) / (half - inner));
        }

        if (_standing.IsDown(hostile))
            score *= senses.DownFactor;

        if (TryComp<PhysicsComponent>(hostile, out var physics) && physics.LinearVelocity.Length() > StillSpeed)
        {
            if (TryComp<InputMoverComponent>(hostile, out var mover) && mover.Sprinting)
                score *= senses.SprintFactor;
        }
        else
        {
            score *= senses.StillFactor;
        }

        if (senses.DarkFactor < 1f)
            score *= MathHelper.Lerp(senses.DarkFactor, 1f, Lightness(senses, hostile, now));

        return score;
    }

    /// <summary>
    /// How far the mob sees the target: the full range when it is well lit, down to the dark sight range in pitch dark.
    /// </summary>
    private float SightRange(MobSensesComponent senses, EntityUid target, float range, TimeSpan now)
    {
        if (senses.DarkSightRange >= range)
            return range;

        return MathHelper.Lerp(senses.DarkSightRange, range, Lightness(senses, target, now));
    }

    /// <summary>The target's brightness as a share of the mob's well-lit level, from 0 to 1.</summary>
    private float Lightness(MobSensesComponent senses, EntityUid target, TimeSpan now)
    {
        if (_flashed.TryGetValue(target, out var shotAt) && now < shotAt + senses.MuzzleReveal)
            return 1f;

        return senses.WellLit <= 0f
            ? 1f
            : Math.Clamp(Brightness(target, senses.LightRange, now, senses.WellLit) / senses.WellLit, 0f, 1f);
    }

    /// <summary>Whether the target is as bright as the mob needs to see it at full range.</summary>
    public bool IsLit(MobSensesComponent senses, EntityUid uid, TimeSpan now)
    {
        return Lightness(senses, uid, now) >= 1f;
    }

    /// <summary>
    /// How much light falls on the entity, 0 to 1, summed up to <paramref name="enough"/> and cached for a second. One
    /// that carries a working light is fully lit.
    /// </summary>
    public float Brightness(EntityUid uid, float range, TimeSpan now, float enough = 1f)
    {
        // A read cut short at a lower level answers only callers that need no more than it reached.
        if (_lit.TryGetValue(uid, out var cached) && now < cached.Until && (!cached.Capped || cached.Level >= enough))
            return cached.Level;

        if ((_lit.Count >= SweepAt || _carried.Count >= SweepAt || _flashed.Count >= SweepAt) && now >= _nextLitSweep)
        {
            _nextLitSweep = now + LitMemory;
            SweepLit(now);
        }

        var level = CarriedLight(uid, now) != null ? 1f : LightAt(uid, range, false, now, enough);
        _lit[uid] = (level, now + LitMemory, level >= enough && enough < 1f);
        return level;
    }

    /// <summary>Marks the shooter as lit by its muzzle flash for a moment.</summary>
    private void MuzzleFlash(EntityUid shooter)
    {
        _flashed[shooter] = _timing.CurTime;
    }

    /// <summary>
    /// The light level at the entity, uncached: ambient light plus each working light in range that reaches it with
    /// nothing opaque between. Lights the entity carries are left out when asked, to judge how dark its spot is.
    /// </summary>
    public float LightAt(EntityUid uid, float range, bool skipOwn, TimeSpan now, float enough = 1f)
    {
        if (!TryComp(uid, out TransformComponent? xform))
            return 0f;

        var mapUid = xform.MapUid;
        if (TryComp<MapComponent>(mapUid, out var mapComp) && !mapComp.LightingEnabled)
            return 1f;

        var level = TryComp<MapLightComponent>(mapUid, out var map) ? Luminance(map.AmbientLightColor) : 0f;
        if (level >= enough)
            return Math.Min(level, 1f);

        // Lights in the open come from the filed lights. Carried ones come from the faction members in range, whose
        // light is cached.
        var own = _transform.GetMapCoordinates(uid, xform);
        _lights.Clear();
        _lightIndex.GetLights(own, range, _lights);
        foreach (var light in _lights)
        {
            if (!Shines(light.Comp) || _containers.IsEntityOrParentInContainer(light))
                continue;

            level += Shine(light, own);
            if (level >= enough)
                return Math.Min(level, 1f);
        }

        _carriers.Clear();
        _faction.WgGetNearbyMembers(uid, range, _carriers);
        foreach (var carrier in _carriers)
        {
            if (skipOwn && carrier.Owner == uid
                || CarriedLight(carrier, now) is not { } carried
                || !TryComp<PointLightComponent>(carried, out var light))
                continue;

            level += Shine((carried, light), own);
            if (level >= enough)
                break;
        }

        _carriers.ClearAndTrim();
        return Math.Min(level, 1f);
    }

    /// <summary>What one working light gives at the point, nothing when it is off, too far or behind a wall.</summary>
    private float Shine(Entity<PointLightComponent> light, MapCoordinates at)
    {
        // The engine marks a light shut inside a closed container, so a lit PDA in a pocket slot that shows it
        // counts and a flashlight in a backpack does not.
        if (!Shines(light.Comp))
            return 0f;

        var (position, rotation) = _transform.GetWorldPositionRotation(light);
        position += rotation.RotateVec(light.Comp.Offset);
        var delta = at.Position - position;
        if (delta.LengthSquared() > light.Comp.Radius * light.Comp.Radius)
            return 0f;

        var shine = LightLevel(light.Comp, delta, rotation);
        return shine > 0f && (delta.LengthSquared() < 1f || CanSee(new MapCoordinates(position, at.MapId), at))
            ? shine
            : 0f;
    }

    /// <summary>
    /// The level one light gives at the offset from it, as the engine's light shader works it out: falloff to its
    /// radius, its energy and colour, and the cones of its mask, so a flashlight lights only what is in front of it.
    /// </summary>
    private float LightLevel(SharedPointLightComponent light, Vector2 delta, Angle worldRotation)
    {
        var s = Math.Clamp(MathF.Sqrt(delta.LengthSquared() + LightHeight) / light.Radius, 0f, 1f);
        var s2 = s * s;
        var curve = MathHelper.Lerp(s, s2, Math.Clamp(light.CurveFactor, 0f, 1f));
        var value = Math.Clamp((1f - s2) * (1f - s2) / (1f + light.Falloff * curve), 0f, 1f);
        var level = Luminance(light.Color) * light.Energy * value;
        if (light.LightMask is not { } maskId || !_prototype.TryIndex(maskId, out var mask))
            return level;

        var relative = delta.LengthSquared() < 0.0001f
            ? Angle.Zero
            : Angle.FromWorldVec(delta) - SharedPointLightSystem.GetMaskWorldRotation(light, worldRotation);
        var cone = 0.0;
        foreach (var data in mask.LightCones)
        {
            var off = Math.Abs(Angle.ShortestDistance(relative, data.Direction));
            if (off > data.OuterWidth)
                continue;
            if (off < data.InnerWidth)
                return level;
            cone = Math.Max(cone, (data.OuterWidth - off) / (data.OuterWidth - data.InnerWidth));
        }

        return level * (float) Math.Min(1.0, cone);
    }

    /// <summary>Whether the light is on, not shut away in a container, and strong enough to light anything.</summary>
    private static bool Shines(SharedPointLightComponent light)
    {
        return light.Enabled && !light.ContainerOccluded && light.Radius >= 1f && light.Energy > 0f;
    }

    private static float Luminance(Color color)
    {
        return Math.Clamp(0.2126f * color.R + 0.7152f * color.G + 0.0722f * color.B, 0f, 1f);
    }

    /// <summary>The working light the entity is, holds or wears, if any, cached for a second.</summary>
    private EntityUid? CarriedLight(EntityUid uid, TimeSpan now)
    {
        if (_carried.TryGetValue(uid, out var cached) && now < cached.Until)
            return cached.Light;

        var light = FindCarried(uid, CarryDepth);
        _carried[uid] = (light, now + LitMemory);
        return light;
    }

    /// <summary>How deep under the entity a carried light is looked for: its gear, then what that gear holds.</summary>
    private const int CarryDepth = 2;

    /// <summary>The working light the entity is, holds or wears, if nothing shuts it away.</summary>
    private EntityUid? FindCarried(EntityUid uid, int depth)
    {
        if (TryComp<PointLightComponent>(uid, out var light) && Shines(light))
            return uid;

        if (depth <= 0 || !TryComp(uid, out TransformComponent? xform))
            return null;

        var children = xform.ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (FindCarried(child, depth - 1) is { } found)
                return found;
        }

        return null;
    }

    /// <summary>Lowers awareness of every hostile that was not in sight this pass.</summary>
    private void Forget(MobSensesComponent senses, float step)
    {
        if (senses.Awareness.Count == 0)
            return;

        _fading.Clear();
        foreach (var hostile in senses.Awareness.Keys)
        {
            if (!_noticed.Contains(hostile))
                _fading.Add(hostile);
        }

        foreach (var hostile in _fading)
        {
            var value = senses.Awareness[hostile] - senses.AwarenessDecay * step;
            if (value <= 0f)
                senses.Awareness.Remove(hostile);
            else
                senses.Awareness[hostile] = value;
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _hearingSample = TimeSpan.MinValue;
        _lit.Clear();
        _flashed.Clear();
        _carried.Clear();
        _nextSightSweep = _nextSoundSweep = _nextLitSweep = _nextRevealSweep = TimeSpan.Zero;
        _soundAt.Clear();
        _sight.Clear();
        _revealed.Clear();
        _trackedContacts.Clear();
        _lostContacts.Clear();
        _nextContacts = TimeSpan.Zero;
        _advancePaths.Clear();
        _passSight.Clear();
        _allies.Clear();
    }

    /// <summary>The sound source for the trace: its id, or "gone" for one deleted since it made the sound.</summary>
    private string SourceId(EntityUid source)
    {
        return Exists(source) ? GetNetEntity(source).Id.ToString() : "gone";
    }
}
