using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.Challenge;

/// <summary>
/// The arm wrestling itself. The server plays it out from nothing but whether each player is pushing. The client runs the
/// same steps ahead of it, so the grip answers at once.
/// </summary>
public sealed partial class WGArmWrestlingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Half the height of the band.</summary>
    public const float HalfBand = 0.12f;

    /// <summary>How hard a push lifts the grip and how hard it sinks without one, and the drag on both.</summary>
    private const float Push = 2.4f;
    private const float Sink = 2f;
    private const float Drag = 1.6f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<WGArmWrestlePushEvent>(OnPush);
        SubscribeAllEvent<WGArmWrestleYieldEvent>(OnYield);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGArmWrestlingComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.Start || now >= comp.End)
                continue;

            Step(comp, frameTime, (float) (now - comp.Start).TotalSeconds);
            Dirty(uid, comp);
        }
    }

    /// <summary>Where the middle of the band is, some seconds into a game.</summary>
    public static float Band(float seconds, float phase)
    {
        return 0.5f + 0.22f * MathF.Sin(seconds * 0.9f + phase) + 0.12f * MathF.Sin(seconds * 2.1f + phase * 2f);
    }

    private static void Step(WGArmWrestlingComponent comp, float frameTime, float seconds)
    {
        comp.Speed += ((comp.Pushing ? Push : -Sink) - comp.Speed * Drag) * frameTime;
        comp.Grip += comp.Speed * frameTime;
        if (comp.Grip is < 0f or > 1f)
        {
            comp.Grip = Math.Clamp(comp.Grip, 0f, 1f);
            comp.Speed = 0f;
        }

        if (MathF.Abs(comp.Grip - Band(seconds, comp.Phase)) <= HalfBand)
            comp.Score += frameTime;
    }

    /// <summary>Sets one side of a game going.</summary>
    public void Begin(EntityUid uid, EntityUid opponent, TimeSpan start, TimeSpan time, float phase)
    {
        var comp = EnsureComp<WGArmWrestlingComponent>(uid);
        comp.Opponent = opponent;
        comp.Start = start;
        comp.End = start + time;
        comp.Phase = phase;
        Dirty(uid, comp);
    }

    public void SetPushing(Entity<WGArmWrestlingComponent> ent, bool pushing)
    {
        if (ent.Comp.Pushing == pushing)
            return;

        ent.Comp.Pushing = pushing;
        Dirty(ent);
    }

    private void OnPush(WGArmWrestlePushEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGArmWrestlingComponent>(uid, out var comp))
            SetPushing((uid, comp), msg.Pushing);
    }

    private void OnYield(WGArmWrestleYieldEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGArmWrestlingComponent>(uid, out var comp))
            LetGo((uid, comp));
    }

    /// <summary>One side gives up.</summary>
    public void LetGo(Entity<WGArmWrestlingComponent> ent)
    {
        ent.Comp.Yielded = true;
    }
}
