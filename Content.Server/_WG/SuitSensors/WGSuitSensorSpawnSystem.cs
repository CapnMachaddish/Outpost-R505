using Content.Server.Medical.SuitSensors;
using Content.Shared._WG.SuitSensors;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;

namespace Content.Server._WG.SuitSensors;

/// <summary>Sets a spawning player's suit sensors to the mode they chose (<see cref="WGSuitSensorCVars.AtSpawn"/>).</summary>
public sealed partial class WGSuitSensorSpawnSystem : EntitySystem
{
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SuitSensorSystem _sensors = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
    }

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        int setting;
        try
        {
            setting = _netCfg.GetClientCVar(args.Player.Channel, WGSuitSensorCVars.AtSpawn);
        }
        catch (InvalidCastException)
        {
            // A client can send a value of the wrong type.
            return;
        }

        Apply(args.Mob, setting);
    }

    /// <summary>
    /// Sets every sensor a body wears to the chosen mode. Locked sensors, such as a prisoner's, stay as they are, since
    /// their wearer couldn't change them either.
    /// </summary>
    public void Apply(EntityUid body, int setting)
    {
        if (WGSuitSensorCVars.ModeFor(setting) is not { } mode
            || !_inventory.TryGetContainerSlotEnumerator(body, out var worn))
            return;

        while (worn.NextItem(out var item))
        {
            if (TryComp<SuitSensorComponent>(item, out var sensor) && !sensor.ControlsLocked)
                _sensors.SetSensor((item, sensor), mode);
        }
    }
}
