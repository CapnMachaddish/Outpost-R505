using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Components;

/// <summary>
/// A crewman posted where its ship has no air: it is spawned in this pressure kit, and the tank it wears never runs
/// down while it does.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrewVoidKitComponent : Component
{
    /// <summary>The suit, helmet, mask and tank put on it, replacing whatever its loadout had in those slots.</summary>
    [DataField]
    public ProtoId<StartingGearPrototype> Gear = "WGCrewVoidKitGear";

    /// <summary>The pressure, in kPa, the worn tank is kept topped up to.</summary>
    [DataField]
    public float TankPressure = 1000f;
}
