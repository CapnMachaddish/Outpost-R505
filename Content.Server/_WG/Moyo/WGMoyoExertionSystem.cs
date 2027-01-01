using Content.Server.Atmos.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Moyo;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Makes a Moyo pay for running. Where the heat can leave, it leaves as steam and costs water, or nothing in cold
/// air; where it cannot, it goes into the body.
/// </summary>
public sealed partial class WGMoyoExertionSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGMoyoCoolingFieldSystem _coolingField = default!;
    [Dependency] private WGMoyoWaterFeedSystem _waterFeed = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Under this many moles the tile is vacuum: the steam sublimes, and no air is there to be too hot.</summary>
    private const float VacuumMoles = 0.5f;

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;

        var query = EntityQueryEnumerator<WGMoyoExertionComponent, InputMoverComponent>();
        while (query.MoveNext(out var uid, out var exertion, out var mover))
        {
            exertion.Exerting = IsRunning(uid, mover);
            if (exertion.Exerting)
                Exert((uid, exertion), seconds);
        }
    }

    /// <summary>Running on its own legs: a held direction at sprint, on something with gravity, alive and free to move.</summary>
    private bool IsRunning(EntityUid uid, InputMoverComponent mover)
    {
        return mover.CanMove && mover.Sprinting &&
               (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None &&
               !HasComp<RelayInputMoverComponent>(uid) &&
               _mobState.IsAlive(uid) &&
               !_gravity.IsWeightless(uid);
    }

    /// <summary>Applies this many seconds of running to the body.</summary>
    public void Exert(Entity<WGMoyoExertionComponent> ent, float seconds)
    {
        var (water, watts) = GetCost(ent);
        if (water > 0f && TryComp(ent, out ThirstComponent? thirst))
            _thirst.ModifyThirst(ent, thirst, -water * seconds);

        if (watts > 0f)
            _temperature.ChangeHeat(ent, watts * seconds, ignoreHeatResistance: true);
    }

    /// <summary>What a second of running costs the body here: thirst where its heat can leave, or that heat in joules.</summary>
    public (float Water, float Watts) GetCost(Entity<WGMoyoExertionComponent> ent)
    {
        if (!TryComp(ent, out TemperatureComponent? temperature))
            return (0f, 0f);

        if (TryComp(ent, out ThirstComponent? thirst) &&
            thirst.CurrentThirst > thirst.ThirstThresholds[ThirstThreshold.Parched] &&
            CanShed(ent, temperature, out var free))
            return (free ? 0f : ent.Comp.ThirstPerSecond, 0f);

        return (0f, ent.Comp.SprintWatts);
    }

    /// <summary>
    /// Whether the heat of running can leave the body, and whether the air is cold enough to take it without steam.
    /// A sealed membrane sheds into vacuum, a suit's water carries the heat off anywhere and a cooling field is cold air
    /// to steam into; otherwise what the body wears has to let heat through, and the air must not be hotter than the
    /// skin.
    /// </summary>
    private bool CanShed(Entity<WGMoyoExertionComponent> ent, TemperatureComponent temperature, out bool free)
    {
        free = false;
        if (TryComp(ent, out WGSealedMembraneComponent? membrane) && membrane.Sealed || _waterFeed.IsCooled(ent) ||
            _coolingField.IsCooled(ent))
            return true;

        // The same probe the vent reads: a hardsuit and helmet let a thousandth through.
        var probe = new ModifyChangedTemperatureEvent(-1f);
        RaiseLocalEvent(ent, probe);
        if (Math.Clamp(-probe.TemperatureDelta, 0f, 1f) < ent.Comp.OpenShare)
            return false;

        if (_atmosphere.GetContainingMixture(ent.Owner) is not { } air || air.TotalMoles < VacuumMoles)
            return true;

        free = air.Temperature <= ent.Comp.FreeBelow;
        return air.Temperature < temperature.CurrentTemperature;
    }
}
