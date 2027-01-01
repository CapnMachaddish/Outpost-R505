using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.Breath;

/// <summary>
/// Counts an Oni's breaths. Feats ask <see cref="Count"/> and pay with <see cref="TrySpend"/>. Only sitting still adds to
/// them.
/// </summary>
public sealed partial class WGOniBreathSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniBreathComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGOniBreathComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Tell(ent);
    }

    /// <summary>How many breaths a body has. Zero for anyone who gathers none.</summary>
    public int Count(EntityUid uid)
    {
        return CompOrNull<WGOniBreathComponent>(uid)?.Count ?? 0;
    }

    /// <summary>Takes this many breaths, or none at all if there are too few. Safe to call for any body.</summary>
    public bool TrySpend(EntityUid uid, int count = 1)
    {
        if (count <= 0 || !TryComp<WGOniBreathComponent>(uid, out var breath) || breath.Count < count)
            return false;

        Set((uid, breath), breath.Count - count);
        return true;
    }

    /// <summary>Adds one, up to as many as they can hold, and puts off when they fade.</summary>
    public bool TryGather(Entity<WGOniBreathComponent> ent)
    {
        if (ent.Comp.Count >= ent.Comp.Max)
            return false;

        ent.Comp.FadesAt = _timing.CurTime + ent.Comp.FadeTime;
        Set(ent, ent.Comp.Count + 1);
        return true;
    }

    /// <summary>Loses all of them.</summary>
    public void Clear(Entity<WGOniBreathComponent> ent)
    {
        Set(ent, 0);
    }

    /// <summary>Whether enough time has passed since the last one let go in a fight.</summary>
    public bool CanRelease(Entity<WGOniBreathComponent> ent)
    {
        return ent.Comp.Count > 0 && _timing.CurTime >= ent.Comp.NextRelease;
    }

    /// <summary>Spends one in a fight, and starts the wait for the next.</summary>
    public bool TryRelease(Entity<WGOniBreathComponent> ent)
    {
        if (!CanRelease(ent) || !TrySpend(ent))
            return false;

        ent.Comp.NextRelease = _timing.CurTime + ent.Comp.ReleaseGap;
        return true;
    }

    /// <summary>Has no hit break their next heavy blow.</summary>
    public void Steady(Entity<WGOniBreathComponent> ent)
    {
        ent.Comp.SteadyUntil = _timing.CurTime + ent.Comp.SteadyTime;
        Dirty(ent);
    }

    /// <summary>Whether a breath is behind this body's next heavy blow.</summary>
    public bool IsSteady(EntityUid uid)
    {
        return TryComp<WGOniBreathComponent>(uid, out var breath) && _timing.CurTime < breath.SteadyUntil;
    }

    /// <summary>The steadied blow was made. The next is like any other.</summary>
    public void EndSteady(EntityUid uid)
    {
        if (!TryComp<WGOniBreathComponent>(uid, out var breath) || breath.SteadyUntil <= _timing.CurTime)
            return;

        breath.SteadyUntil = TimeSpan.Zero;
        Dirty(uid, breath);
    }

    /// <summary>Ends the wait between two breaths let go.</summary>
    public void EndWait(Entity<WGOniBreathComponent> ent)
    {
        ent.Comp.NextRelease = TimeSpan.Zero;
    }

    private void Set(Entity<WGOniBreathComponent> ent, int count)
    {
        if (ent.Comp.Count == count)
            return;

        ent.Comp.Count = count;
        Dirty(ent);
        Tell(ent);
    }

    private void Tell(Entity<WGOniBreathComponent> ent)
    {
        var ev = new WGOniBreathChangedEvent(ent.Comp.Count);
        RaiseLocalEvent(ent, ref ev);
    }
}
