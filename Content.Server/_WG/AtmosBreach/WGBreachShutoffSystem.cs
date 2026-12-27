using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos.Piping.Components;
using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Server._WG.AtmosBreach;

/// <summary>Watches devices shut off for feeding a breached room, and has atmos start them again once it is sealed.</summary>
public sealed partial class WGBreachShutoffSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBreachShutoffComponent, AtmosDeviceEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<WGBreachShutoffComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _atmos.WGCheckBreaches();
    }

    /// <summary>Re-anchoring a device puts it back in the atmos loop, so it is running again.</summary>
    private void OnEnabled(Entity<WGBreachShutoffComponent> ent, ref AtmosDeviceEnabledEvent args)
    {
        RemCompDeferred<WGBreachShutoffComponent>(ent);
    }

    private void OnExamined(Entity<WGBreachShutoffComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-atmos-breach-shutoff-examine"));
    }
}
