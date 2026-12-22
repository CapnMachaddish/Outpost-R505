using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.Bed.Components;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Kinds of ship work the task board shares out.</summary>
public enum WGCrewTask : byte
{
    None,
    Repair,
    Fire,
}

/// <summary>
/// Shares a ship's urgent work among its crew, once a second, the ships taking turns over a few ticks. Mending and fire
/// fighting come before moving the fallen: a crewman able to take a breach or a fire that still wants hands leaves
/// bodies alone, and one walking to a body drops it for that work. A kind of work nobody is on gets one free crewman
/// kept for it, the one able to do the fewest kinds, so the other kind doesn't take every hand first. The work systems
/// still pick their own targets and only ask here whether the crewman may take that kind.
/// </summary>
public sealed partial class WGCrewTaskBoardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobRescueSystem _rescue = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private WGCrewFireSystem _fire = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;

    private const string TraceKind = "board";

    /// <summary>Ticks the ships of one pass are spread over. A ship keeps its tick, so its passes stay a second apart.</summary>
    private const int Slots = 8;

    /// <summary>The kinds in the order they get a kept hand.</summary>
    private static readonly WGCrewTask[] Order = [WGCrewTask.Repair, WGCrewTask.Fire];

    private readonly Dictionary<EntityUid, Entry> _entries = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _ships = new();
    private readonly List<EntityUid> _stale = new();
    private float _timer;

    /// <summary>The tick of the spread that is next; <see cref="Slots"/> when the pass is over.</summary>
    private int _slot = Slots;

    /// <summary>
    /// Whether the crewman may take this kind of work: it is up, kept for no other, and not already mending when the
    /// work is a fire.
    /// </summary>
    public bool MayTake(EntityUid mob, WGCrewTask task)
    {
        if (!Fit(mob) || task == WGCrewTask.Fire && _work.OnRepair(mob))
            return false;

        return !_entries.TryGetValue(mob, out var entry) || entry.Kept == WGCrewTask.None || entry.Kept == task;
    }

    /// <summary>
    /// Whether the crewman is fit for a job: alive, conscious, not knocked down and not lying in a bed that heals it.
    /// </summary>
    public bool Fit(EntityUid mob)
    {
        return _senses.IsFighting(mob, false)
               && !HasComp<WolfmedDownedComponent>(mob)
               && !(TryComp<BuckleComponent>(mob, out var buckle) && HasComp<HealOnBuckleComponent>(buckle.BuckledTo));
    }

    /// <summary>
    /// Whether the crewman may move a fallen crewmate: it is on no repair or fire, and no breach or fire on its ship
    /// wants it. One already dragging a body finishes.
    /// </summary>
    public bool MayRescue(EntityUid mob)
    {
        if (_rescue.Stage(mob) == MobRescueStage.Towing)
            return true;

        return !_work.OnRepair(mob) && !_fire.HasJob(mob)
               && (!_entries.TryGetValue(mob, out var entry) || !entry.Blocked);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _timer += frameTime;
        if (_timer >= 1f)
        {
            // Below 8 ticks a second a pass isn't over by now, so the ships left get their turn first.
            while (_slot < Slots)
            {
                ShareSlot();
            }

            _timer = 0f;
            _slot = 0;
            Muster();
        }

        if (_slot < Slots)
            ShareSlot();
    }

    /// <summary>Shares out the work on the ships whose turn it is.</summary>
    private void ShareSlot()
    {
        var now = _timing.CurTime;
        foreach (var (grid, crew) in _ships)
        {
            if ((uint) grid.Id % Slots != _slot)
                continue;

            // Some may have died or left since the muster.
            for (var i = crew.Count - 1; i >= 0; i--)
            {
                var mob = crew[i];
                if (!TryComp<WGCrewComponent>(mob, out var comp) || !TryComp(mob, out TransformComponent? xform)
                    || !Musters(mob, comp, xform, out var at) || at != grid)
                    crew.RemoveAt(i);
            }

            if (crew.Count > 0)
                Share(grid, crew, now);
        }

        _slot++;
    }

    /// <summary>Lists the crew who are up under the ship they stand on, and forgets the dead and the empty ships.</summary>
    private void Muster()
    {
        foreach (var list in _ships.Values)
        {
            list.Clear();
        }

        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var xform))
        {
            if (!Musters(uid, crew, xform, out var grid))
                continue;

            if (!_ships.TryGetValue(grid, out var list))
                _ships[grid] = list = new List<EntityUid>();
            list.Add(uid);
        }

        _stale.Clear();
        foreach (var mob in _entries.Keys)
        {
            if (TerminatingOrDeleted(mob) || !_mobs.IsAlive(mob))
                _stale.Add(mob);
        }

        foreach (var mob in _stale)
        {
            _entries.Remove(mob);
        }

        _stale.Clear();
        foreach (var (grid, crew) in _ships)
        {
            if (crew.Count == 0)
                _stale.Add(grid);
        }

        foreach (var grid in _stale)
        {
            _ships.Remove(grid);
        }
    }

    /// <summary>Whether the crewman is up and on its own ship: one down but alive (unconscious) can take no work.</summary>
    private bool Musters(EntityUid mob, WGCrewComponent crew, TransformComponent xform, out EntityUid grid)
    {
        grid = xform.GridUid ?? EntityUid.Invalid;
        return grid.IsValid() && (crew.Post?.EntityId ?? grid) == grid && _senses.IsFighting(mob, false)
               && !HasComp<ActorComponent>(mob);
    }

    /// <summary>Works out who on this ship may take what until the next pass.</summary>
    private void Share(EntityUid grid, List<EntityUid> crew, TimeSpan now)
    {
        var repair = _work.RepairOpen(grid);
        var fire = _fire.Burns(grid);
        foreach (var mob in crew)
        {
            var entry = GetEntry(mob);
            var comp = Comp<WGCrewComponent>(mob);
            Lapse(mob, entry, comp, repair, fire, now);
            entry.CanFire = fire && now >= entry.FireSkippedUntil && _fire.MayFight(mob, grid);

            // Held back from bodies by work it could do at all, not only work it is free for this second: a fire
            // fighter between two sprays, or one a shot distracted, goes back to the fire, not to a body.
            var wantsRepair = repair && now >= entry.RepairSkippedUntil && _work.CouldRepair(mob, grid);
            entry.CanRepair = wantsRepair && _work.FreeToRepair(mob);
            var wantsFire = fire && now >= entry.FireSkippedUntil && _fire.CouldFight(mob, grid);
            var wanted = wantsRepair || wantsFire || entry.Kept != WGCrewTask.None;
            // Work reaching it keeps it held: the release below is for work that never does.
            if (_work.OnRepair(mob) || _fire.HasJob(mob))
                entry.BlockedSince = now;
            if (!wanted || now < entry.RescueFreeUntil)
            {
                entry.Blocked = false;
                entry.BlockedSince = null;
                continue;
            }

            // Held back from bodies a while with no work handed to it: the work is not reaching it, so bodies may.
            entry.BlockedSince ??= now;
            if (now - entry.BlockedSince.Value >= comp.TaskKeepTime)
            {
                entry.RescueFreeUntil = now + comp.TaskSkipTime;
                entry.Blocked = false;
                entry.BlockedSince = null;
                continue;
            }

            if (!entry.Blocked && _rescue.Stage(mob) == MobRescueStage.Seek)
                _numob.TraceNote(mob, TraceKind, $"rescue left for {(wantsRepair ? "repair" : "fire")}");
            entry.Blocked = true;
        }

        foreach (var task in Order)
        {
            var open = task == WGCrewTask.Repair ? repair : fire;
            if (!open || Hands(grid, task) > 0 || Kept(crew, task))
                continue;

            EntityUid? best = null;
            var fewest = int.MaxValue;
            foreach (var mob in crew)
            {
                var entry = _entries[mob];
                // One already on a job keeps it: a keep is for a free hand.
                if (entry.Kept != WGCrewTask.None || !(task == WGCrewTask.Repair ? entry.CanRepair : entry.CanFire)
                    || _work.OnRepair(mob) || _fire.HasJob(mob))
                    continue;

                var kinds = (entry.CanRepair ? 1 : 0) + (entry.CanFire ? 1 : 0);
                if (kinds >= fewest)
                    continue;

                best = mob;
                fewest = kinds;
            }

            if (best is not { } chosen)
                continue;

            var kept = _entries[chosen];
            kept.Kept = task;
            kept.KeptAt = now;
            _numob.TraceNote(chosen, TraceKind, $"kept for {task}");
        }
    }

    /// <summary>Ends a keep once it took the work, the work is gone, or it never reached it.</summary>
    private void Lapse(EntityUid mob, Entry entry, WGCrewComponent comp, bool repair, bool fire, TimeSpan now)
    {
        if (entry.Kept == WGCrewTask.None)
            return;

        var task = entry.Kept;
        var taken = task == WGCrewTask.Repair ? _work.OnRepair(mob) : _fire.HasJob(mob);
        var open = task == WGCrewTask.Repair ? repair : fire;
        if (taken || !open)
        {
            entry.Kept = WGCrewTask.None;
            return;
        }

        if (now - entry.KeptAt < comp.TaskKeepTime)
            return;

        entry.Kept = WGCrewTask.None;
        if (task == WGCrewTask.Repair)
            entry.RepairSkippedUntil = now + comp.TaskSkipTime;
        else
            entry.FireSkippedUntil = now + comp.TaskSkipTime;
        _numob.TraceNote(mob, TraceKind, $"gives up {task}, none reached him");
    }

    private int Hands(EntityUid grid, WGCrewTask task)
    {
        return task == WGCrewTask.Repair ? _work.RepairHands(grid) : _fire.Hands(grid);
    }

    private bool Kept(List<EntityUid> crew, WGCrewTask task)
    {
        foreach (var mob in crew)
        {
            if (_entries[mob].Kept == task)
                return true;
        }

        return false;
    }

    private Entry GetEntry(EntityUid mob)
    {
        if (!_entries.TryGetValue(mob, out var entry))
            _entries[mob] = entry = new Entry();
        return entry;
    }

    private sealed class Entry
    {
        public WGCrewTask Kept;
        public TimeSpan KeptAt;
        public bool CanRepair;
        public bool CanFire;
        public bool Blocked;
        public TimeSpan? BlockedSince;
        public TimeSpan RescueFreeUntil;
        public TimeSpan RepairSkippedUntil;
        public TimeSpan FireSkippedUntil;
    }
}
