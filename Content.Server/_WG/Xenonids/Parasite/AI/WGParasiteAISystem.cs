using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server._WG.Numob;
using Content.Shared._WG.Xenonids.Parasite;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids.Parasite.AI;

/// <summary>
/// Adds and removes the hunting HTN of an AI facehugger: off while it sits in a container (a host's face, a xeno's grip)
/// or a player drives it, on again when it is free. One with a <see cref="WGParasiteAIComponent.WakeRange"/> has the HTN
/// only while a host is that close.
/// </summary>
public sealed partial class WGParasiteAISystem : EntitySystem
{
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoParasiteSystem _parasites = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(1);

    /// <summary>How much further than its wake range a host must get before a hunting hugger gives up.</summary>
    private const float LoseRange = 4f;

    private readonly List<(Entity<WGParasiteAIComponent> Hugger, float Range, MapCoordinates At)> _huggers = new();
    private readonly List<MapCoordinates> _hosts = new();
    private TimeSpan _nextScan;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGParasiteAIComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGParasiteAIComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGParasiteAIComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGParasiteAIComponent, PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<WGParasiteAIComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<WGParasiteAIComponent, NPCStayAwakeEvent>(OnStayAwake);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextScan)
            return;

        _nextScan = _timing.CurTime + ScanInterval;
        ScanForHosts();
    }

    /// <summary>Wakes each sleeping hugger a host has come near, and puts the rest to sleep.</summary>
    private void ScanForHosts()
    {
        _huggers.Clear();
        var huggers = EntityQueryEnumerator<WGParasiteAIComponent, TransformComponent>();
        while (huggers.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.WakeRange is { } range)
                _huggers.Add(((uid, comp), range, _transform.GetMapCoordinates(uid, xform)));
        }

        if (_huggers.Count == 0)
            return;

        _hosts.Clear();
        var hosts = EntityQueryEnumerator<InfectableComponent, TransformComponent>();
        while (hosts.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.BeingInfected && !_mobState.IsDead(uid) && !HasComp<VictimInfectedComponent>(uid) && !HasComp<ZombieComponent>(uid))
                _hosts.Add(_transform.GetMapCoordinates(uid, xform));
        }

        foreach (var (hugger, range, at) in _huggers)
        {
            var awake = HasComp<HTNComponent>(hugger);
            if (CanHunt(hugger) && HostNear(at, awake ? range + LoseRange : range))
                AddHtn(hugger);
            else if (awake)
                RemComp<HTNComponent>(hugger);
        }
    }

    private bool HostNear(MapCoordinates at, float range)
    {
        foreach (var host in _hosts)
        {
            if (host.MapId == at.MapId && (host.Position - at.Position).LengthSquared() <= range * range)
                return true;
        }

        return false;
    }

    /// <summary>Whether the hugger is alive, free and steady, with nobody playing it.</summary>
    private bool CanHunt(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !HasComp<ActorComponent>(uid) && !HasComp<StunnedComponent>(uid)
               && !_mobState.IsDead(uid) && !_container.IsEntityInContainer(uid);
    }

    /// <summary>A hatched hugger only has an HTN while a host is near, and that host may be in crit with nobody about.</summary>
    private void OnStayAwake(Entity<WGParasiteAIComponent> ent, ref NPCStayAwakeEvent args)
    {
        args.StaysAwake |= ent.Comp.WakeRange != null;
    }

    private void OnMapInit(Entity<WGParasiteAIComponent> ent, ref MapInitEvent args)
    {
        EnsureHtn(ent);
    }

    private void OnInserted(Entity<WGParasiteAIComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        RemComp<HTNComponent>(ent);
        _parasites.CancelAttach(ent);
    }

    private void OnRemoved(Entity<WGParasiteAIComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        EnsureHtn(ent);
    }

    private void OnPlayerDetached(Entity<WGParasiteAIComponent> ent, ref PlayerDetachedEvent args)
    {
        EnsureHtn(ent);
    }

    private void OnMobStateChanged(Entity<WGParasiteAIComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            RemComp<HTNComponent>(ent);
    }

    /// <summary>Gives the hugger its HTN unless something else is driving it, or it waits for a host to come near.</summary>
    public void EnsureHtn(Entity<WGParasiteAIComponent> ent)
    {
        if (ent.Comp.WakeRange != null || TerminatingOrDeleted(ent) || HasComp<ActorComponent>(ent))
            return;

        if (_mobState.IsDead(ent) || _container.IsEntityInContainer(ent))
            return;

        AddHtn(ent);
    }

    private void AddHtn(Entity<WGParasiteAIComponent> ent)
    {
        if (HasComp<HTNComponent>(ent))
            return;

        var htn = AddComp<HTNComponent>(ent);
        htn.RootTask = new HTNCompoundTask { Task = ent.Comp.RootTask };
        htn.Blackboard.SetValue(NPCBlackboard.Owner, ent.Owner);
        htn.Blackboard.SetValue(WGParasiteAIComponent.LeapRangeKey, ent.Comp.LeapRange);
        _npc.WakeNPC(ent, htn);
    }
}
