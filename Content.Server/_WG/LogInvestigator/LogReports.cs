using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Database;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Database;

namespace Content.Server._WG.LogInvestigator;

/// <summary>
/// The investigator's scripted reports, built from rows the database already returned: the fights between players, a
/// player's round in phases, who was near a place, a player's deaths and a ship's history. Nothing here guesses intent:
/// it lines up what the logs say, and marks what it can only infer.
/// </summary>
public static class LogReports
{
    /// <summary>Log types that record one entity hitting another.</summary>
    public static readonly HashSet<LogType> CombatTypes = new()
    {
        LogType.MeleeHit, LogType.BulletHit, LogType.HitScanHit, LogType.ThrowHit, LogType.ExplosionHit,
    };

    /// <summary>Hit kinds whose logs carry no damage at all.</summary>
    private static readonly HashSet<LogType> NoDamageTypes = new() { LogType.HitScanHit };

    /// <summary>Hit kinds where the log's attacker is the one who meant it, so who struck first is clear.</summary>
    private static readonly HashSet<LogType> DirectTypes = new() { LogType.MeleeHit, LogType.BulletHit, LogType.ThrowHit };

    private static readonly string[] AttackerKeys = { "actor", "user", "source", "thrower", "player" };
    private static readonly string[] VictimKeys = { "subject", "target", "victim" };
    private static readonly string[] WeaponKeys = { "tool", "weapon", "projectile", "used", "entity", "thrown" };

    private static readonly Regex ClosestGrid = new(@"closest grid: (.+)$", RegexOptions.Compiled);
    private static readonly Regex EntityDetails = new(@"\s*\(\d+/n\d+[^()]*\)D?", RegexOptions.Compiled);

    /// <summary>How far apart a turret's hit and its ship's "fired weaponry" log may be to credit the gunner.</summary>
    public static readonly TimeSpan GunnerWindow = TimeSpan.FromSeconds(5);

    /// <summary>How long before the first hit the encounter report looks for chat and hails.</summary>
    public static readonly TimeSpan ChatLookBack = TimeSpan.FromMinutes(10);

    /// <summary>How long after the last hit and each death the report keeps reading chat and mind changes.</summary>
    public static readonly TimeSpan AfterWindow = TimeSpan.FromMinutes(2);

    /// <summary>A gap this long between hits starts a new fight.</summary>
    public static readonly TimeSpan FightGap = TimeSpan.FromSeconds(90);

    /// <summary>How long before a death its hits are counted as likely causes.</summary>
    public static readonly TimeSpan KillWindow = TimeSpan.FromSeconds(60);

    /// <summary>Gap that splits one phase of a player's timeline from the next.</summary>
    public static readonly TimeSpan PhaseGap = TimeSpan.FromSeconds(60);

    /// <summary>The longest a position sample may be from a moment to stand for it alone.</summary>
    public static readonly TimeSpan SampleReach = TimeSpan.FromSeconds(15);

    /// <summary>Distinct player victims within <see cref="SpreeWindow"/> that flag an attacker.</summary>
    private const int SpreeVictims = 3;

    private static readonly TimeSpan SpreeWindow = TimeSpan.FromMinutes(10);

    private const int MaxLines = 200;

    /// <summary>The most logs a timeline phase shows; a longer one shows its first and last halves.</summary>
    private const int PhaseRows = 20;

    /// <summary>
    /// One entity hitting another. A turret hit is credited to whoever fired the ship's guns around then
    /// (<see cref="Credited"/>), which is likely but not certain.
    /// </summary>
    public sealed record Hit(int LogId, LogType Type, DateTime At, string Attacker, Guid? AttackerPlayer, int AttackerId,
        string Victim, Guid? VictimPlayer, int VictimId, string Weapon, float Damage, bool DamageLogged, bool Credited,
        LogRef VictimRef);

    /// <summary>The hits in combat logs; a hit by a ship's weapon no player holds is credited to a gunner of that ship nearby in time.</summary>
    public static List<Hit> Hits(IEnumerable<LogRow> combat, IReadOnlyList<LogRow> shipguns)
    {
        var hits = new List<Hit>();
        foreach (var row in combat)
        {
            var attacker = First(row, AttackerKeys);
            var victim = First(row, VictimKeys);
            if (attacker == null || victim == null || attacker.Id == victim.Id)
                continue;

            var weapon = First(row, WeaponKeys, exclude: attacker.Id, excludeToo: victim.Id);
            var label = Label(attacker);
            var player = attacker.Player;
            var credited = false;

            // Mobs act for themselves; only a weapon with no player of its own is a ship's.
            if (player == null && !IsMob(attacker) && attacker.Grid is { } grid && Gunner(shipguns, grid, row.Date) is { } gunner)
            {
                label = Loc.GetString("wg-log-report-via", ("gunner", Label(gunner)), ("gun", attacker.Name ?? attacker.Id.ToString()));
                player = gunner.Player;
                credited = true;
            }

            hits.Add(new Hit(row.Id, row.Type, row.Date, label, player, attacker.Id, Label(victim), victim.Player, victim.Id,
                weapon?.Name ?? attacker.Name ?? "?", row.Damage ?? 0, row.Damage != null, credited, victim));
        }

        return hits;
    }

    private static bool IsMob(LogRef reference)
    {
        return reference.Prototype?.StartsWith("Mob", StringComparison.Ordinal) ?? false;
    }

    /// <summary>The player who fired this ship's guns closest in time to the hit, if within the window.</summary>
    private static LogRef? Gunner(IReadOnlyList<LogRow> shipguns, int grid, DateTime at)
    {
        LogRef? best = null;
        var bestGap = GunnerWindow;
        foreach (var fired in shipguns)
        {
            var gap = (fired.Date - at).Duration();
            if (gap > bestGap || !fired.Refs.Any(r => r.Key == "entity" && r.Id == grid))
                continue;

            if (fired.Refs.FirstOrDefault(r => r.Key == "user" && r.Player != null) is not { } user)
                continue;

            best = user;
            bestGap = gap;
        }

        return best;
    }

    #region Encounter

    /// <summary>What the encounter report reads, gathered by the investigator.</summary>
    public sealed class EncounterData
    {
        public List<Hit> Hits = new();

        /// <summary>Mob state changes ("state changed from X to Y") in and after the window.</summary>
        public List<LogRow> States = new();

        public List<LogRow> Chat = new();

        /// <summary>Mind changes (ghosting, suicide) after the deaths.</summary>
        public List<LogRow> Mind = new();

        /// <summary>"Fired weaponry" logs in the window.</summary>
        public List<LogRow> Guns = new();

        /// <summary>Hits by no player on the structure of the parties' ships.</summary>
        public List<Hit> HullHits = new();

        /// <summary>The chosen players; empty for everyone.</summary>
        public HashSet<Guid> Parties = new();

        /// <summary>Only hits where both sides are chosen players.</summary>
        public bool BetweenOnly;

        public List<LogPlayerNearby>? Nearby;

        /// <summary>What the report covered: players, window and rows read.</summary>
        public List<string> Covered = new();

        public IReadOnlyDictionary<int, string> GridNames = new Dictionary<int, string>();
    }

    /// <summary>
    /// The hits the fights are made of: player on player, with a chosen player on either side (or both, between them
    /// only). The investigator reads chat and nearby around these same hits.
    /// </summary>
    public static List<Hit> PlayerHits(EncounterData data)
    {
        bool Chosen(Guid? player)
        {
            return player is { } id && (data.Parties.Count == 0 || data.Parties.Contains(id));
        }

        return data.Hits
            .Where(h => h.VictimPlayer != null && h.AttackerPlayer != null)
            .Where(h => data.BetweenOnly ? Chosen(h.AttackerPlayer) && Chosen(h.VictimPlayer) : Chosen(h.AttackerPlayer) || Chosen(h.VictimPlayer))
            .ToList();
    }

    /// <summary>A run of hits between the same people with no long pause.</summary>
    public sealed record Fight(List<Hit> Hits, HashSet<string> Sides);

    /// <summary>
    /// Splits hits between players into fights: a hit joins the fight it shares a side with, unless that fight has been
    /// quiet for <see cref="FightGap"/>.
    /// </summary>
    public static List<Fight> Fights(IEnumerable<Hit> hits)
    {
        var fights = new List<Fight>();
        foreach (var hit in hits.OrderBy(h => h.At).ThenBy(h => h.LogId))
        {
            var attacker = Identity(hit.AttackerPlayer, hit.AttackerId);
            var victim = Identity(hit.VictimPlayer, hit.VictimId);
            var fight = fights.LastOrDefault(f => (f.Sides.Contains(attacker) || f.Sides.Contains(victim)) && hit.At - f.Hits[^1].At <= FightGap);
            if (fight == null)
            {
                fight = new Fight(new List<Hit>(), new HashSet<string>());
                fights.Add(fight);
            }

            fight.Hits.Add(hit);
            fight.Sides.Add(attacker);
            fight.Sides.Add(victim);
        }

        return fights;
    }

    /// <summary>
    /// The fights between players, each with who struck first, who hit whom and its deaths with their likely causes;
    /// flags worth a second look; players hit by non-players; ship fire and hull hits; what was said around it; who was
    /// nearby.
    /// </summary>
    public static LogReport Encounter(EncounterData data, DateTime? roundStart)
    {
        var sections = new List<LogReportSection>();
        if (data.Covered.Count > 0)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-covered"), data.Covered));

        bool Chosen(Guid? player)
        {
            return player is { } id && (data.Parties.Count == 0 || data.Parties.Contains(id));
        }

        var pvp = PlayerHits(data);
        var fights = Fights(pvp);
        var deaths = States(data.States, "Dead");

        var flags = GriefFlags(pvp, fights, data, roundStart);
        if (flags.Count > 0)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-flags"), flags.Select(f => f.Line).ToList(), null, flags.Select(f => f.Query).ToList()));

        if (fights.Count == 0)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-hits"), new List<string> { Loc.GetString("wg-log-report-no-hits") }));

        for (var i = 0; i < fights.Count && i < 20; i++)
        {
            sections.Add(FightSection(i + 1, fights[i], data.Hits, deaths, roundStart));
        }

        if (fights.Count > 20)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-more-fights", ("count", fights.Count - 20)), new List<string>()));

        // Deaths of the chosen players outside any fight, such as to a mob or the void.
        var otherDeaths = deaths.Where(d => !fights.Any(f => InFight(f, d)) && (data.Parties.Count == 0 || d.Player is { } p && data.Parties.Contains(p))).ToList();
        if (otherDeaths.Count > 0)
        {
            var lines = new List<string>();
            var queries = new List<LogQuery?>();
            foreach (var death in otherDeaths.Take(MaxLines))
            {
                var (line, query) = DeathLine(death, data.Hits, roundStart);
                lines.Add(line);
                queries.Add(query);
            }

            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-other-deaths"), lines, null, queries));
        }

        var byNpc = data.Hits.Where(h => h.VictimPlayer != null && h.AttackerPlayer == null && Chosen(h.VictimPlayer)).ToList();
        if (byNpc.Count > 0)
        {
            var groups = byNpc.GroupBy(h => (Identity(null, h.AttackerId), Identity(h.VictimPlayer, h.VictimId))).OrderBy(g => g.Min(h => h.At)).Take(MaxLines).ToList();
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-hit-by-npc"),
                groups.Select(g => HitLine(g.ToList(), roundStart)).ToList(), null,
                groups.Select(g => IdsQuery(g.Select(h => h.LogId))).ToList()));
        }

        var npc = data.Hits.Where(h => h.VictimPlayer == null && h.AttackerPlayer != null && Chosen(h.AttackerPlayer) && !h.Credited).ToList();
        if (npc.Count > 0)
        {
            var groups = npc.GroupBy(h => Identity(h.AttackerPlayer, h.AttackerId)).OrderByDescending(g => g.Count()).Take(20).ToList();
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-npc"),
                groups.Select(g => Loc.GetString("wg-log-report-npc-line", ("attacker", g.First().Attacker), ("hits", g.Count()), ("targets", g.Select(h => h.VictimId).Distinct().Count()))).ToList(),
                null, groups.Select(g => IdsQuery(g.Select(h => h.LogId))).ToList()));
        }

        if (GunSection(data.Guns, data.Parties, roundStart) is { } guns)
            sections.Add(guns);

        if (data.HullHits.Count > 0)
        {
            var groups = data.HullHits.GroupBy(h => h.VictimRef.Grid ?? 0).OrderByDescending(g => g.Count()).Take(20).ToList();
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-hull"),
                groups.Select(g => Loc.GetString("wg-log-report-hull-line",
                    ("grid", data.GridNames.GetValueOrDefault(g.Key, Loc.GetString("wg-log-report-grid", ("id", g.Key)))),
                    ("hits", g.Count()),
                    ("damage", (int) g.Sum(h => h.Damage)),
                    ("from", string.Join(", ", g.Select(h => h.Attacker).Distinct().Take(4))),
                    ("first", Time(g.Min(h => h.At), roundStart)),
                    ("last", Time(g.Max(h => h.At), roundStart)))).ToList(),
                null, groups.Select(g => IdsQuery(g.Select(h => h.LogId))).ToList()));
        }

        var chatRows = data.Chat.OrderBy(c => c.Date).TakeLast(MaxLines).ToList();
        sections.Add(new LogReportSection(Loc.GetString("wg-log-report-chat-around"),
            chatRows.Count > 0 ? new List<string>() : new List<string> { Loc.GetString("wg-log-report-no-chat") },
            chatRows));

        if (data.Mind.Count > 0)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-mind-after"), new List<string>(), data.Mind.OrderBy(m => m.Date).Take(MaxLines).ToList()));

        if (data.Nearby != null)
            sections.Add(NearbySection(data.Nearby, roundStart));

        return new LogReport(LogReportKind.Encounter, Loc.GetString("wg-log-report-encounter-title"), sections);
    }

    private static LogReportSection FightSection(int number, Fight fight, List<Hit> allHits, List<StateChange> deaths, DateTime? roundStart)
    {
        var first = fight.Hits[0];
        var names = fight.Hits.SelectMany(h => new[] { (Identity(h.AttackerPlayer, h.AttackerId), h.Attacker), (Identity(h.VictimPlayer, h.VictimId), h.Victim) })
            .DistinctBy(n => n.Item1)
            .Select(n => n.Item2);
        var title = Loc.GetString("wg-log-report-fight-title",
            ("number", number),
            ("from", Time(first.At, roundStart)),
            ("to", Time(fight.Hits[^1].At, roundStart)),
            ("sides", string.Join(", ", names.Take(6))));

        var lines = new List<string>();
        var queries = new List<LogQuery?>();

        // Clear when a player's own blow or shot comes first; a turret credited by timing, a beam or a blast is less sure.
        var sure = !first.Credited && DirectTypes.Contains(first.Type);
        lines.Add(Loc.GetString("wg-log-report-first-strike-line",
            ("time", Time(first.At, roundStart)),
            ("attacker", first.Attacker),
            ("victim", first.Victim),
            ("weapon", first.Weapon),
            ("sure", sure)));
        queries.Add(IdsQuery(new[] { first.LogId }));

        foreach (var group in fight.Hits
                     .GroupBy(h => (Attacker: Identity(h.AttackerPlayer, h.AttackerId), Victim: Identity(h.VictimPlayer, h.VictimId)))
                     .OrderBy(g => g.Min(h => h.At))
                     .Take(MaxLines))
        {
            lines.Add(HitLine(group.ToList(), roundStart));
            queries.Add(IdsQuery(group.Select(h => h.LogId)));
        }

        foreach (var death in deaths.Where(d => InFight(fight, d)))
        {
            var (line, query) = DeathLine(death, allHits, roundStart);
            lines.Add(line);
            queries.Add(query);
        }

        return new LogReportSection(title, lines, null, queries);
    }

    /// <summary>One attacker's hits on one victim: count, logged damage, weapons and when.</summary>
    private static string HitLine(List<Hit> hits, DateTime? roundStart)
    {
        var unlogged = hits.Count(h => !h.DamageLogged || NoDamageTypes.Contains(h.Type));
        return Loc.GetString("wg-log-report-hit-line",
            ("attacker", hits[0].Attacker),
            ("victim", hits[0].Victim),
            ("hits", hits.Count),
            ("damage", (int) hits.Sum(h => h.Damage)),
            ("unlogged", unlogged),
            ("probably", hits.Any(h => h.Credited)),
            ("weapons", string.Join(", ", hits.Select(h => h.Weapon).Distinct().Take(4))),
            ("first", Time(hits.Min(h => h.At), roundStart)),
            ("last", Time(hits.Max(h => h.At), roundStart)));
    }

    /// <summary>A death, and the hits on the dead in the minute before it ranked by logged damage, as likely causes.</summary>
    private static (string Line, LogQuery? Query) DeathLine(StateChange death, List<Hit> hits, DateTime? roundStart)
    {
        var before = hits.Where(h => h.VictimId == death.Entity && h.At <= death.At && death.At - h.At <= KillWindow).ToList();
        var causes = before
            .GroupBy(h => Identity(h.AttackerPlayer, h.AttackerId))
            .OrderByDescending(g => g.Sum(h => h.Damage))
            .ThenByDescending(g => g.Max(h => h.At))
            .Take(4)
            .Select(g => Loc.GetString("wg-log-report-cause",
                ("attacker", g.First().Attacker),
                ("hits", g.Count()),
                ("damage", (int) g.Sum(h => h.Damage)),
                ("last", Time(g.Max(h => h.At), roundStart))))
            .ToList();

        var line = Loc.GetString("wg-log-report-death-line",
            ("time", Time(death.At, roundStart)),
            ("victim", death.Name),
            ("causes", causes.Count > 0 ? string.Join("; ", causes) : Loc.GetString("wg-log-report-no-causes")));
        return (line, IdsQuery(before.Select(h => h.LogId).Append(death.LogId)));
    }

    private static bool InFight(Fight fight, StateChange death)
    {
        return fight.Hits.Any(h => h.VictimId == death.Entity)
               && death.At >= fight.Hits[0].At
               && death.At - fight.Hits[^1].At <= KillWindow;
    }

    /// <summary>
    /// Patterns worth a second look, not verdicts: hits on someone already down, one attacker hitting many players,
    /// and a fight opened with no hit or word from the other side before it.
    /// </summary>
    private static List<(string Line, LogQuery? Query)> GriefFlags(List<Hit> pvp, List<Fight> fights, EncounterData data, DateTime? roundStart)
    {
        var flags = new List<(string, LogQuery?)>();

        var states = data.States.Select(ParseState).OfType<StateChange>().OrderBy(s => s.At).ToList();
        foreach (var group in pvp
                     .Select(h => (Hit: h, State: states.LastOrDefault(s => s.Entity == h.VictimId && s.At <= h.At)?.State))
                     .Where(x => x.State is "Critical" or "Dead")
                     .GroupBy(x => (Identity(x.Hit.AttackerPlayer, x.Hit.AttackerId), x.Hit.VictimId, x.State)))
        {
            var hits = group.Select(x => x.Hit).ToList();
            flags.Add((Loc.GetString("wg-log-report-flag-down",
                ("attacker", hits[0].Attacker),
                ("victim", hits[0].Victim),
                ("state", group.Key.State ?? "?"),
                ("hits", hits.Count),
                ("time", Time(hits[0].At, roundStart))), IdsQuery(hits.Select(h => h.LogId))));
        }

        foreach (var attacker in pvp.GroupBy(h => h.AttackerPlayer))
        {
            var ordered = attacker.OrderBy(h => h.At).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                var window = ordered.Skip(i).TakeWhile(h => h.At - ordered[i].At <= SpreeWindow).ToList();
                var victims = window.Select(h => h.VictimPlayer).Distinct().Count();
                if (victims < SpreeVictims)
                    continue;

                flags.Add((Loc.GetString("wg-log-report-flag-spree",
                    ("attacker", ordered[i].Attacker),
                    ("victims", victims),
                    ("minutes", (int) SpreeWindow.TotalMinutes),
                    ("time", Time(ordered[i].At, roundStart))), IdsQuery(window.Select(h => h.LogId))));
                break;
            }
        }

        foreach (var fight in fights)
        {
            var first = fight.Hits[0];
            if (first.AttackerPlayer is not { } attacker || first.VictimPlayer is not { } victim)
                continue;

            var struckBack = pvp.Any(h => h.AttackerPlayer == victim && h.VictimPlayer == attacker && h.At < first.At);
            var spoke = data.Chat.Any(c => c.Date < first.At && first.At - c.Date <= ChatLookBack
                                           && c.Refs.Any(r => r.Player == attacker || r.Player == victim));
            if (struckBack || spoke)
                continue;

            flags.Add((Loc.GetString("wg-log-report-flag-unprovoked",
                ("attacker", first.Attacker),
                ("victim", first.Victim),
                ("minutes", (int) ChatLookBack.TotalMinutes),
                ("time", Time(first.At, roundStart))), IdsQuery(new[] { first.LogId })));
        }

        return flags.Take(MaxLines).ToList();
    }

    /// <summary>Who fired which ship's guns, how often, and at what, from the "fired weaponry" logs.</summary>
    private static LogReportSection? GunSection(List<LogRow> guns, HashSet<Guid> parties, DateTime? roundStart)
    {
        var fired = guns
            .Select(g => (Row: g, Gunner: g.Refs.FirstOrDefault(r => r.Key == "user"), Ship: g.Refs.FirstOrDefault(r => r.Key == "entity")))
            .Where(g => g.Gunner != null && (parties.Count == 0 || g.Gunner.Player is { } p && parties.Contains(p)))
            .ToList();
        if (fired.Count == 0)
            return null;

        var groups = fired.GroupBy(g => (g.Gunner!.Player, g.Gunner.Id, Ship: g.Ship?.Id)).OrderBy(g => g.Min(x => x.Row.Date)).Take(40).ToList();
        var lines = groups.Select(g =>
        {
            var targets = g.Select(x => ClosestGrid.Match(x.Row.Message))
                .Where(m => m.Success)
                .Select(m => EntityDetails.Replace(m.Groups[1].Value, string.Empty).Trim())
                .Where(t => t.Length > 0)
                .Distinct()
                .Take(4)
                .ToList();
            return Loc.GetString("wg-log-report-guns-line",
                ("gunner", Label(g.First().Gunner!)),
                ("ship", g.First().Ship is { } ship ? Label(ship) : "?"),
                ("count", g.Count()),
                ("first", Time(g.Min(x => x.Row.Date), roundStart)),
                ("last", Time(g.Max(x => x.Row.Date), roundStart)),
                ("targets", string.Join(", ", targets)),
                ("hasTargets", targets.Any()));
        }).ToList();

        return new LogReportSection(Loc.GetString("wg-log-report-guns"), lines, null,
            groups.Select(g => IdsQuery(g.Select(x => x.Row.Id))).ToList());
    }

    #endregion

    #region Deaths

    /// <summary>A mob state change read from its log: who, when and into which state.</summary>
    public sealed record StateChange(int LogId, DateTime At, int Entity, Guid? Player, string Name, string State);

    private static readonly Regex StateRegex = new(@"state changed from (\w+) to (\w+)", RegexOptions.Compiled);

    public static StateChange? ParseState(LogRow row)
    {
        var match = StateRegex.Match(row.Message);
        if (!match.Success)
            return null;

        var who = row.Refs.FirstOrDefault(r => r.Key == "user") ?? row.Refs.FirstOrDefault();
        return who == null ? null : new StateChange(row.Id, row.Date, who.Id, who.Player, Label(who), match.Groups[2].Value);
    }

    private static List<StateChange> States(IEnumerable<LogRow> rows, string state)
    {
        return rows.Select(ParseState).OfType<StateChange>().Where(s => s.State == state).OrderBy(s => s.At).ToList();
    }

    /// <summary>
    /// A player's deaths, each with the hits on them in the minute before (the likely causes, from logged hits) and
    /// what they and their attackers did in the two minutes after.
    /// </summary>
    public static LogReport Deaths(string player, List<LogRow> states, List<Hit> hits, List<LogRow> after, DateTime? roundStart)
    {
        var sections = new List<LogReportSection>();
        var deaths = States(states, "Dead");
        if (deaths.Count == 0)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-deaths"), new List<string> { Loc.GetString("wg-log-report-no-deaths") }));

        foreach (var death in deaths.Take(20))
        {
            var (line, query) = DeathLine(death, hits, roundStart);
            var rows = after.Where(r => r.Date >= death.At && r.Date - death.At <= AfterWindow).OrderBy(r => r.Date).Take(40).ToList();
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-death-title", ("time", Time(death.At, roundStart)), ("victim", death.Name)),
                new List<string> { line, Loc.GetString("wg-log-report-death-after", ("count", rows.Count)) },
                rows,
                new List<LogQuery?> { query, null }));
        }

        return new LogReport(LogReportKind.Deaths, Loc.GetString("wg-log-report-deaths-title", ("player", player)), sections);
    }

    #endregion

    #region Ship

    /// <summary>What the ship report reads, gathered by the investigator.</summary>
    public sealed class ShipData
    {
        public string Name = "?";

        /// <summary>Shipyard logs naming the ship: bought, sold.</summary>
        public List<LogRow> Yard = new();

        public List<LogRow> Guns = new();

        public List<WolfgatePlayerPosition> Aboard = new();

        public List<Hit> HullHits = new();

        public IReadOnlyDictionary<Guid, string> Names = new Dictionary<Guid, string>();
    }

    /// <summary>
    /// A ship's history from the logs: who bought and sold it, who was aboard and when, who fired its guns (and whether
    /// they were the buyer), and what hit it.
    /// </summary>
    public static LogReport Ship(ShipData data, DateTime? roundStart)
    {
        var sections = new List<LogReportSection>
        {
            new(Loc.GetString("wg-log-report-ship-yard"),
                data.Yard.Count > 0 ? new List<string>() : new List<string> { Loc.GetString("wg-log-report-ship-no-yard") },
                data.Yard.OrderBy(r => r.Date).Take(MaxLines).ToList()),
        };

        var aboard = data.Aboard
            .GroupBy(p => p.PlayerUserId)
            .OrderBy(g => g.Min(p => p.SampledAt))
            .Select(g => Loc.GetString("wg-log-report-ship-aboard-line",
                ("name", data.Names.TryGetValue(g.Key, out var username) ? $"{g.Last().EntityName} ({username})" : g.Last().EntityName ?? g.Key.ToString()),
                ("first", Time(g.Min(p => p.SampledAt), roundStart)),
                ("last", Time(g.Max(p => p.SampledAt), roundStart)),
                ("samples", g.Count())))
            .Take(MaxLines)
            .ToList();
        sections.Add(new LogReportSection(Loc.GetString("wg-log-report-ship-aboard"),
            aboard.Count > 0 ? aboard : new List<string> { Loc.GetString("wg-log-report-ship-nobody") }));

        if (GunSection(data.Guns, new HashSet<Guid>(), roundStart) is { } guns)
            sections.Add(guns);

        // Guns fired by someone who isn't on record as having bought the ship: worth asking whose it was.
        var buyers = data.Yard.Where(r => r.Message.Contains("purchase", StringComparison.OrdinalIgnoreCase))
            .SelectMany(r => r.Refs.Where(x => x.Key == "actor" && x.Player != null).Select(x => x.Player!.Value))
            .ToHashSet();
        if (buyers.Count > 0)
        {
            var others = data.Guns
                .Select(g => g.Refs.FirstOrDefault(r => r.Key == "user"))
                .Where(u => u?.Player is { } p && !buyers.Contains(p))
                .DistinctBy(u => u!.Player)
                .Select(u => Loc.GetString("wg-log-report-flag-not-buyer", ("gunner", Label(u!))))
                .ToList();
            if (others.Count > 0)
                sections.Add(new LogReportSection(Loc.GetString("wg-log-report-flags"), others));
        }

        if (data.HullHits.Count > 0)
        {
            var groups = data.HullHits.GroupBy(h => Identity(h.AttackerPlayer, h.AttackerId)).OrderByDescending(g => g.Count()).Take(40).ToList();
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-ship-hits"),
                groups.Select(g => Loc.GetString("wg-log-report-ship-hit-line",
                    ("attacker", g.First().Attacker),
                    ("hits", g.Count()),
                    ("damage", (int) g.Sum(h => h.Damage)),
                    ("first", Time(g.Min(h => h.At), roundStart)),
                    ("last", Time(g.Max(h => h.At), roundStart)))).ToList(),
                null, groups.Select(g => IdsQuery(g.Select(h => h.LogId))).ToList()));
        }

        return new LogReport(LogReportKind.Ship, Loc.GetString("wg-log-report-ship-title", ("ship", data.Name)), sections);
    }

    #endregion

    #region Timeline

    /// <summary>
    /// A player's logs (or two players' together) in phases, split where they go quiet for a minute. Each phase is a
    /// section titled with its kinds of log and where the player was; a long phase keeps its first and last logs and a
    /// line that searches the rest.
    /// </summary>
    /// <param name="search">The player's search, which a phase's left-out logs narrow by time.</param>
    /// <param name="both">With two players, the pair; phases count the logs that name both.</param>
    /// <param name="track">The player's position samples, for where each phase happened.</param>
    public static LogReport Timeline(string player, IEnumerable<LogRow> rows, IReadOnlyDictionary<LogType, string> categories, DateTime? roundStart,
        LogQuery? search = null, (Guid A, Guid B)? both = null, List<WolfgatePlayerPosition>? track = null,
        IReadOnlyDictionary<int, string>? gridNames = null)
    {
        var phases = new List<List<LogRow>>();
        foreach (var row in rows.OrderBy(r => r.Date).ThenBy(r => r.Id))
        {
            if (phases.Count > 0 && row.Date - phases[^1][^1].Date <= PhaseGap)
            {
                phases[^1].Add(row);
                continue;
            }

            phases.Add(new List<LogRow> { row });
        }

        var sections = new List<LogReportSection>();
        var shown = 0;
        foreach (var phase in phases)
        {
            if (shown >= MaxLines * 2)
            {
                sections.Add(new LogReportSection(Loc.GetString("wg-log-report-timeline-cut", ("phases", phases.Count - sections.Count)), new List<string>()));
                break;
            }

            var kinds = phase.GroupBy(r => categories.GetValueOrDefault(r.Type, r.Type.ToString()))
                .OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key} {g.Count()}");
            var title = Loc.GetString("wg-log-report-phase-title",
                ("from", Time(phase[0].Date, roundStart)),
                ("to", Time(phase[^1].Date, roundStart)),
                ("kinds", string.Join(", ", kinds)));

            var lines = new List<string>();
            var queries = new List<LogQuery?>();
            if (track != null && Where(track, phase[0].Date, phase[^1].Date, gridNames) is { } where)
            {
                lines.Add(where);
                queries.Add(null);
            }

            if (both is { } pair)
            {
                var shared = phase.Count(r => r.Refs.Any(x => x.Player == pair.A) && r.Refs.Any(x => x.Player == pair.B));
                if (shared > 0)
                {
                    lines.Add(Loc.GetString("wg-log-report-phase-shared", ("count", shared)));
                    queries.Add(IdsQuery(phase.Where(r => r.Refs.Any(x => x.Player == pair.A) && r.Refs.Any(x => x.Player == pair.B)).Select(r => r.Id)));
                }
            }

            var kept = phase.Count <= PhaseRows ? phase : phase.Take(PhaseRows / 2).Concat(phase.TakeLast(PhaseRows / 2)).ToList();
            if (phase.Count > PhaseRows)
            {
                lines.Add(Loc.GetString("wg-log-report-phase-skipped", ("count", phase.Count - kept.Count)));
                queries.Add(PhaseQuery(search, phase, roundStart));
            }

            sections.Add(new LogReportSection(title, lines, kept, queries));
            shown += kept.Count;
        }

        if (sections.Count == 0)
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-phases"), new List<string> { Loc.GetString("wg-log-report-no-logs") }));

        return new LogReport(LogReportKind.Timeline, Loc.GetString("wg-log-report-timeline-title", ("player", player)), sections);
    }

    /// <summary>The player's search narrowed to one phase's time, to list what the phase left out.</summary>
    private static LogQuery? PhaseQuery(LogQuery? search, List<LogRow> phase, DateTime? roundStart)
    {
        if (search == null || roundStart is not { } start)
            return null;

        var query = search.Clone();
        query.FromSeconds = Math.Floor((phase[0].Date - start).TotalSeconds);
        query.ToSeconds = Math.Ceiling((phase[^1].Date - start).TotalSeconds);
        query.Ascending = true;
        return query;
    }

    /// <summary>Where the player was over a phase: the grid and spot of the first and last sample in it.</summary>
    private static string? Where(List<WolfgatePlayerPosition> track, DateTime from, DateTime to, IReadOnlyDictionary<int, string>? gridNames)
    {
        var samples = track.Where(p => p.SampledAt >= from - SampleReach && p.SampledAt <= to + SampleReach).ToList();
        if (samples.Count == 0)
            return null;

        string Spot(WolfgatePlayerPosition p)
        {
            var grid = p.GridId is { } id
                ? gridNames?.GetValueOrDefault(id) ?? Loc.GetString("wg-log-report-grid", ("id", id))
                : Loc.GetString("wg-log-report-space");
            return $"{grid} ({p.X:0}, {p.Y:0})";
        }

        var first = Spot(samples[0]);
        var last = Spot(samples[^1]);
        return first == last
            ? Loc.GetString("wg-log-report-phase-where", ("where", first))
            : Loc.GetString("wg-log-report-phase-moved", ("from", first), ("to", last));
    }

    #endregion

    #region Nearby

    /// <summary>Where a player was at the moment, and whether they were alive.</summary>
    public sealed record LogPlayerNearby(Guid Player, string Name, float Distance, DateTime At, bool SameGrid, bool Alive, bool Spoke);

    /// <summary>
    /// Players within the radius of the point at its moment, closest first. Each player's position is taken between
    /// the samples either side of the moment, so someone aboard a moving ship is placed where the ship was then; a lone
    /// sample counts only within <see cref="SampleReach"/>.
    /// </summary>
    public static List<LogPlayerNearby> Nearby(LogPoint point, int radius, IEnumerable<WolfgatePlayerPosition> positions,
        IReadOnlyDictionary<Guid, string> names, ISet<Guid> spoke)
    {
        var found = new List<LogPlayerNearby>();
        foreach (var samples in positions.Where(p => p.MapId == point.Map).GroupBy(p => p.PlayerUserId))
        {
            var before = samples.Where(p => p.SampledAt <= point.At).MaxBy(p => p.SampledAt);
            var after = samples.Where(p => p.SampledAt >= point.At).MinBy(p => p.SampledAt);

            float x, y;
            WolfgatePlayerPosition nearest;
            if (before != null && after != null && after.SampledAt - before.SampledAt <= SampleReach * 2)
            {
                var span = (after.SampledAt - before.SampledAt).TotalSeconds;
                var t = span <= 0 ? 0f : (float) ((point.At - before.SampledAt).TotalSeconds / span);
                x = before.X + (after.X - before.X) * t;
                y = before.Y + (after.Y - before.Y) * t;
                nearest = t < 0.5f ? before : after;
            }
            else
            {
                var lone = new[] { before, after }.Where(p => p != null && (p.SampledAt - point.At).Duration() <= SampleReach)
                    .MinBy(p => (p!.SampledAt - point.At).Duration());
                if (lone == null)
                    continue;

                (x, y, nearest) = (lone.X, lone.Y, lone);
            }

            var distance = MathF.Sqrt((x - point.X) * (x - point.X) + (y - point.Y) * (y - point.Y));
            // The radius decides; being on the same grid is noted but doesn't pull in a whole station.
            if (distance > radius)
                continue;

            var name = names.TryGetValue(samples.Key, out var username)
                ? $"{nearest.EntityName} ({username})"
                : nearest.EntityName ?? samples.Key.ToString();
            found.Add(new LogPlayerNearby(samples.Key, name, distance, point.At,
                point.Grid != null && nearest.GridId == point.Grid, nearest.Alive, spoke.Contains(samples.Key)));
        }

        return found.OrderBy(n => n.Distance).ToList();
    }

    public static LogReport NearbyReport(LogPoint point, int radius, List<LogPlayerNearby> nearby, DateTime? roundStart)
    {
        return new LogReport(LogReportKind.Nearby,
            Loc.GetString("wg-log-report-nearby-title", ("radius", radius), ("time", Time(point.At, roundStart))),
            new List<LogReportSection> { NearbySection(nearby, roundStart) });
    }

    private static LogReportSection NearbySection(List<LogPlayerNearby> nearby, DateTime? roundStart)
    {
        var lines = nearby
            .Select(n => Loc.GetString("wg-log-report-nearby-line",
                ("name", n.Name),
                ("distance", MathF.Round(n.Distance, 1)),
                ("time", Time(n.At, roundStart)),
                ("sameGrid", n.SameGrid),
                ("alive", n.Alive),
                ("spoke", n.Spoke)))
            .Take(MaxLines)
            .ToList();
        if (lines.Count == 0)
            lines.Add(Loc.GetString("wg-log-report-nobody-nearby"));

        return new LogReportSection(Loc.GetString("wg-log-report-nearby"), lines);
    }

    #endregion

    /// <summary>Round time when the round's start is known (negative before it), otherwise UTC clock time.</summary>
    public static string Time(DateTime at, DateTime? roundStart)
    {
        return roundStart is { } start ? LogInvestigatorText.RoundTime(at - start) : at.ToString("HH:mm:ss");
    }

    /// <summary>A search for exactly these logs, to show what a report line stands on.</summary>
    public static LogQuery? IdsQuery(IEnumerable<int> ids)
    {
        var list = ids.Distinct().Take(ServerDbBase.InvestigatorIdCap).ToArray();
        return list.Length == 0 ? null : new LogQuery { Ids = list, Ascending = true };
    }

    private static LogRef? First(LogRow row, string[] keys, int? exclude = null, int? excludeToo = null)
    {
        foreach (var key in keys)
        {
            foreach (var reference in row.Refs)
            {
                if (reference.Key == key && reference.Id != exclude && reference.Id != excludeToo)
                    return reference;
            }
        }

        return null;
    }

    /// <summary>The side of a log a ref is on, for the role filter.</summary>
    public static LogRole RoleOf(string key)
    {
        if (AttackerKeys.Contains(key))
            return LogRole.Attacker;

        return VictimKeys.Contains(key) ? LogRole.Victim : LogRole.Any;
    }

    /// <summary>A participant: their player when they have one, otherwise the entity.</summary>
    private static string Identity(Guid? player, int entity)
    {
        return player is { } id ? id.ToString() : $"e{entity}";
    }

    private static string Label(LogRef reference)
    {
        return reference.Name ?? reference.Id.ToString();
    }
}
