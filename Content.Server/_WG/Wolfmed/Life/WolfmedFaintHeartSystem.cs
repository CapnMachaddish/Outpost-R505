using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfmed.Life;

/// <summary>
/// Stops the heart of a body with <see cref="WolfmedFaintHeartComponent"/> that pain has held Downed or fainted for long
/// enough. Getting up, or painkillers that lift the pain, start the count again; a shock's grace holds it.
/// </summary>
public sealed partial class WolfmedFaintHeartSystem : EntitySystem
{
    private const WolfmedCauseFlags PainFlags = WolfmedCauseFlags.Pain | WolfmedCauseFlags.PainFaint;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;

    private TimeSpan _nextTick;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TimeSpan.FromSeconds(1);

        // Only characters with the trait have the component.
        var query = EntityQueryEnumerator<WolfmedFaintHeartComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            Tick((uid, comp), 1f);
        }
    }

    /// <summary>Counts <paramref name="seconds"/> more of pain against one body.</summary>
    public void Tick(Entity<WolfmedFaintHeartComponent> body, float seconds)
    {
        if (!DownFromPain(body))
        {
            body.Comp.PainSeconds = 0f;
            return;
        }

        if (_life.InPostShockGrace(body))
            return;

        var before = body.Comp.PainSeconds;
        body.Comp.PainSeconds += seconds;

        if (body.Comp.PainSeconds >= body.Comp.StopAfter)
        {
            body.Comp.PainSeconds = 0f;
            _life.StartArrest(body, WolfmedHeartAttackSmiteSystem.Cause);
        }
        else if (before < body.Comp.WarnAfter && body.Comp.PainSeconds >= body.Comp.WarnAfter)
        {
            _popup.PopupEntity(Loc.GetString("wolfmed-faint-heart-warning"), body, body, PopupType.LargeCaution);
        }
    }

    private bool DownFromPain(EntityUid body) =>
        TryComp(body, out WolfmedConsciousnessComponent? consciousness) &&
        consciousness.State != WolfmedConsciousness.Up &&
        ((WolfmedCauses.Flag(consciousness.Cause) | consciousness.Blockers) & PainFlags) != 0 &&
        !_mobState.IsDead(body) && !_life.InArrest(body);
}
