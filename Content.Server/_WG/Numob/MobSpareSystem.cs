using Content.Server._WG.NpcIntents;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>A numob that spared a downed target fights it again once the target is back on its feet.</summary>
public sealed partial class MobSpareSystem : EntitySystem
{
    /// <summary>How often the spared targets are looked at.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGNpcIntentSystem _intents = default!;

    private readonly List<EntityUid> _recovered = new();
    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;

        var query = EntityQueryEnumerator<MobSensesComponent, WGNpcIntentComponent>();
        while (query.MoveNext(out var uid, out var senses, out var intent))
        {
            if (!senses.ResumesOnRecovered)
                continue;

            if (intent.Cooldowns.Count == 0)
            {
                senses.SparedDown.Clear();
                continue;
            }

            // Only a target spared for being down counts, not one that was lost or warned off.
            _recovered.Clear();
            foreach (var target in intent.Cooldowns.Keys)
            {
                if (_intents.IsDowned(target))
                    senses.SparedDown.Add(target);
                else if (senses.SparedDown.Contains(target))
                    _recovered.Add(target);
            }

            senses.SparedDown.IntersectWith(intent.Cooldowns.Keys);

            foreach (var target in _recovered)
            {
                senses.SparedDown.Remove(target);
                _intents.Provoked(uid, target);
            }
        }
    }
}
