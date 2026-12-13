using Robust.Shared.GameStates;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// Per-item or per-body melee numbers: a greatsword's longer windup, a dagger's cheaper swing, a shield's wider guard,
/// a species' slower breath. Applied when the item is the weapon a number is read for, or, with
/// <see cref="Offhand"/>, whenever it's held. On a body, applied to every number read for it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMeleeStatModifiersComponent : Component
{
    /// <summary>Multiplies a stat, before <see cref="Add"/>.</summary>
    [DataField]
    public Dictionary<WGMeleeStat, float> Multiply = new();

    /// <summary>Added to a stat, after <see cref="Multiply"/>.</summary>
    [DataField]
    public Dictionary<WGMeleeStat, float> Add = new();

    /// <summary>Also applies while held in another hand than the one swinging.</summary>
    [DataField]
    public bool Offhand;

    public float Apply(WGMeleeStat stat, float value)
    {
        if (Multiply.TryGetValue(stat, out var factor))
            value *= factor;
        if (Add.TryGetValue(stat, out var bonus))
            value += bonus;
        return value;
    }
}
