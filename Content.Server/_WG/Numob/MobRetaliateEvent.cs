namespace Content.Server._WG.Numob;

/// <summary>
/// Raised broadcast before upstream retaliation remembers <see cref="Attacker"/> for hurting or disarming
/// <see cref="Mob"/>. A module that keeps the mob's grudges itself, through <see cref="MobAggroSystem.Grudge"/>, records
/// it and sets <see cref="Handled"/>, and upstream writes no memory of its own.
/// </summary>
[ByRefEvent]
public record struct MobRetaliateEvent(EntityUid Mob, EntityUid Attacker)
{
    public bool Handled;
}
