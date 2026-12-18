using Content.Server._WG.Numob;

namespace Content.Server.NPC.Systems;

/// <summary>Lets a module forgive an attacker, or keep the grudge itself, before upstream retaliation remembers it.</summary>
public sealed partial class NPCRetaliationSystem
{
    /// <summary>
    /// Whether upstream leaves the attacker be: a module lets it off (<see cref="MobForgiveAttackerEvent"/>) or holds
    /// the grudge itself (<see cref="MobRetaliateEvent"/>).
    /// </summary>
    private bool WgForgiven(EntityUid uid, EntityUid attacker)
    {
        var ev = new MobForgiveAttackerEvent(uid, attacker);
        RaiseLocalEvent(ref ev);
        if (ev.Forgiven)
            return true;

        var retaliate = new MobRetaliateEvent(uid, attacker);
        RaiseLocalEvent(ref retaliate);
        return retaliate.Handled;
    }
}
