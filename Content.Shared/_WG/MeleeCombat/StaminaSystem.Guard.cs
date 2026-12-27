using Content.Shared._WG.MeleeCombat;

namespace Content.Shared.Damage.Systems;

public sealed partial class StaminaSystem
{
    [Dependency] private WGMeleeCombatSystem _wgMeleeCombat = default!;
}
