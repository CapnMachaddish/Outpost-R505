namespace Content.Server._WG.Numob;

/// <summary>
/// How a mob throws the grenades it carries (<see cref="MobGrenadeSystem"/>), set by its traits. A mob without it
/// throws, cooks for no time and spares every ally in the blast.
/// </summary>
[RegisterComponent]
public sealed partial class MobGrenadeComponent : Component
{
    /// <summary>Whether the mob throws grenades at all.</summary>
    [DataField]
    public bool Enabled = true;

    /// <summary>Seconds it holds an armed grenade before letting go, cut short so the rules' fuse is left when it lands.</summary>
    [DataField]
    public float CookTime;

    /// <summary>Optional trait overrides for the tree's timing in seconds.</summary>
    [DataField] public float? MinUnseen;
    [DataField] public float? GroupCooldown;

    /// <summary>
    /// Whether an ally already down holds a throw back. Off, a hostile standing over a fallen ally is not safe from
    /// every grenade; a player's body is always spared.
    /// </summary>
    [DataField]
    public bool SpareDowned = true;

    /// <summary>Whether it only throws with a weapon in hand or in a draw slot, so an unarmed mob does not start a fight with one.</summary>
    [DataField]
    public bool NeedsWeapon;
}
