using Content.Shared.Flash;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>Stretches the blindness and the slowdown of a flash that lands on abyssal eyes.</summary>
public sealed partial class WGMoyoAbyssalSightSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    private const string Flashed = "Flashed";
    private const string Slowed = "SlowedDown";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoAbyssalSightComponent, AfterFlashedEvent>(OnFlashed);
    }

    private void OnFlashed(Entity<WGMoyoAbyssalSightComponent> ent, ref AfterFlashedEvent args)
    {
        // The event also reaches the one who used the flash.
        if (args.Target != ent.Owner || ent.Comp.FlashMultiplier <= 1f)
            return;

        if (!TryComp(ent, out StatusEffectsComponent? status) ||
            !_status.TryGetTime(ent, Flashed, out var flashed, status))
            return;

        // Only a flash that set a new end is fresh time to stretch. A shorter one than what was left leaves the end
        // alone, and the event comes a second time when the body flashed itself; either would compound the stretch.
        var end = flashed.Value.Item2;
        if (end <= ent.Comp.ExtendedUntil)
            return;

        var left = end - _timing.CurTime;
        if (left <= TimeSpan.Zero)
            return;

        var extra = left * (ent.Comp.FlashMultiplier - 1f);
        ent.Comp.ExtendedUntil = end + extra;
        _status.TryAddTime(ent, Flashed, extra, status);
        _status.TryAddTime(ent, Slowed, extra, status);
        _popup.PopupEntity(Loc.GetString("wg-moyo-flash-dazzled"), ent, ent, PopupType.MediumCaution);
    }
}
