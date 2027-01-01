using System.Numerics;
using Content.Shared.GameTicking;
using Content.Shared.NPC.Components;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Keeps what the mobs of one faction on one home grid remember of hostiles, and the group's alert phase. The
/// memory changes how fast they notice and where they patrol and search. It sends no mob anywhere.
/// </summary>
public sealed partial class MobMemorySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const int GroupCap = 64;
    private const int HostileCap = 16;
    private static readonly TimeSpan CheckGap = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TouchGap = TimeSpan.FromSeconds(3);

    private readonly Dictionary<(EntityUid Home, string Faction), MobGroupMemory> _groups = new();
    private readonly List<(EntityUid Home, string Faction)> _gone = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<MobShotHitEvent>(OnShotHit);
    }

    private void OnShotHit(ref MobShotHitEvent args)
    {
        Fought(args.Shooter, args.Target, true);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _groups.Clear();
    }

    /// <summary>The alert phase of the mob's group. Calm for a mob with no memory.</summary>
    public MobAlertPhase GetPhase(Entity<MobMemoryComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return MobAlertPhase.Calm;

        var now = _timing.CurTime;
        if (now < ent.Comp.NextCheck)
            return ent.Comp.Phase;

        ent.Comp.NextCheck = now + CheckGap;
        if (TryGetGroup((ent.Owner, ent.Comp), out var group, false))
        {
            Decay(group, now);
            ent.Comp.Phase = group.Phase;
            ent.Comp.PhaseUntil = group.Until;
        }
        else
        {
            ent.Comp.Phase = MobAlertPhase.Calm;
        }

        return ent.Comp.Phase;
    }

    /// <summary>Scales the mob's time to notice a hostile by its group's phase.</summary>
    public float Notice(EntityUid uid)
    {
        if (!TryComp<MobMemoryComponent>(uid, out var memory))
            return 1f;

        return GetPhase((uid, memory)) switch
        {
            MobAlertPhase.Wary => memory.WaryNotice,
            MobAlertPhase.Hunted => memory.HuntedNotice,
            _ => 1f,
        };
    }

    /// <summary>Whether the group's phase keeps the mob from resting, and the activity it does instead.</summary>
    public bool TryGetRestless(EntityUid uid, out MobRoutineActivity activity)
    {
        activity = default;
        if (!TryComp<MobMemoryComponent>(uid, out var memory))
            return false;

        var phase = GetPhase((uid, memory));
        activity = memory.RestlessActivity;
        return phase != MobAlertPhase.Calm && phase >= memory.RestlessFrom;
    }

    /// <summary>
    /// Records that the mob sees a hostile. True when the group remembers it from before and the mob calls it out
    /// at once.
    /// </summary>
    public bool Seen(EntityUid uid, EntityUid hostile, MapCoordinates position)
    {
        if (!TryComp<MobMemoryComponent>(uid, out var memory) || !TryGetGroup((uid, memory), out var group, true))
            return false;

        var now = _timing.CurTime;
        Decay(group, now);
        SetContact(group, position, now);
        memory.NextTouch = now + TouchGap;
        var again = false;
        if (group.Hostiles.TryGetValue(hostile, out var seen))
        {
            again = memory.KnowsAgain && now - seen >= memory.AgainGap;
        }
        else
        {
            if (group.Hostiles.Count >= HostileCap)
                Forget(group, now, memory.HostileMemory);

            if (group.Hostiles.Count >= HostileCap)
                return false;
        }

        group.Hostiles[hostile] = now;
        if (group.Phase != MobAlertPhase.Calm)
            group.Until = now + (group.Phase == MobAlertPhase.Hunted ? memory.HuntedTime : memory.WaryTime);

        return again;
    }

    /// <summary>Keeps the group's memory of a hostile the mob still sees fresh. Cheap to call every tick.</summary>
    public void Touch(EntityUid uid, EntityUid hostile, MapCoordinates position)
    {
        if (!TryComp<MobMemoryComponent>(uid, out var memory))
            return;

        var now = _timing.CurTime;
        if (now < memory.NextTouch)
            return;

        memory.NextTouch = now + TouchGap;
        if (!TryGetGroup((uid, memory), out var group, false) || !group.Hostiles.ContainsKey(hostile))
            return;

        group.Hostiles[hostile] = now;
        SetContact(group, position, now);
    }

    /// <summary>Records that a hostile hurt the mob, or that the mob's shot hit it.</summary>
    public void Fought(EntityUid uid, EntityUid hostile, bool known = false)
    {
        if (!TryComp<MobMemoryComponent>(uid, out var memory) || !TryGetGroup((uid, memory), out var group, true))
            return;

        // A shot can land on anyone, so it only counts on a hostile the group has seen.
        if (group.Hostiles.ContainsKey(hostile))
            group.Hostiles[hostile] = _timing.CurTime;
        else if (known)
            return;

        group.FoughtAt = _timing.CurTime;
    }

    /// <summary>
    /// Records that the mob lost a hostile or found nothing. The group turns hunted if it fought lately and wary
    /// if not.
    /// </summary>
    public void Lost(EntityUid uid)
    {
        if (!TryComp<MobMemoryComponent>(uid, out var memory) || !TryGetGroup((uid, memory), out var group, true))
            return;

        var now = _timing.CurTime;
        Decay(group, now);
        var hunted = group.FoughtAt != TimeSpan.Zero && now - group.FoughtAt < memory.HuntedTime;
        var phase = hunted ? MobAlertPhase.Hunted : MobAlertPhase.Wary;
        if (phase < group.Phase)
            return;

        group.Phase = phase;
        // The hunt is timed from the last fight: a search that ends or a body found later does not draw it out.
        group.Until = hunted ? group.FoughtAt + memory.HuntedTime : now + memory.WaryTime;
        group.WaryTime = memory.WaryTime;
        memory.NextCheck = TimeSpan.Zero;
    }

    /// <summary>Where the group last saw a hostile, for a group that is not calm.</summary>
    public bool TryGetContact(EntityUid uid, out MapCoordinates position, out TimeSpan at)
    {
        position = default;
        at = default;
        if (!TryComp<MobMemoryComponent>(uid, out var memory)
            || GetPhase((uid, memory)) == MobAlertPhase.Calm
            || !TryGetGroup((uid, memory), out var group, false)
            || group.ContactAt == TimeSpan.Zero
            || !Exists(group.Home))
            return false;

        var world = Vector2.Transform(group.Contact, _transform.GetWorldMatrix(group.Home));
        position = new MapCoordinates(world, Transform(group.Home).MapID);
        at = group.ContactAt;
        return true;
    }

    /// <summary>The patrol bias toward the group's last contact, for a group that is not calm.</summary>
    public bool TryGetPatrolBias(EntityUid uid, out MapCoordinates contact, out float range, out float bias)
    {
        range = 0f;
        bias = 1f;
        if (!TryGetContact(uid, out contact, out _))
            return false;

        var memory = Comp<MobMemoryComponent>(uid);
        range = memory.PatrolBiasRange;
        bias = memory.PatrolBias;
        return bias > 1f && range > 0f;
    }

    /// <summary>Where a search asked for at the origin starts, and how much longer it lasts.</summary>
    public MapCoordinates SearchOrigin(EntityUid uid, MapCoordinates origin, out float scale)
    {
        scale = 1f;
        if (!TryComp<MobMemoryComponent>(uid, out var memory)
            || GetPhase((uid, memory)) != MobAlertPhase.Hunted)
            return origin;

        scale = memory.SearchScale;
        if (memory.SearchMemoryRange <= 0f
            || !TryGetContact(uid, out var contact, out var at)
            || _timing.CurTime - at > memory.SearchMemoryAge
            || contact.MapId != origin.MapId
            || (contact.Position - origin.Position).Length() > memory.SearchMemoryRange)
            return origin;

        return contact;
    }

    private void SetContact(MobGroupMemory group, MapCoordinates position, TimeSpan now)
    {
        if (!Exists(group.Home) || Transform(group.Home).MapID != position.MapId)
            return;

        group.Contact = Vector2.Transform(position.Position, _transform.GetInvWorldMatrix(group.Home));
        group.ContactAt = now;
    }

    private static void Decay(MobGroupMemory group, TimeSpan now)
    {
        while (group.Phase != MobAlertPhase.Calm && now >= group.Until)
        {
            group.Phase--;
            group.Until += group.WaryTime;
        }
    }

    private void Forget(MobGroupMemory group, TimeSpan now, TimeSpan memory)
    {
        foreach (var (hostile, seen) in group.Hostiles)
        {
            if (!Exists(hostile) || now - seen > memory)
                group.Hostiles.Remove(hostile);
        }
    }

    private bool TryGetGroup(Entity<MobMemoryComponent> ent, out MobGroupMemory group, bool create)
    {
        group = default!;
        if (!TryComp<NpcFactionMemberComponent>(ent, out var member) || member.Factions.Count == 0)
            return false;

        string? faction = null;
        foreach (var id in member.Factions)
        {
            if (faction == null || string.CompareOrdinal(id.Id, faction) < 0)
                faction = id.Id;
        }

        var xform = Transform(ent);
        var home = CompOrNull<MobLeashComponent>(ent)?.HomeGrid ?? xform.GridUid ?? xform.MapUid;
        if (home == null || faction == null)
            return false;

        var key = (home.Value, faction);
        if (_groups.TryGetValue(key, out group!))
            return true;

        if (!create)
            return false;

        if (_groups.Count >= GroupCap)
            Sweep();

        group = new MobGroupMemory { Home = home.Value };
        _groups[key] = group;
        return true;
    }

    private void Sweep()
    {
        var now = _timing.CurTime;
        _gone.Clear();
        foreach (var (key, group) in _groups)
        {
            Decay(group, now);
            if (!Exists(key.Home) || group.Phase == MobAlertPhase.Calm)
                _gone.Add(key);
        }

        foreach (var key in _gone)
        {
            _groups.Remove(key);
        }
    }
}

/// <summary>What one faction on one home grid remembers.</summary>
public sealed class MobGroupMemory
{
    public EntityUid Home;
    public MobAlertPhase Phase;
    public TimeSpan Until;

    /// <summary>The wary time of the mob that last raised the phase.</summary>
    public TimeSpan WaryTime;

    /// <summary>When a hostile last hurt a member.</summary>
    public TimeSpan FoughtAt;

    /// <summary>Where a hostile was last seen, local to the home.</summary>
    public Vector2 Contact;

    public TimeSpan ContactAt;

    /// <summary>When a member last saw each hostile.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> Hostiles = new();
}
