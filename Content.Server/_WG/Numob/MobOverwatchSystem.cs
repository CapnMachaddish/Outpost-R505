using Content.Shared.Interaction;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Overwatch: a mob that knows of a hostile it may not go after (held by its rules or by its squad's hunters) keeps
/// its weapon up and covers the way the hostile would come, until it can fight it, no longer holds it, or has covered
/// it unseen past <see cref="MobOverwatchComponent.Limit"/>. Run by <c>MobOverwatchOperator</c>. Not to be confused
/// with <see cref="MobSensesSystem.Brace"/>, which only sharpens a mob's senses after a report.
/// </summary>
public sealed partial class MobOverwatchSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NumobSystem _ai = default!;

    /// <summary>Whether the mob may cover the hostile: it covers at all and has not covered it in vain too long.</summary>
    public bool MayCover(EntityUid uid, EntityUid target)
    {
        if (!TryComp<MobOverwatchComponent>(uid, out var comp) || !comp.Enabled)
            return false;
        if (comp.Target != target)
            return true;

        var since = comp.Since;
        if (_senses.GetKnown(uid, target) is { } known && known.LastSeen > since)
            since = known.LastSeen;
        return _timing.CurTime < since + comp.Limit;
    }

    /// <summary>The held hostile the mob would cover now, if any.</summary>
    public EntityUid? PickTarget(EntityUid uid)
    {
        if (!HasComp<MobOverwatchComponent>(uid) || _senses.Sense(uid) is not { } senses)
            return null;

        foreach (var entry in senses.Known)
        {
            if (entry.Held && _senses.IsFighting(entry.Uid) && MayCover(uid, entry.Uid) && Allowed(uid, entry.Uid))
                return entry.Uid;
        }

        return null;
    }

    private bool Allowed(EntityUid uid, EntityUid target)
    {
        var ev = new MobOverwatchAttemptEvent(target);
        RaiseLocalEvent(uid, ref ev);
        return !ev.Cancelled;
    }

    /// <summary>Starts or renews the cover on a hostile, keeping when it started if it is the same one.</summary>
    public void Cover(Entity<MobOverwatchComponent> ent, EntityUid target)
    {
        var now = _timing.CurTime;
        if (ent.Comp.Target != target || now >= ent.Comp.Until + ent.Comp.Memory)
            ent.Comp.Since = now;
        ent.Comp.Target = target;
        ent.Comp.Until = now + ent.Comp.Lease;
    }

    /// <summary>
    /// Renews the cover, facing where the mob thinks the hostile is. False once the mob should stop: numob no longer
    /// holds it, as it can be fought now or is forgotten, or a module forbids it.
    /// </summary>
    public bool Hold(Entity<MobOverwatchComponent> ent, EntityUid target)
    {
        var now = _timing.CurTime;
        var known = _senses.GetKnown(ent, target);
        if (now >= ent.Comp.NextCheck)
        {
            ent.Comp.NextCheck = now + ent.Comp.CheckGap;
            if (known is not { Held: true } || !Allowed(ent, target))
                return false;
        }

        Cover(ent, target);
        // The remembered spot, not the hostile's real one, so an unseen hostile isn't tracked through walls.
        if (known != null && _ai.ToMap(known.Position) is var position && position.MapId != MapId.Nullspace)
            _ai.FaceTo(ent, position.Position);
        return true;
    }

    /// <summary>The hostile the mob is covering right now, if any.</summary>
    public EntityUid? Covering(EntityUid uid)
    {
        return TryComp<MobOverwatchComponent>(uid, out var comp) && comp.Target != null && _timing.CurTime < comp.Until
            ? comp.Target
            : null;
    }
}
