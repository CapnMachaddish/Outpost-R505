using Content.Shared._WG.Gags;

namespace Content.Shared._WG.MeleeCombat;

public sealed partial class WGMeleeCombatSystem
{
    /// <summary>A weapon's glow, its first recolourable colour, if its melee marks take it.</summary>
    public bool TryGlowColor(EntityUid weapon, out Color color)
    {
        color = Color.White;
        if (!HasComp<WGMeleeTintFromGagsComponent>(weapon)
            || !TryComp<WGGagsComponent>(weapon, out var gags)
            || gags.Colors.Count == 0)
        {
            return false;
        }

        color = gags.Colors[0];
        return true;
    }

    /// <summary>The colour a weapon's melee marks draw in for a mode: its glow if it has one, else the mode's.</summary>
    public Color DisplayColor(EntityUid weapon, WGMeleeModePrototype mode)
    {
        return TryGlowColor(weapon, out var glow) ? glow : mode.Color;
    }
}
