using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Shared.NPC.Components;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>What a crewman does about one hostile.</summary>
public enum WGCrewEngage : byte
{
    /// <summary>Leave it be.</summary>
    No,

    /// <summary>Fight it: shoot it in sight, or go after it.</summary>
    Engage,

    /// <summary>Stay drawn where it is and cover the approach to it, unseen.</summary>
    Brace,
}

/// <summary>
/// Bracing: a crewman who knows of a hostile aboard but may not go after it holds it (<see cref="Assess"/>), and
/// numob's overwatch (<see cref="MobOverwatchSystem"/>) has it cover the way it would come. Whether its skill braces
/// is <c>MobOverwatchComponent.Enabled</c>; the crew only keep the shuttle console, the guns and the unprovoked out of it.
/// </summary>
public sealed partial class WGCrewWeaponSystem
{
    [Dependency] private MobOverwatchSystem _overwatch = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private WGCrewSystem _crew = default!;

    /// <summary>
    /// Whether this crewman braces for a hostile instead of letting it be: it is provoked, holds no station, and
    /// numob's overwatch lets it cover it. An unprovoked when-attacked crewman keeps working instead.
    /// </summary>
    private bool MayBrace(EntityUid uid, EntityUid target)
    {
        return Provoked(uid) && !IsStationCrew(uid) && _overwatch.MayCover(uid, target);
    }

    /// <summary>The shuttle console, the guns, a crewman not provoked and a hand on a repair never cover a hostile.</summary>
    private void OnOverwatchAttempt(Entity<WGCrewComponent> ent, ref MobOverwatchAttemptEvent args)
    {
        if (!Provoked(ent) || IsStationCrew(ent) || _work.RepairsThrough(ent))
            args.Cancelled = true;
    }

    /// <summary>
    /// Whether the crewman's engagement rule lets it take part in a fight now: never for Never, always for on-sight
    /// crew, and for when-attacked crew only while they hold a grudge (<see cref="MobAggroSystem.HasAnyGrudge"/>).
    /// </summary>
    public bool Provoked(EntityUid uid)
    {
        if (!HasComp<WGCrewComponent>(uid))
            return true;

        return _crew.GetEngagement(uid) switch
        {
            MobEngagement.Never => false,
            MobEngagement.OnSight => true,
            _ => _aggro.HasAnyGrudge(uid),
        };
    }

    /// <summary>Whether a mob is this crewman's enemy: hostile to its faction, or someone who struck it itself.</summary>
    public bool IsEnemy(EntityUid uid, EntityUid target)
    {
        return IsHostile(uid, CompOrNull<NpcFactionMemberComponent>(uid), target) || _crew.StruckBy(uid, target);
    }
}
