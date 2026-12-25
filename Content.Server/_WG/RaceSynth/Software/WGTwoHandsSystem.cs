using System.Linq;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared.DoAfter;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>Slows both jobs while a Synth running Two hands has one in each hand. What keeps the first going is WGTwoHandsKeepSystem.</summary>
public sealed partial class WGTwoHandsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private WGSynthJobSystem _jobs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTwoHandsComponent, WGDoAfterStartedEvent>(OnStarted);
        SubscribeLocalEvent<WGTwoHandsComponent, WGDoAfterEndedEvent>(OnEnded);
        SubscribeLocalEvent<WGTwoHandsComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStarted(Entity<WGTwoHandsComponent> ent, ref WGDoAfterStartedEvent args)
    {
        if (!_jobs.IsJob(args.Job.Args))
            return;

        ent.Comp.Lengths[args.Job.Index] = args.Job.Args.Delay;
        Refresh(ent);
    }

    private void OnEnded(Entity<WGTwoHandsComponent> ent, ref WGDoAfterEndedEvent args)
    {
        var job = args.Job;
        if (!ent.Comp.Lengths.TryGetValue(job.Index, out var length))
            return;

        // One that goes round again starts over at its whole length.
        if (!job.Cancelled && job.Args.Event.Repeat)
        {
            _doAfter.WgSetDelay(job, ent.Comp.Slowed.Contains(job.Index) ? length * ent.Comp.Multiplier : length);
            return;
        }

        ent.Comp.Lengths.Remove(job.Index);
        ent.Comp.Slowed.Remove(job.Index);
        Refresh(ent);
    }

    /// <summary>With the program closed, what is left of a job goes on at its own speed.</summary>
    private void OnShutdown(Entity<WGTwoHandsComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<DoAfterComponent>(ent, out var doAfters))
            return;

        foreach (var index in ent.Comp.Slowed)
        {
            if (doAfters.DoAfters.TryGetValue(index, out var job))
                Stretch(job, 1f / ent.Comp.Multiplier);
        }

        ent.Comp.Slowed.Clear();
        Dirty(ent, doAfters);
    }

    /// <summary>Slows every running job while there is one in each hand, and lets the last go on at its own speed.</summary>
    private void Refresh(Entity<WGTwoHandsComponent> ent)
    {
        if (!TryComp<DoAfterComponent>(ent, out var doAfters))
            return;

        var running = doAfters.DoAfters.Values.Where(job => !job.Cancelled && !job.Completed && ent.Comp.Lengths.ContainsKey(job.Index)).ToList();
        var both = running.Where(job => job.InitialHand != null).Select(job => job.InitialHand).Distinct().Count() > 1;
        var changed = false;
        foreach (var job in running)
        {
            if (both == ent.Comp.Slowed.Contains(job.Index))
                continue;

            changed = true;
            Stretch(job, both ? ent.Comp.Multiplier : 1f / ent.Comp.Multiplier);
            if (both)
                ent.Comp.Slowed.Add(job.Index);
            else
                ent.Comp.Slowed.Remove(job.Index);
        }

        if (changed)
            Dirty(ent, doAfters);
    }

    private void Stretch(Content.Shared.DoAfter.DoAfter job, float by)
    {
        var elapsed = _timing.CurTime - job.StartTime;
        var delay = job.Args.Delay;
        if (elapsed < delay)
            _doAfter.WgSetDelay(job, elapsed + (delay - elapsed) * by);
    }
}
