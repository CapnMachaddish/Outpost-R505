using Content.Server._WG.StationProtection;
using Content.Server.NPC.HTN;
using Content.Shared._Mono;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Doors.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.VendingMachines;

namespace Content.Server._WG.ShipRepair;

/// <summary>
/// Protects a part rebuilt from a station's own blueprint the way GridGodMode and GridRaider protected the original at
/// map init. Anything else built there stays unprotected.
/// </summary>
public sealed partial class WGRebuildProtectionSystem : EntitySystem
{
    [Dependency] private WGStationProtectionSystem _protection = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipPartRebuiltEvent>(OnRebuilt);
    }

    private void OnRebuilt(ref WGShipPartRebuiltEvent args)
    {
        var part = args.Part;
        if (Transform(part).GridUid is not { } grid)
            return;

        // GridGodMode leaves out what an NPC runs, such as a turret or a shuttle console, and so does this.
        if (TryComp<GridGodModeComponent>(grid, out var god) && !HasComp<HTNComponent>(part) && !HasComp<MobStateComponent>(part)
            && _protection.GiveGodmode(part))
            god.ProtectedEntities.Add(part);

        if (!TryComp<GridRaiderComponent>(grid, out var raider))
            return;

        // As GridRaider does it: doors can't be hacked or taken apart, vendors can't be taken apart.
        var door = raider.ProtectDoors && HasComp<DoorComponent>(part);
        if (!door && !(raider.ProtectVendingMachines && HasComp<VendingMachineComponent>(part)))
            return;

        _protection.GiveHardening(part, noHack: door, noDeconstruct: true);
        raider.ProtectedEntities.Add(part);
    }
}
