using Content.Shared._Goobstation.Weapons.AmmoSelector;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Weapons;

/// <summary>A single-use fabrication program for a Lawbringer.</summary>
[RegisterComponent]
public sealed partial class WGLawbringerUpgradeComponent : Component
{
    /// <summary>The ammunition added to this pistol's selector.</summary>
    [DataField(required: true)]
    public ProtoId<SelectableAmmoPrototype> Mode;
}
