using System.Numerics;
using Content.Shared.GameTicking;
using Content.Server.Chat.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Content.Shared.Speech.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Numob;

/// <summary>
/// Makes mobs say bark lines, with priorities, cooldowns per mob and per area and delayed replies from allies.
/// </summary>
public sealed partial class MobBarkSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobRoutineSystem _routine = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public const string Again = "again";
    private const int ReplyPriority = 1;
    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(1);

    [Dependency] private MobGroupSystem _groups = default!;
    private readonly List<Recent> _recent = new();
    private readonly List<Reply> _replies = new();
    private readonly List<MapCoordinates> _listeners = new();
    private readonly HashSet<Entity<MobBarkComponent>> _near = new();
    private GameTick _listenersAt;
    private TimeSpan _nextIdle;

    /// <summary>A bark that keeps its area quiet.</summary>
    private record struct Recent(EntityUid Speaker, MapId Map, Vector2 Position, MobBarkKind Kind, int Priority, TimeSpan KindUntil,
        TimeSpan GapUntil);

    /// <summary>A reply waiting for its time.</summary>
    private record struct Reply(TimeSpan At, EntityUid Speaker, MobBarkKind Kind, string? Variant);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        SubscribeLocalEvent<MobBarkComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(Entity<MobBarkComponent> ent, ref DamageChangedEvent args)
    {
        if (_ai.Enabled
            && args.DamageIncreased
            && _ai.Hurt(ent) is var hurt
            && hurt >= ent.Comp.HurtAbove
            && hurt < 1f)
            TryBark(ent, MobBarkKind.Hit);
    }

    /// <summary>
    /// Says a bark if the mob is awake, alive, in a player's earshot and off cooldown, and queues an ally's reply.
    /// A target fills the line's `target`, `direction` and `weapon`. A variant's lines are used before the plain ones.
    /// </summary>
    public bool TryBark(EntityUid uid, MobBarkKind kind, int count = 0, EntityUid? target = null,
        string? variant = null)
    {
        var attempt = new MobBarkAttemptEvent(kind);
        RaiseLocalEvent(uid, ref attempt);
        if (attempt.Result is { } spoke)
            return spoke;

        if (!TryComp<MobBarkComponent>(uid, out var bark)
            || !HasComp<ActiveNPCComponent>(uid)
            || !_mobState.IsAlive(uid))
            return false;

        var settings = bark.Events.GetValueOrDefault(kind);
        var at = _transform.GetMapCoordinates(uid);
        if (!Heard(at, bark.HearRange))
            return Drop(kind, MobBarkDrop.Unheard);

        if (settings?.Remember == true && target is { } seen && variant == null)
        {
            if (bark.Seen.Contains(seen))
                variant = Again;
            else
            {
                if (bark.Seen.Count >= bark.SeenMax)
                    bark.Seen.Clear();

                bark.Seen.Add(seen);
            }
        }

        var lines = FindLines(bark, kind, variant, false);
        if (lines == null && settings?.Sound == null && settings?.Emote == null)
            return bark.Sets.Count > 0 && Drop(kind, MobBarkDrop.NoLines);

        var priority = settings?.Priority ?? 1;
        var now = _timing.CurTime;
        if (now < bark.NextBark && priority <= bark.LastPriority)
            return Drop(kind, MobBarkDrop.Cooldown);

        if (AreaBusy(uid, at, kind, priority, bark.AreaRange, now))
            return Drop(kind, MobBarkDrop.Area);

        _recent.Add(new Recent(uid, at.MapId, at.Position, kind, priority, now + (settings?.Cooldown ?? bark.KindCooldown),
            now + bark.AreaGap));
        bark.NextBark = now + bark.Cooldown;
        bark.LastPriority = priority;
        _fired[(int) kind]++;

        if (settings?.Sound != null)
            _audio.PlayPvs(settings.Sound, uid);

        if (settings?.Emote is { } emote && TryComp<VocalComponent>(uid, out var vocal))
            _chat.TryPlayEmoteSound(uid, vocal.EmoteSounds, emote);

        if (lines == null)
            return true;

        Speak((uid, bark), lines.Value, count, target);
        var replyAt = now + TimeSpan.FromSeconds(_random.NextFloat(bark.ReplyDelayMin, bark.ReplyDelayMax));
        _replies.Add(new Reply(replyAt, uid, kind, variant));
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        for (var i = _recent.Count - 1; i >= 0; i--)
        {
            if (now >= _recent[i].KindUntil && now >= _recent[i].GapUntil)
                _recent.RemoveSwap(i);
        }

        for (var i = _replies.Count - 1; i >= 0; i--)
        {
            var reply = _replies[i];
            if (now < reply.At)
                continue;

            _replies.RemoveAt(i);
            Answer(reply, now);
        }

        if (now < _nextIdle || !_ai.Running)
            return;

        _nextIdle = now + IdleInterval;
        var query = EntityQueryEnumerator<MobBarkComponent, MobSensesComponent, ActiveNPCComponent>();
        while (query.MoveNext(out var uid, out var bark, out var senses, out _))
        {
            if (bark.IdleMax <= TimeSpan.Zero)
                continue;

            if (senses.Hostile != null || now < senses.AlertUntil)
            {
                bark.NextIdle = TimeSpan.Zero;
                continue;
            }

            if (bark.NextIdle != TimeSpan.Zero && now < bark.NextIdle)
                continue;

            var first = bark.NextIdle == TimeSpan.Zero;
            bark.NextIdle = now + _ai.Pace(uid, _random.Next(bark.IdleMin, bark.IdleMax > bark.IdleMin ? bark.IdleMax : bark.IdleMin));
            if (!first)
                TryBark(uid, MobBarkKind.Idle, variant: Activity(uid));
        }
    }

    /// <summary>The mob's routine activity as a line variant, or null without a routine.</summary>
    private string? Activity(EntityUid uid)
    {
        return _routine.TryGetActivity(uid, out var activity) ? activity.ToString().ToLowerInvariant() : null;
    }

    /// <summary>Has the nearest ally that is fit to talk when the reply is due answer the speaker.</summary>
    private void Answer(Reply reply, TimeSpan now)
    {
        if (!TryComp<MobBarkComponent>(reply.Speaker, out var bark) || !_mobState.IsAlive(reply.Speaker))
            return;

        var origin = _transform.GetMapCoordinates(reply.Speaker);
        var nearest = bark.ReplyRange;
        Entity<MobBarkComponent>? best = null;
        (string Prefix, int Count) lines = default;
        _near.Clear();
        _lookup.GetEntitiesInRange(origin, bark.ReplyRange, _near);
        foreach (var other in _near)
        {
            if (other.Owner == reply.Speaker
                || now < other.Comp.NextBark
                || !HasComp<ActiveNPCComponent>(other)
                || !_senses.IsFighting(other)
                || TryComp<MobMoraleComponent>(other, out var morale) && morale.State >= MobMoraleState.Flee
                || !_faction.IsEntityFriendly(reply.Speaker, other.Owner))
                continue;

            var distance = (_transform.GetMapCoordinates(other.Owner).Position - origin.Position).Length();
            if (distance > nearest || FindLines(other.Comp, reply.Kind, reply.Variant, true) is not { } found)
                continue;

            nearest = distance;
            best = other;
            lines = found;
        }

        if (best is not { } ally)
            return;

        ally.Comp.NextBark = now + ally.Comp.Cooldown;
        ally.Comp.LastPriority = ReplyPriority;
        Speak(ally, lines, 0, null);
    }

    /// <summary>
    /// Whether a recent bark nearby keeps this one quiet: the same kind, or any kind of its priority or above.
    /// </summary>
    private bool AreaBusy(EntityUid uid, MapCoordinates at, MobBarkKind kind, int priority, float range, TimeSpan now)
    {
        var reach = range * range;
        foreach (var recent in _recent)
        {
            if (recent.Map != at.MapId || recent.Speaker != uid && !_groups.SameGroup(uid, recent.Speaker) || (recent.Position - at.Position).LengthSquared() > reach)
                continue;

            if (recent.Kind == kind && now < recent.KindUntil || priority <= recent.Priority && now < recent.GapUntil)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a player is near enough to hear or see the mob: within its bark's hearing range, or voice range for
    /// a mob with no barks. What nobody would notice need not be sent or logged.
    /// </summary>
    public bool PlayerNear(EntityUid uid)
    {
        var range = CompOrNull<MobBarkComponent>(uid)?.HearRange ?? ChatSystem.VoiceRange;
        return Heard(_transform.GetMapCoordinates(uid), range);
    }

    /// <summary>Whether a player is within range of a place. The player positions are read once a tick.</summary>
    private bool Heard(MapCoordinates at, float range)
    {
        if (range <= 0f)
            return true;

        if (_listenersAt != _timing.CurTick)
        {
            _listenersAt = _timing.CurTick;
            _listeners.Clear();
            var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
            while (query.MoveNext(out var player, out _, out var xform))
            {
                _listeners.Add(_transform.GetMapCoordinates(player, xform));
            }
        }

        var reach = range * range;
        foreach (var listener in _listeners)
        {
            if (listener.MapId == at.MapId && (listener.Position - at.Position).LengthSquared() <= reach)
                return true;
        }

        return false;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _recent.Clear();
        _replies.Clear();
        _decks.Clear();
        _last.Clear();
        _lines.Clear();
        ResetStats();
    }
}
