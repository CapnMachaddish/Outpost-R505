using Content.Shared._WG.RaceSkrell.Circle;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.Circle;

/// <inheritdoc/>
public sealed partial class WGSkrellStaggerSystem : SharedWGSkrellStaggerSystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Slows someone to this share of their speed. A second time only starts the clock again.</summary>
    public void Stagger(EntityUid uid, float speed, TimeSpan time)
    {
        var stagger = EnsureComp<WGSkrellStaggerComponent>(uid);
        stagger.Speed = speed;
        stagger.Until = _timing.CurTime + time;
        Dirty(uid, stagger);
        Movement.RefreshMovementSpeedModifiers(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSkrellStaggerComponent>();
        while (query.MoveNext(out var uid, out var stagger))
        {
            if (now >= stagger.Until)
                RemCompDeferred<WGSkrellStaggerComponent>(uid);
        }
    }
}
