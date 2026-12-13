using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>A status icon over a fighter's head for a melee state: exposed, vulnerable or a riposte ready.</summary>
[Prototype("wgMeleeIcon")]
public sealed partial class WGMeleeIconPrototype : StatusIconPrototype;
