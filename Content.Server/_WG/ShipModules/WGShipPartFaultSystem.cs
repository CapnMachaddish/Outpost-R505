using System.Numerics;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>Cuts a ship's gun or thruster out for a few seconds, sparking, then brings it back.</summary>
public sealed partial class WGShipPartFaultSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ThrusterSystem _thruster = default!;

    private static readonly EntProtoId Sparks = "WGEffectShieldGunLock";

    /// <summary>Cuts a part out; a gun can't fire and a thruster is off until <paramref name="time"/> has passed.</summary>
    public void Fault(EntityUid part, TimeSpan time)
    {
        EnsureComp<WGShipPartFaultComponent>(part).Until = _timing.CurTime + time;
        if (TryComp<ThrusterComponent>(part, out var thruster))
            _thruster.DisableThruster(part, thruster);

        var sparks = SpawnAttachedTo(Sparks, new EntityCoordinates(part, Vector2.Zero));
        EnsureComp<TimedDespawnComponent>(sparks).Lifetime = (float) time.TotalSeconds;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGShipPartFaultComponent>();
        while (query.MoveNext(out var part, out var fault))
        {
            if (now < fault.Until)
                continue;

            // Removed at once: a thruster with the fault still on it can't be switched back on.
            RemComp<WGShipPartFaultComponent>(part);
            if (TryComp<ThrusterComponent>(part, out var thruster) && _thruster.CanEnable(part, thruster))
                _thruster.EnableThruster(part, thruster);
        }
    }
}

/// <summary>On a ship's gun or thruster that cut out.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipPartFaultComponent : Component
{
    /// <summary>When it works again.</summary>
    [ViewVariables]
    public TimeSpan Until;
}
