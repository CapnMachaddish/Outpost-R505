using Robust.Shared.Configuration;

namespace Content.Shared._WG.HoldToAttack;

/// <summary>The hold to attack option.</summary>
[CVarDefs]
public sealed class WGHoldToAttackCVars
{
    /// <summary>Whether holding the attack button repeats light swings and semi-automatic shots.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.hold_to_attack", false, CVar.ARCHIVE | CVar.CLIENTONLY);
}
