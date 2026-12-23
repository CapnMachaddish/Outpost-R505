using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcDialogue.Systems;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Radio.Components;

namespace Content.Server._WG.ShipTactics;

/// <summary>
/// What a pack says as it fights: who takes which place, who is going in, who is falling back and who covers them,
/// when the target changes or loses its engines, and when one of the pack is lost. Lines are
/// <c>{voice}-tactic-{key}</c> in the speaker's voice, else <c>wg-npc-voice-tactic-{key}</c>, heard around the speaker
/// and the target. A pack says one line at a time with a gap between, and each kind of call has its own rest.
/// </summary>
public sealed partial class WGShipTacticsSystem
{
    [Dependency] private WGNpcDialogueSystem _dialogue = default!;
    [Dependency] private WGNpcRadioSystem _radio = default!;
    [Dependency] private WGEncounterSystem _encounters = default!;

    /// <summary>The least time between two lines from one pack.</summary>
    private static readonly TimeSpan LineGap = TimeSpan.FromSeconds(5);

    /// <summary>A line still unsaid this long after it was due is dropped: the moment has passed.</summary>
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A line waiting its turn: when it is due, who says it, which packmate it is about and which vessel it names, null
    /// for whatever the pack is fighting by then.
    /// </summary>
    private readonly record struct Pending(TimeSpan At, EntityUid Ship, string Key, string Ally, EntityUid? Foe);

    /// <summary>
    /// Queues a line for a ship of the pack. False while that kind of call is resting. <paramref name="quiet"/> is
    /// how many seconds the pack then leaves that kind of call alone, and <paramref name="foe"/> the vessel it names
    /// when that isn't simply the pack's target.
    /// </summary>
    private bool Say(Pack pack, EntityUid ship, string key, TimeSpan now, EntityUid? ally = null, float delay = 0f,
        float quiet = 0f, string? allyName = null, EntityUid? foe = null)
    {
        if (pack.Quiet.TryGetValue(key, out var until) && now < until)
            return false;

        if (quiet > 0f)
            pack.Quiet[key] = now + TimeSpan.FromSeconds(quiet);

        var about = allyName ?? (ally is { } other && !TerminatingOrDeleted(other) ? Name(other) : string.Empty);
        pack.Lines.Add(new Pending(now + TimeSpan.FromSeconds(delay), ship, key, about, foe));
        return true;
    }

    /// <summary>What a pack says once on closing with a target: its line ships' stations, the wolves' orders, the engines.</summary>
    private void Announce(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        if (pack.Focus == null || ships.Count < 2)
            return;

        foreach (var ship in ships)
        {
            if (_members[ship.Grid].Role == WGTacticRole.Line && pack.Said.Add($"line-{ship.Grid.Id}"))
                Say(pack, ship.Grid, "line", now, delay: 1f);
        }

        var wolves = ships.Where(s => _members[s.Grid].Role == WGTacticRole.Wolf).ToList();
        if (pack.Play == WGTacticPlay.Encircle && wolves.Count >= 2 && pack.Said.Add("engage"))
            Say(pack, wolves[0].Grid, "engage", now, delay: 3f);

        if (pack.HadEngines && !pack.Crippled && wolves.Any(w => WGCrewSkills.Effective(w.Crew) >= WGCrewSkill.Regular)
            && pack.Said.Add("engines"))
            Say(pack, wolves[^1].Grid, "engines", now, delay: 10f);
    }

    /// <summary>How long a pack leaves the call for a play alone after making it.</summary>
    private const float PlayQuiet = 45f;

    /// <summary>The leader calls a play as it begins, and where the play has two parts a wolf answers for the other.</summary>
    private void Call(Pack pack, List<Fighter> ships, Fighter leader, WGTacticPlay play, TimeSpan now)
    {
        if (ships.Count < 2)
            return;

        var wolf = ships.FirstOrDefault(s => _members[s.Grid].Role == WGTacticRole.Wolf && s.Grid != leader.Grid).Grid;
        switch (play)
        {
            case WGTacticPlay.Shadow:
                Say(pack, leader.Grid, "shadow", now, quiet: PlayQuiet);
                break;
            case WGTacticPlay.Pincer:
                Say(pack, leader.Grid, "pincer", now, quiet: PlayQuiet);
                break;
            case WGTacticPlay.HammerAnvil:
                Say(pack, leader.Grid, "anvil", now, quiet: PlayQuiet);
                if (wolf.Valid)
                    Say(pack, wolf, "hammer", now, delay: 4f, quiet: PlayQuiet);
                break;
            case WGTacticPlay.CrossT:
                Say(pack, leader.Grid, "cross", now, quiet: PlayQuiet);
                if (wolf.Valid)
                    Say(pack, wolf, "stern", now, delay: 4f, quiet: PlayQuiet);
                break;
            case WGTacticPlay.Slash:
                Say(pack, leader.Grid, "slash", now, quiet: PlayQuiet);
                break;
            case WGTacticPlay.Bait when pack.Bait is { } bait:
                Say(pack, bait, "bait", now, quiet: PlayQuiet);
                break;
            case WGTacticPlay.Kite:
                Say(pack, leader.Grid, "kite", now, quiet: PlayQuiet);
                break;
            case WGTacticPlay.Wheel:
                Say(pack, leader.Grid, "wheel", now, quiet: PlayQuiet);
                break;
            case WGTacticPlay.Leapfrog:
                Say(pack, leader.Grid, "leapfrog", now, quiet: PlayQuiet);
                break;
        }
    }

    /// <summary>Has a ship still fighting speak of a packmate put out of the fight; one that only turned away is not mourned.</summary>
    private void Mourn(Pack pack, List<EntityUid> before, List<Fighter> ships, TimeSpan now)
    {
        foreach (var grid in before)
        {
            if (pack.Ships.Contains(grid) || !_members.TryGetValue(grid, out var lost))
                continue;

            if (!TerminatingOrDeleted(grid) && !_status.IsDisabled(grid) && _alerts.NpcFlown(grid))
                continue;

            Say(pack, ships[0].Grid, "lost", now, quiet: 20f, allyName: lost.Name);
        }
    }

    /// <summary>Says the pack's next due line, if the air has been clear long enough.</summary>
    private void Speak(Pack pack, TimeSpan now)
    {
        // A ship that has left the fight, boarded or broken off, no longer calls the pack's moves.
        pack.Lines.RemoveAll(line => now - line.At > Stale || TerminatingOrDeleted(line.Ship) || !_members.ContainsKey(line.Ship));
        if (now < pack.NextLine || pack.Focus is not { } focus)
            return;

        var index = pack.Lines.FindIndex(line => now >= line.At);
        if (index < 0)
            return;

        var line = pack.Lines[index];
        pack.Lines.RemoveAt(index);
        var pilot = _members.TryGetValue(line.Ship, out var member) ? member.Pilot : EntityUid.Invalid;
        focus = line.Foe ?? focus;
        if (!TerminatingOrDeleted(focus) && Voice(line.Ship, pilot, line.Key, focus, line.Ally, ref pack.LastLine))
            pack.NextLine = now + LineGap;
    }

    /// <summary>
    /// Says one line for a ship about the vessel it is fighting: an encounter ship in its faction's voice, through
    /// whoever does its talking, and any other crew's pilot himself. False when nothing was said.
    /// </summary>
    private bool Voice(EntityUid ship, EntityUid pilot, string line, EntityUid focus, string ally, ref string? last)
    {
        // To the nearest fifty metres, as someone reading it off a scope would say it.
        var metres = (Centre(ship) - Centre(focus)).Length();
        var distance = (int) MathF.Round(metres / 50f) * 50;
        var key = $"tactic-{line}";

        if (TryComp<WGEncounterGridComponent>(ship, out var marker)
            && TryComp<WGEncounterComponent>(marker.Encounter, out var encounter)
            && encounter.Ships.TryGetValue(marker.Key, out var state))
        {
            var voiced = _dialogue.VoiceLine(state.ZoneLines, key, ref last, ("intruder", _dialogue.NameOf(focus)),
                ("ship", state.Name), ("ally", ally), ("distance", distance));
            return voiced != null && _encounters.TrySay(state, WGNpcDialogueSystem.Channel, voiced, focus);
        }

        if (!pilot.Valid || TerminatingOrDeleted(pilot))
            return false;

        var text = _dialogue.VoiceLine(null, key, ref last, ("intruder", _dialogue.NameOf(focus)),
            ("ship", Name(ship)), ("ally", ally), ("distance", distance));
        if (text == null)
            return false;

        EnsureComp<TelecomExemptComponent>(pilot);
        return _radio.Send(pilot, text, WGNpcDialogueSystem.Channel, near: focus);
    }
}
