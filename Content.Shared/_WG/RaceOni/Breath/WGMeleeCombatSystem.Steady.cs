using Content.Shared._WG.RaceOni.Breath;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>A heavy blow with a breath behind it: a hit doesn't break its windup.</summary>
public sealed partial class WGMeleeCombatSystem
{
    [Dependency] private WGOniBreathSystem _breath = default!;
}
