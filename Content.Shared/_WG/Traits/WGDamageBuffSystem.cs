using Content.Shared.Damage.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Traits;

/// <summary>
/// Adds the modifiers of a damage buff that a trait or an implant gives to the one a mob already has, and takes them
/// off again. A mob holds one <see cref="DamageProtectionBuffComponent"/>, so the second used to be dropped whole, and
/// losing either took both.
/// </summary>
public sealed class WGDamageBuffSystem : EntitySystem
{
    /// <summary>Merges the damage buff in a set of components, if it has one, into the mob's own.</summary>
    public bool Merge(EntityUid mob, ComponentRegistry components)
    {
        var merged = false;
        foreach (var entry in components.Values)
        {
            merged |= Merge(mob, entry.Component);
        }

        return merged;
    }

    /// <summary>
    /// Adds the modifiers the mob's buff doesn't have yet. Returns whether any were added: false for another component,
    /// and for a mob with no buff, which takes the component itself.
    /// </summary>
    public bool Merge(EntityUid mob, IComponent given)
    {
        if (given is not DamageProtectionBuffComponent source || !TryComp<DamageProtectionBuffComponent>(mob, out var buff))
            return false;

        var merged = false;
        foreach (var (key, modifier) in source.Modifiers)
        {
            merged |= buff.Modifiers.TryAdd(key, modifier);
        }

        return merged;
    }

    /// <summary>
    /// Takes a given damage buff's modifiers off the mob's, and the component with the last of them. Returns false for
    /// any other component, which its giver removes itself.
    /// </summary>
    public bool Unmerge(EntityUid mob, IComponent given)
    {
        if (given is not DamageProtectionBuffComponent source)
            return false;

        if (!TryComp<DamageProtectionBuffComponent>(mob, out var buff))
            return true;

        foreach (var key in source.Modifiers.Keys)
        {
            buff.Modifiers.Remove(key);
        }

        if (buff.Modifiers.Count == 0)
            RemComp(mob, buff);
        return true;
    }
}
