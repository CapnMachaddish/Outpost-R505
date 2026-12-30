using System.Diagnostics;
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server._WG.Numob;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCSystem
{
    [Dependency] private NumobSystem _wgNumob = default!;

    /// <summary>The controller that put this NPC to sleep is responsible for waking it.</summary>
    public const float ManualSleepRange = -1f;

    // Window over which one sleep/wake pass is spread (30 tps x 2 s).
    private const int SleepPassTicks = 60;
    private const float SleepStatsLogInterval = 10f;

    private readonly List<EntityUid> _sleepQueue = new();
    private readonly Dictionary<MapId, List<Vector2>> _sleepPlayers = new();
    private bool _hasSleepSnapshot;
    private int _sleepIndex;
    private int _sleepBatch;
    private double _sleepPassMs;
    private int _sleepPassCount;
    private float _sleepLogTimer;

    /// <summary>Snapshots the HTN NPCs and the player positions; <see cref="WgStepSleepPass"/> then walks them over the next ticks.</summary>
    private void WgStartSleepPass()
    {
        var sw = Stopwatch.StartNew();

        foreach (var list in _sleepPlayers.Values)
            list.Clear();

        foreach (var session in _playerManager.Sessions)
        {
            // A downed player still watches, so its body counts like a living one.
            if (session.AttachedEntity is not { Valid: true } playerEnt || HasComp<GhostComponent>(playerEnt))
                continue;

            var coords = _transform.ToMapCoordinates(WgPlayerPresence(playerEnt), logError: false);
            if (coords.MapId == MapId.Nullspace)
                continue;

            if (!_sleepPlayers.TryGetValue(coords.MapId, out var list))
            {
                list = new List<Vector2>();
                _sleepPlayers[coords.MapId] = list;
            }

            list.Add(coords.Position);
        }

        _hasSleepSnapshot = true;
        _sleepQueue.Clear();
        var query = EntityQueryEnumerator<HTNComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            _sleepQueue.Add(uid);
        }

        _sleepIndex = 0;
        _sleepBatch = Math.Max(1, (_sleepQueue.Count + SleepPassTicks - 1) / SleepPassTicks);
        _sleepPassCount = _sleepQueue.Count;
        _sleepPassMs = sw.Elapsed.TotalMilliseconds;
    }

    /// <summary>Processes the next slice of the snapshot taken by <see cref="WgStartSleepPass"/>.</summary>
    private void WgStepSleepPass(float frameTime)
    {
        _sleepLogTimer += frameTime;

        if (_sleepIndex >= _sleepQueue.Count)
            return;

        var sw = Stopwatch.StartNew();
        var end = Math.Min(_sleepQueue.Count, _sleepIndex + _sleepBatch);
        for (; _sleepIndex < end; _sleepIndex++)
        {
            WgCheckSleep(_sleepQueue[_sleepIndex]);
        }

        _sleepPassMs += sw.Elapsed.TotalMilliseconds;

        if (_sleepIndex >= _sleepQueue.Count && _sleepLogTimer >= SleepStatsLogInterval)
        {
            _sleepLogTimer = 0f;
            Log.Debug($"NPC sleep pass: {_sleepPassCount} NPCs, {_sleepPassMs:F2} ms total");
        }
    }

    /// <summary>
    /// A valid empty map is distant. An unavailable snapshot gives no reason to slow a mob.
    /// </summary>
    public bool WgFarFromPlayers(MapCoordinates point, float range)
    {
        if (!_pauseWhenNoPlayersInRange || !_hasSleepSnapshot || point.MapId == MapId.Nullspace || range <= 0f)
            return false;

        if (!_sleepPlayers.TryGetValue(point.MapId, out var players))
            return true;

        var limit = range * range;
        foreach (var pos in players)
        {
            if ((pos - point.Position).LengthSquared() <= limit)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the NPC must keep thinking whatever the distance to the nearest player: a module answers
    /// <see cref="NPCStayAwakeEvent"/>, as a crew with work or a shuttle console on autopilot does.
    /// <paramref name="unhurried"/> when it must think, but not at full rate.
    /// </summary>
    private bool WgStaysAwake(EntityUid npcUid, HTNComponent htn, out bool unhurried)
    {
        var ev = new NPCStayAwakeEvent(htn);
        RaiseLocalEvent(npcUid, ref ev);
        unhurried = ev.Unhurried;
        return ev.StaysAwake;
    }

    private void WgCheckSleep(EntityUid npcUid)
    {
        if (!TryComp<HTNComponent>(npcUid, out var htn) || !TryComp(npcUid, out TransformComponent? npcTransform))
            return;

        if (HasComp<ActorComponent>(npcUid) ||
            (TryComp<MindContainerComponent>(npcUid, out var mindContainer) && mindContainer.HasMind))
            return;

        if (_mobState.IsIncapacitated(npcUid))
            return;

        if (htn.SleepPlayerCheckRangeOverride == ManualSleepRange)
            return;

        var hasNearbyPlayer = WgStaysAwake(npcUid, htn, out var unhurried);

        var minDistance = htn.SleepPlayerCheckRangeOverride ?? _playerPauseDistance;
        if (htn.SleepMaxGridSpeed is { } ms
            && TryComp<PhysicsComponent>(npcTransform.GridUid, out var gridBody)
            && gridBody.LinearVelocity.Length() > ms)
            hasNearbyPlayer = true;

        if (!hasNearbyPlayer)
        {
            var npcCoords = _transform.ToMapCoordinates(WgPlayerPresence(npcUid), logError: false);
            if (_sleepPlayers.TryGetValue(npcCoords.MapId, out var players))
            {
                var limit = minDistance * minDistance;
                foreach (var pos in players)
                {
                    if ((pos - npcCoords.Position).LengthSquared() <= limit)
                    {
                        hasNearbyPlayer = true;
                        break;
                    }
                }
            }
        }

        hasNearbyPlayer = _wgNumob.KeepAwake(npcUid, hasNearbyPlayer, unhurried);
        var isAwake = IsAwake(npcUid, htn);
        if (!hasNearbyPlayer)
        {
            if (isAwake)
            {
                if (htn.PlanningJob != null && HasComp<NumobComponent>(npcUid))
                {
                    // A queued plan may be stale by the time the mob wakes.
                    htn.PlanningToken?.Cancel();
                    htn.PlanningToken = null;
                    htn.PlanningJob = null;
                }
                SleepNPC(npcUid, htn);
            }
        }
        else if (!isAwake)
        {
            if (TryComp<MobSensesComponent>(npcUid, out var senses))
            {
                senses.NextSense = TimeSpan.Zero;
                htn.PlanAccumulator = 0f;
            }
            WakeNPC(npcUid, htn);
        }
    }
}
