using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob;

/// <summary>
/// Raised on an HTN NPC by the NPC sleep pass, so a module can keep it thinking with no player near, such as a crew
/// with work to do. Any handler setting <see cref="StaysAwake"/> keeps it awake at full rate. One setting only
/// <see cref="Unhurried"/> keeps it awake too, but lets numob put it in low energy, as for a chore nobody watches.
/// </summary>
[ByRefEvent]
public record struct NPCStayAwakeEvent(HTNComponent Htn, bool StaysAwake = false, bool Unhurried = false);
