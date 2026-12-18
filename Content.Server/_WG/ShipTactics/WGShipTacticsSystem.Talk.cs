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

    /// <summary>A line waiting its turn: when it is due, who says it and which packmate it is about.</summary>
    private readonly record struct Pending(TimeSpan At, EntityUid Ship, string Key, string Ally);

    /// <summary>
    /// Queues a line for a ship of the pack. False while that kind of call is resting. <paramref name="quiet"/> is
    /// how many seconds the pack then leaves that kind of call alone.
    /// </summary>
    private bool Say(Pack pack, EntityUid ship, string key, TimeSpan now, EntityUid? ally = null, float delay = 0f,
        float quiet = 0f, string? allyName = null)
    {
        if (pack.Quiet.TryGetValue(key, out var until) && now < until)
            return false;

        if (quiet > 0f)
            pack.Quiet[key] = now + TimeSpan.FromSeconds(quiet);

        var about = allyName ?? (ally is { } other && !TerminatingOrDeleted(other) ? Name(other) : string.Empty);
        pack.Lines.Add(new Pending(now + TimeSpan.FromSeconds(delay), ship, key, about));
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
        if (wolves.Count >= 2 && pack.Said.Add("engage"))
            Say(pack, wolves[0].Grid, "engage", now, delay: 3f);

        if (pack.HadEngines && !pack.Crippled && wolves.Any(w => WGCrewSkills.Effective(w.Crew) >= WGCrewSkill.Regular)
            && pack.Said.Add("engines"))
            Say(pack, wolves[^1].Grid, "engines", now, delay: 10f);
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
        if (now < pack.NextLine || pack.Focus is not { } focus || TerminatingOrDeleted(focus))
            return;

        var index = pack.Lines.FindIndex(line => now >= line.At);
        if (index < 0)
            return;

        var line = pack.Lines[index];
        pack.Lines.RemoveAt(index);
        // To the nearest fifty metres, as someone reading it off a scope would say it.
        var metres = (Centre(line.Ship) - Centre(focus)).Length();
        var distance = (int) MathF.Round(metres / 50f) * 50;
        var key = $"tactic-{line.Key}";

        // An encounter ship speaks in its faction's voice, through whoever does its talking.
        if (TryComp<WGEncounterGridComponent>(line.Ship, out var marker)
            && TryComp<WGEncounterComponent>(marker.Encounter, out var encounter)
            && encounter.Ships.TryGetValue(marker.Key, out var state))
        {
            var voiced = _dialogue.VoiceLine(state.ZoneLines, key, ref pack.LastLine, ("intruder", _dialogue.NameOf(focus)),
                ("ship", state.Name), ("ally", line.Ally), ("distance", distance));
            if (voiced != null && _encounters.TrySay(state, WGNpcDialogueSystem.Channel, voiced, focus))
                pack.NextLine = now + LineGap;
            return;
        }

        // Any other crew's pilot makes the call himself.
        if (!_members.TryGetValue(line.Ship, out var member) || TerminatingOrDeleted(member.Pilot))
            return;

        var text = _dialogue.VoiceLine(null, key, ref pack.LastLine, ("intruder", _dialogue.NameOf(focus)),
            ("ship", Name(line.Ship)), ("ally", line.Ally), ("distance", distance));
        if (text == null)
            return;

        EnsureComp<TelecomExemptComponent>(member.Pilot);
        if (_radio.Send(member.Pilot, text, WGNpcDialogueSystem.Channel, near: focus))
            pack.NextLine = now + LineGap;
    }
}
