using System.Linq;
using Content.Shared._WG.GroundCover;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared._WG.Weapons;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Content.Shared.Prying.Systems;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>
/// The wear on kitbashed tools. Every timed job that is finished with one counts as a use, whatever system started it, and
/// takes as long as the tool is slow. A rigged tool also falls to bits some time after it was made, so work without a timer
/// doesn't make it last.
/// </summary>
public sealed partial class WGKitbashSystem
{
    /// <summary>How often old tools are looked for.</summary>
    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(1);

    private TimeSpan _nextSweep;

    private void InitializeWear()
    {
        SubscribeLocalEvent<DoAfterComponent, WGDoAfterStartedEvent>(OnJobStarted);
        SubscribeLocalEvent<DoAfterComponent, WGDoAfterEndedEvent>(OnJobEnded);
    }

    /// <summary>The kitbashed tool a job is done with. Tying a tool to another isn't work for it.</summary>
    private EntityUid? ToolOf(DoAfterArgs job)
    {
        return job.Used is { } used && job.Event is not WGLashToolsDoAfterEvent && !TerminatingOrDeleted(used)
               && !EntityManager.IsQueuedForDeletion(used) && (HasComp<WGRiggedToolComponent>(used) || HasComp<WGLashedToolComponent>(used))
            ? used
            : null;
    }

    /// <summary>The jobs whose length already goes by the speed of the tool.</summary>
    private static bool MindsSpeed(DoAfterEvent job)
    {
        return job is SharedToolSystem.ToolDoAfterEvent or DoorPryDoAfterEvent or WGCutIceEvent or WGIceBreakDoAfterEvent
            or WGShipGunFreedDoAfterEvent;
    }

    private void OnJobStarted(Entity<DoAfterComponent> ent, ref WGDoAfterStartedEvent args)
    {
        var job = args.Job.Args;
        if (!MindsSpeed(job.Event) && ToolOf(job) is { } used && TryComp<ToolComponent>(used, out var tool))
            job.Delay /= Math.Clamp(tool.SpeedModifier, 0.05f, 1f);
    }

    private void OnJobEnded(Entity<DoAfterComponent> ent, ref WGDoAfterEndedEvent args)
    {
        if (args.Job.Cancelled || ToolOf(args.Job.Args) is not { } used)
            return;

        _quirks.ActUp(used, ent);
        if (TryComp<WGRiggedToolComponent>(used, out var rigged))
            Wear((used, rigged), ent);
        else if (TryComp<WGLashedToolComponent>(used, out var lashed) && _lashed.Pointing((used, lashed)) is { } half
                 && TryComp<WGRiggedToolComponent>(half, out var riggedHalf))
            Wear((half, riggedHalf), ent);
    }

    /// <summary>Takes one use off a rigged tool, which falls to bits with the last.</summary>
    private void Wear(Entity<WGRiggedToolComponent> ent, EntityUid user)
    {
        if (ent.Comp.Uses <= 0)
            return;

        ent.Comp.Uses--;
        if (ent.Comp.Uses == 0)
            FallToBits(ent, user);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextSweep)
            return;

        _nextSweep = _timing.CurTime + SweepEvery;

        // Nothing in null space: a deposit box is there while it is being stored.
        var old = new List<Entity<WGRiggedToolComponent>>();
        var rigged = EntityQueryEnumerator<WGRiggedToolComponent, TransformComponent>();
        while (rigged.MoveNext(out var uid, out var tool, out var xform))
        {
            if (tool.FallsApartAt == TimeSpan.Zero)
                tool.FallsApartAt = _timing.CurTime + tool.Life;
            else if (tool.FallsApartAt <= _timing.CurTime && xform.MapID != MapId.Nullspace)
                old.Add((uid, tool));
        }

        foreach (var tool in old)
        {
            if (!EntityManager.IsQueuedForDeletion(tool))
                FallToBits(tool, HolderOf(tool));
        }

        // A lashed tool that lost one of its two in some other way has no use.
        var halved = new List<EntityUid>();
        var lashed = EntityQueryEnumerator<WGLashedToolComponent, TransformComponent>();
        while (lashed.MoveNext(out var uid, out var tool, out var xform))
        {
            var front = _lashed.Pointing((uid, tool)) != null;
            var back = _lashed.Pointing((uid, tool), true) != null;
            if (front != back && xform.MapID != MapId.Nullspace && !EntityManager.IsQueuedForDeletion(uid))
                halved.Add(uid);
        }

        foreach (var uid in halved)
        {
            ComeApart(uid, HolderOf(uid), null);
        }
    }

    /// <summary>Whoever holds a tool, or the lashed tool it is in.</summary>
    private EntityUid? HolderOf(EntityUid tool)
    {
        if (!_containers.TryGetContainingContainer(tool, out var container))
            return null;

        if (HasComp<WGLashedToolComponent>(container.Owner))
            return HolderOf(container.Owner);

        return _hands.IsHolding(container.Owner, tool) ? container.Owner : null;
    }

    /// <summary>Ends a rigged tool. One that is lashed to another takes the lashing with it, and the other tool drops.</summary>
    private void FallToBits(Entity<WGRiggedToolComponent> ent, EntityUid? user)
    {
        if (_containers.TryGetContainingContainer(ent.Owner, out var container) && HasComp<WGLashedToolComponent>(container.Owner))
            ComeApart(container.Owner, user, null);

        var here = _transform.GetMoverCoordinates(ent);
        var broke = Loc.GetString("wg-rigged-broke", ("tool", ent.Owner));
        if (user is { } holder)
            _popup.PopupEntity(broke, holder, PopupType.Medium);
        else
            _popup.PopupCoordinates(broke, here, PopupType.Medium);

        _audio.PlayPvs(ent.Comp.BreakSound, here);
        LetGo(ent, user);
        GiveBackScraps(ent, null);
        QueueDel(ent);
    }

    /// <summary>
    /// Turns out the rubbish a rigged tool was made of. Once it has been used, one piece is ruined, so taking a worn tool
    /// apart and rigging it again always costs fresh rubbish. An old one is worn too.
    /// </summary>
    private void GiveBackScraps(Entity<WGRiggedToolComponent> ent, EntityUid? user)
    {
        if (!_containers.TryGetContainer(ent, WGRiggedToolComponent.Scraps, out var container))
            return;

        var pieces = container.ContainedEntities.ToList();
        var old = ent.Comp.FallsApartAt != TimeSpan.Zero && ent.Comp.FallsApartAt <= _timing.CurTime;
        if ((old || ent.Comp.Uses < ent.Comp.MaxUses) && pieces.Count > 0)
            pieces.RemoveAt(pieces.Count - 1);

        foreach (var piece in pieces)
        {
            TurnOut(ent, piece, container, user);
        }
    }

    /// <summary>
    /// Ends a lashed tool and turns out both tools and what tied them, as they went in: into the hands of
    /// <paramref name="to"/>, or else where it was.
    /// </summary>
    private void ComeApart(EntityUid tool, EntityUid? holder, EntityUid? to)
    {
        LetGo(tool, holder);
        GiveBackAll(tool, to);
        QueueDel(tool);
    }
}
