using Content.Shared.Body.Components;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceSynth.Software;

/// <summary>Tells which timed actions Batch and Two hands may repeat or run side by side: tool jobs on structures and machines.</summary>
public sealed partial class WGSynthJobSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;

    private readonly HashSet<string> _events = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadJobs();
    }

    /// <summary>
    /// Whether the action is one of the listed jobs. Anything that opens, frees or hurts isn't: nothing done to a person, a door,
    /// a weapon, a locker or a loose item counts, whatever the event.
    /// </summary>
    public bool IsJob(DoAfterArgs job)
    {
        if (!_events.Contains(NameOf(job)) || job.Used == null)
            return false;

        if (job.Target is not { } target)
            return true;

        if (!Exists(target) || HasComp<MobStateComponent>(target) || HasComp<BodyComponent>(target) || HasComp<DoorComponent>(target)
            || HasComp<GunComponent>(target) || HasComp<LockComponent>(target) || HasComp<ItemComponent>(target)
            || IsLocker(target))
            return false;

        var check = new WGSynthJobCheckEvent(job);
        RaiseLocalEvent(target, ref check);
        return !check.Refused;
    }

    private bool IsLocker(EntityUid uid)
    {
        SharedEntityStorageComponent? storage = null;
        return _storage.ResolveStorage(uid, ref storage);
    }

    /// <summary>The class name of the job's event, looking inside a tool's wrapper.</summary>
    public static string NameOf(DoAfterArgs job)
    {
        return (job.Event is SharedToolSystem.ToolDoAfterEvent tool ? tool.WrappedEvent : job.Event).GetType().Name;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGSynthJobsPrototype>())
            LoadJobs();
    }

    private void LoadJobs()
    {
        _events.Clear();
        foreach (var jobs in _prototypes.EnumeratePrototypes<WGSynthJobsPrototype>())
            _events.UnionWith(jobs.Events);
    }
}

/// <summary>Raised on a job's target, for the server to refuse what the event's name alone can't tell, such as taking a wall down.</summary>
[ByRefEvent]
public record struct WGSynthJobCheckEvent(DoAfterArgs Job, bool Refused = false);
