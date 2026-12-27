using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew;

/// <summary>
/// What a crew skill level means in numbers and in tactics. NPC crew are meant to lose to a player of equal kit who
/// moves and spends ammunition: their handicaps are the ones a player can see (missed shots and softer hits; they
/// fire the moment a gun is up), and how much they can take is left to the armour they wear. What numob reads (miss
/// chances, morale, treating wounds, hunt parties) is each level's mob trait in <c>Prototypes/_WG/NpcCrew/skills.yml</c>;
/// the rest only crew systems read, so it stays here.
/// </summary>
public static class WGCrewSkills
{
    /// <summary>The numbers and tactics of one skill level.</summary>
    public readonly record struct Profile
    {
        /// <summary>The numob tuning trait of the level: miss chances, morale, treating wounds and hunt parties.</summary>
        public ProtoId<MobTraitPrototype> Trait { get; init; }

        /// <summary>Metres ship guns may be laid off the target, re-rolled every few seconds.</summary>
        public float GunneryError { get; init; }

        /// <summary>How well ship guns lead a moving target, 0 to 1.</summary>
        public float Leading { get; init; }

        /// <summary>Multiplier on thrust and turn rate at the shuttle console.</summary>
        public float Handling { get; init; }

        /// <summary>Multiplier on how far ahead the pilot looks for collisions and incoming fire.</summary>
        public float Evasion { get; init; }

        /// <summary>Whether the pilot steers out of the way of ship weapon fire.</summary>
        public bool DodgesFire { get; init; }

        /// <summary>Multiplier on damage the crewman takes.</summary>
        public float DamageTaken { get; init; }

        /// <summary>Multiplier on damage the crewman does to anyone who is not NPC crew.</summary>
        public float DamageDealt { get; init; }
    }

    private static readonly Profile Green = new()
    {
        Trait = "WGCrewSkillGreen", GunneryError = 30f, Leading = 0.3f, Handling = 0.7f,
        Evasion = 0.4f, DodgesFire = false, DamageTaken = 1.3f, DamageDealt = 0.35f,
    };

    private static readonly Profile Regular = new()
    {
        Trait = "WGCrewSkillRegular", GunneryError = 14f, Leading = 0.7f, Handling = 0.9f,
        Evasion = 0.75f, DodgesFire = true, DamageTaken = 1.15f, DamageDealt = 0.46f,
    };

    private static readonly Profile Veteran = new()
    {
        Trait = "WGCrewSkillVeteran", GunneryError = 5f, Leading = 1f, Handling = 1f,
        Evasion = 1f, DodgesFire = true, DamageTaken = 1f, DamageDealt = 0.63f,
    };

    private static readonly Profile Elite = new()
    {
        Trait = "WGCrewSkillElite", GunneryError = 0f, Leading = 1f, Handling = 1.1f,
        Evasion = 1.25f, DodgesFire = true, DamageTaken = 1f, DamageDealt = 0.86f,
    };

    public static Profile Of(WGCrewSkill skill)
    {
        return skill switch
        {
            WGCrewSkill.Green => Green,
            WGCrewSkill.Regular => Regular,
            WGCrewSkill.Elite => Elite,
            _ => Veteran,
        };
    }

    /// <summary>The crewman's own level: its crew's skill moved by its <see cref="WGCrewComponent.SkillOffset"/>.</summary>
    public static WGCrewSkill Effective(WGCrewComponent crew)
    {
        var level = Math.Clamp((int) crew.Skill + crew.SkillOffset, (int) WGCrewSkill.Green, (int) WGCrewSkill.Elite);
        return (WGCrewSkill) level;
    }

    /// <summary>The profile of the crewman's own level.</summary>
    public static Profile Of(WGCrewComponent crew) => Of(Effective(crew));
}
