using Content.Server._WG.Numob.Ship;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Sends a mob's report of a hostile to a few allies out of earshot and braces the rest. The net is the caller's group
/// (<see cref="MobGroupKey"/>): only its members hear the report, and the net cap counts only them.
/// </summary>
public sealed partial class MobCommsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedJammerSystem _jammer = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly SoundSpecifier RadioSound = new SoundPathSpecifier("/Audio/_Crescent/Radio/radio_shortband.ogg",
        AudioParams.Default.WithVolume(-6f).WithMaxDistance(8f));

    private readonly List<(EntityUid Uid, MobSensesComponent Senses, MobCommsComponent Comms, float Distance)> _candidates = new();
    private readonly List<EntityUid> _net = new();
    private readonly List<(EntityCoordinates At, float Range)> _jammers = new();

    /// <summary>The tick <see cref="_jammers"/> was gathered on; every send that tick reuses it.</summary>
    private GameTick _jammersTick = GameTick.Zero;

    /// <summary>Mobs with a report waiting for its delay, so the update skips every other mob.</summary>
    private readonly HashSet<EntityUid> _pending = new();
    private readonly List<EntityUid> _due = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _pending.Clear();
            _due.Clear();
            _net.Clear();
            _candidates.Clear();
            _jammers.Clear();
            _jammersTick = GameTick.Zero;
        });
    }

    public override void Update(float frameTime)
    {
        if (!_ai.Running || _pending.Count == 0)
            return;

        var now = _timing.CurTime;
        _due.Clear();
        foreach (var uid in _pending)
        {
            if (!TryComp<MobCommsComponent>(uid, out var comms) || comms.Pending is not { } report || now >= report.At)
                _due.Add(uid);
        }

        // Sent after the loop, as a send may start another report.
        foreach (var uid in _due)
        {
            _pending.Remove(uid);
            if (!TryComp<MobCommsComponent>(uid, out var comms) || comms.Pending is not { } report)
                continue;

            comms.Pending = null;
            if (!TryComp<MobSensesComponent>(uid, out var senses) || !_senses.IsFighting(uid))
                continue;

            Send((uid, comms), senses, report, now);
        }
    }

    /// <summary>Starts a report of the hostile at the position, unless the mob is cooling down or already calling.</summary>
    public void Report(Entity<MobSensesComponent> ent, MapCoordinates position, EntityUid? aggro, EntityUid? spotted, TimeSpan now)
    {
        if (!TryComp<MobCommsComponent>(ent, out var comms) || comms.Pending != null || now < comms.NextReport)
            return;

        var hostile = spotted ?? aggro;
        if (hostile == null)
            return;

        comms.NextReport = now + comms.Cooldown;
        comms.LastReport = now;
        var report = new MobCommsReport
        {
            At = now + comms.Delay,
            Position = _ai.Anchor(position),
            Spotted = spotted,
            Aggro = aggro,
        };

        if (comms.Kind == MobCommsKind.Radio)
        {
            _bark.TryBark(ent, MobBarkKind.Radio);
            if (_bark.PlayerNear(ent))
                _audio.PlayPvs(RadioSound, ent);
        }

        if (comms.Delay <= TimeSpan.Zero)
            Send((ent, comms), ent.Comp, report, now);
        else
        {
            comms.Pending = report;
            _pending.Add(ent);
        }
    }

    /// <summary>
    /// Tells every friendly mob on the caller's comms that treats allies of one that is down, so one with the means
    /// comes for it.
    /// </summary>
    public void CallAid(EntityUid uid, EntityUid patient, TimeSpan now)
    {
        if (!TryComp<MobCommsComponent>(uid, out var own) || own.Jammable && Jammed(uid))
            return;

        if (own.Kind == MobCommsKind.Radio)
        {
            _bark.TryBark(uid, MobBarkKind.Radio);
            if (_bark.PlayerNear(uid))
                _audio.PlayPvs(RadioSound, uid);
        }

        var from = _transform.GetMapCoordinates(uid);
        _ai.Log(uid, MobDecisionKind.AidCall, _transform.GetMapCoordinates(patient));
        var query = EntityQueryEnumerator<MobCommsComponent, MobAidComponent, TransformComponent>();
        while (query.MoveNext(out var other, out var comms, out var aid, out var xform))
        {
            if (other == uid
                || other == patient
                || comms.Kind != own.Kind
                || xform.MapID != from.MapId
                || (_transform.GetWorldPosition(xform) - from.Position).Length() > own.Range
                || !_faction.IsEntityFriendly(uid, other)
                || own.Jammable && Jammed(other))
                continue;

            aid.Called[patient] = now + aid.CallTime;
        }
    }

    /// <summary>Whether a living medic on the mob's comms would hear a call from it.</summary>
    public bool MedicHears(EntityUid uid)
    {
        if (!TryComp<MobCommsComponent>(uid, out var own) || own.Jammable && Jammed(uid))
            return false;

        var from = _transform.GetMapCoordinates(uid);
        var query = EntityQueryEnumerator<MobCommsComponent, MobAidComponent, TransformComponent>();
        while (query.MoveNext(out var other, out var comms, out var aid, out var xform))
        {
            if (other != uid
                && aid.Medic
                && comms.Kind == own.Kind
                && xform.MapID == from.MapId
                && (_transform.GetWorldPosition(xform) - from.Position).Length() <= own.Range
                && _mobState.IsAlive(other)
                && _faction.IsEntityFriendly(uid, other)
                && !(own.Jammable && Jammed(other)))
                return true;
        }

        return false;
    }

    /// <summary>Whether the mob was sent by a report and is still on its way or fighting that hostile.</summary>
    public bool IsResponding(MobCommsComponent comms, MobSensesComponent senses, TimeSpan now)
    {
        return comms.RespondingTo is { } target && (now < comms.RespondUntil || senses.Hostile == target);
    }

    /// <summary>
    /// Lands a report on the caller's net: its group's members (<see cref="MobGroupSystem.Members"/>, which tracks every
    /// mob with comms), sending the nearest free ones and bracing the rest.
    /// </summary>
    private void Send(Entity<MobCommsComponent> ent, MobSensesComponent senses, MobCommsReport report, TimeSpan now)
    {
        var hostile = report.Spotted ?? report.Aggro;
        var position = _ai.ToMap(report.Position);
        if (hostile == null || position.MapId == MapId.Nullspace || !_groups.TryGetKey(ent, out var net))
            return;

        // The active jammers are gathered once a tick, for every caller and listener.
        if (ent.Comp.Jammable)
        {
            CollectJammers();
            if (Jammed(ent))
                return;
        }

        var own = _transform.GetMapCoordinates(ent);
        var ownGrid = Transform(ent).GridUid;
        var grid = ent.Comp.Kind == MobCommsKind.Hivemind ? ownGrid : null;
        var range = ent.Comp.Range;
        var sent = 0;
        _candidates.Clear();

        // Copied, as a handler of the events below may change the group.
        _net.Clear();
        _net.AddRange(_groups.Members(net));
        foreach (var uid in _net)
        {
            if (uid == ent.Owner
                || !TryComp<MobCommsComponent>(uid, out var comms)
                || !TryComp<MobSensesComponent>(uid, out var allySenses)
                || comms.Kind != ent.Comp.Kind)
                continue;

            var xform = Transform(uid);
            if (xform.MapID != own.MapId
                || grid != null && xform.GridUid != grid
                || !_ai.IsAlly(ent.Owner, uid))
                continue;

            if (comms.RespondingTo == hostile && IsResponding(comms, allySenses, now))
            {
                sent++;
                continue;
            }

            var distance = (_transform.GetWorldPosition(xform) - own.Position).Length();
            var unlimited = ent.Comp.SameGridUnlimited && ownGrid != null && xform.GridUid == ownGrid;
            if (distance > range && !unlimited || !_senses.IsFighting(uid) || ent.Comp.Jammable && Jammed(uid))
                continue;

            var deliver = new MobCommsDeliverEvent(ent.Owner, ent.Comp.Kind, hostile.Value, position);
            RaiseLocalEvent(uid, ref deliver);
            if (deliver.Cancelled)
                continue;

            _candidates.Add((uid, allySenses, comms, distance));
        }

        _candidates.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var slots = Math.Min(ent.Comp.Responders, ent.Comp.NetCap - sent);
        foreach (var (uid, allySenses, comms, _) in _candidates)
        {
            if (slots > 0 && Available(uid, allySenses, now))
            {
                slots--;
                comms.RespondingTo = hostile;
                comms.RespondUntil = now + allySenses.AlertMemory;
                _senses.Tell((uid, allySenses), position, report.Aggro, report.Spotted, now);
                _ai.Log(uid, MobDecisionKind.Responding, position);
                continue;
            }

            _senses.Brace(allySenses, now + ent.Comp.BraceTime);
        }

        _ai.Log(ent, MobDecisionKind.Report, position);
        var sentEvent = new MobCommsSentEvent(hostile.Value, position, ent.Comp.Kind, _candidates.Count);
        RaiseLocalEvent(ent, ref sentEvent);
    }

    /// <summary>Whether the ally is free to be sent: awake, not fighting, alerted, fleeing or surrendered.</summary>
    /// <remarks>An NPC with no player in its pause range is asleep and would not move, so it is only braced.</remarks>
    private bool Available(EntityUid uid, MobSensesComponent senses, TimeSpan now)
    {
        if (!HasComp<ActiveNPCComponent>(uid)
            || senses.Hostile != null
            || now < senses.AlertUntil && senses.AlertKind == MobAlertKind.Contact)
            return false;

        return !TryComp<MobMoraleComponent>(uid, out var morale)
            || morale.State is not (MobMoraleState.Flee or MobMoraleState.Surrender);
    }

    /// <summary>Gathers the active radio jammers and their ranges, once a tick.</summary>
    private void CollectJammers()
    {
        if (_jammersTick == _timing.CurTick)
            return;

        _jammersTick = _timing.CurTick;
        _jammers.Clear();
        var query = EntityQueryEnumerator<ActiveRadioJammerComponent, RadioJammerComponent, TransformComponent>();
        while (query.MoveNext(out var jammerUid, out _, out var jammer, out var xform))
        {
            _jammers.Add((xform.Coordinates, _jammer.GetCurrentRange((jammerUid, jammer))));
        }
    }

    /// <summary>Whether one of the gathered jammers covers the entity.</summary>
    private bool Jammed(EntityUid uid)
    {
        if (_jammers.Count == 0)
            return false;

        var coords = Transform(uid).Coordinates;
        foreach (var (at, range) in _jammers)
        {
            if (_transform.InRange(coords, at, range))
                return true;
        }

        return false;
    }
}
