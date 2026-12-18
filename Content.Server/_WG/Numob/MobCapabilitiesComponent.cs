namespace Content.Server._WG.Numob;

/// <summary>
/// The work a mob can do, by skill name and level: one vocabulary that work posts (<see cref="MobWorkPostComponent.Skill"/>)
/// and crew job eligibility both read, so a mob with the skill can cover for a missing specialist. A crew role is a
/// preset that grants some. Combat proficiency is not a capability; it stays with the crew skill tiers.
/// </summary>
[RegisterComponent]
public sealed partial class MobCapabilitiesComponent : Component
{
    /// <summary>Skill levels by name; 1 is able, higher is better.</summary>
    [DataField]
    public Dictionary<string, int> Skills = new();
}

/// <summary>Reads <see cref="MobCapabilitiesComponent"/>.</summary>
public sealed class MobCapabilitiesSystem : EntitySystem
{
    /// <summary>The mob's level in the skill; zero without it.</summary>
    public int Level(EntityUid mob, string skill)
    {
        return TryComp<MobCapabilitiesComponent>(mob, out var caps) ? caps.Skills.GetValueOrDefault(skill) : 0;
    }

    /// <summary>Whether the mob has the skill at the level or better. An empty skill is anyone's.</summary>
    public bool Has(EntityUid mob, string skill, int level = 1)
    {
        return skill.Length == 0 || Level(mob, skill) >= Math.Max(1, level);
    }

    /// <summary>Gives the mob the skill at the level, keeping a higher level it already has.</summary>
    public void Grant(EntityUid mob, string skill, int level = 1)
    {
        var caps = EnsureComp<MobCapabilitiesComponent>(mob);
        if (caps.Skills.GetValueOrDefault(skill) < level)
            caps.Skills[skill] = level;
    }
}
