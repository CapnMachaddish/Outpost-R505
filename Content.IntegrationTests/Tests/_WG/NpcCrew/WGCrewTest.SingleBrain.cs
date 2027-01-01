#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>
/// Guards the rule that numob alone decides for NPC crew: crew code configures numob through traits, events and jobs,
/// and never picks targets or drives combat and steering beside it.
/// </summary>
public sealed partial class WGCrewTest
{
    // NpcCrew code that adds or strips a combat component is a second brain driving the fight.
    private static readonly Regex CombatWrite = new(
        @"(RemComp|RemCompDeferred|EnsureComp|AddComp)\s*<\s*NPC(Ranged|Melee)CombatComponent\s*>", RegexOptions.Compiled);

    // Steering, pathfinding, combat and NPC core code that branch on crew are crew hooks inside the systems numob drives.
    private static readonly Regex CrewGate = new(@"\bWGCrewComponent\b", RegexOptions.Compiled);
    private static readonly Regex DrivenSystem = new(
        @"partial\s+class\s+(NPCSteeringSystem|NPCCombatSystem|PathfindingSystem|NPCSystem|NPCUtilitySystem|HTNSystem)\b",
        RegexOptions.Compiled);

    /// <summary>A Wolfgate marker comment in C#: its module, and whether it opens a block.</summary>
    private static readonly Regex MarkerPattern = new(@"//\s*WOLFGATE(?:\((?<module>\w+)\))?(?<start>\s+START)?", RegexOptions.Compiled);

    // Crew types or namespaces named in code.
    private static readonly Regex CrewReference = new(@"\bWGCrew\w*|\b_WG\.NpcCrew\b|\bNpcCrew\.\w", RegexOptions.Compiled);

    // Combat and steering machinery that only numob's marked edits may drive.
    private static readonly Regex CombatSteeringReference = new(
        @"\bNPC(Ranged|Melee)CombatComponent\b|\bNPC(Steering|Combat)System\b|\bPathfindingSystem\b|\b_steering\b|\b_combat\b",
        RegexOptions.Compiled);

    // Upstream fight operators that skip numob's targeting when a Wolfgate tree calls them itself.
    private static readonly Regex UpstreamCombatOperator = new(@"!type:(MeleeOperator|RangedOperator)\b", RegexOptions.Compiled);

    private static readonly Regex CompoundStart = new(@"^- type:\s*htnCompound\s*$", RegexOptions.Compiled);
    private static readonly Regex YamlRoot = new(@"^\s+root:\s*(\S+)\s*$", RegexOptions.Compiled);
    private static readonly Regex YamlId = new(@"^\s+id:\s*(\S+)", RegexOptions.Compiled);
    private static readonly Regex YamlTask = new(@"^\s+task:\s*(\S+)", RegexOptions.Compiled);

    /// <summary>The upstream NPC files whose Wolfgate marked edits are checked for crew, combat and steering logic.</summary>
    private static readonly string[] NpcSystemFiles =
    {
        "Content.Server/NPC/Systems/NPCSystem.cs",
        "Content.Server/NPC/Systems/NPCUtilitySystem.cs",
    };

    /// <summary>NpcCrew-tagged marked edits allowed in <see cref="NpcSystemFiles"/>, by file and code, with why.</summary>
    private static readonly Dictionary<(string File, string Code), string> CrewMarkerAllowed = new()
    {
        [("Content.Server/NPC/Systems/NPCSystem.cs", "if (HasComp<ActorComponent>(uid))")] =
            "a played mob is never woken; a wake guard, not combat or steering",
    };

    /// <summary>Wolfgate compounds outside numob roots that may call the upstream fight operators, with why.</summary>
    private static readonly Dictionary<string, string> FightsOutsideNumob = new()
    {
        ["WGXenoGuardAttackCompound"] = "wild xenos keep WGXenoGuardCompound and its nested-host exclusions outside the conversion roots",
        ["FaunaMaulCompound"] = "a fauna mob's own root; fauna are not numob mobs",
        ["FaunaXrayHostileCompound"] = "a fauna mob's own root; fauna are not numob mobs",
        ["PolarisHooliganCrabCompound"] = "a fauna mob's own root; fauna are not numob mobs",
    };

    /// <summary>
    /// Modules whose mobs numob never runs, which may write upstream keys numob shares (such as <c>Target</c>) on their
    /// own brains, with why.
    /// </summary>
    private static readonly Dictionary<string, string> OwnBrainModules = new()
    {
        ["Content.Server/_WG/ShipSquatters/"] = "squatters run their own scripted brain; no numob family takes them",
        ["Content.Server/_WG/Remade/"] = "Remade keep their own director and trees, an explicit exception to numob",
    };

    /// <summary>
    /// No crew code writes combat components; no steering, pathfinding, combat or NPC core code branches on crew; the
    /// NPC core's marked edits hold no crew logic, nor combat or steering logic of another module; numob trees fight
    /// only through numob's own compounds; and only numob writes numob's blackboard keys.
    /// </summary>
    [Test]
    public void CrewCodeLeavesCombatAndSteeringToNumob()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SpaceStation14.slnx")))
            root = root.Parent;
        Assert.That(root, Is.Not.Null, "the repository root was not found");

        var crew = Path.Combine(root!.FullName, "Content.Server", "_WG", "NpcCrew");
        var writers = Directory.EnumerateFiles(crew, "*.cs", SearchOption.AllDirectories)
            .Where(file => CombatWrite.IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(root.FullName, file))
            .ToList();
        Assert.That(writers, Is.Empty, "crew code adds or strips NPC combat components; numob's combat compounds own them");

        var server = Path.Combine(root.FullName, "Content.Server");
        var gated = Directory.EnumerateFiles(server, "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file) is var text && DrivenSystem.IsMatch(text) && CrewGate.IsMatch(text))
            .Select(file => Path.GetRelativePath(root.FullName, file))
            .ToList();
        Assert.That(gated, Is.Empty, "steering, pathfinding, combat or the NPC core branch on crew; gate on numob components instead");

        Assert.That(MarkedEditViolations(root.FullName), Is.Empty,
            "a marked edit in the NPC core holds crew logic, or combat or steering logic of a module other than Numob");
        Assert.That(NumobRootViolations(root.FullName), Is.Empty,
            "a Wolfgate HTN tree calls the upstream melee or ranged operator outside numob's own compounds");
        Assert.That(NumobKeyWriters(root.FullName), Is.Empty,
            "code outside numob writes a numob blackboard key; numob alone sets them");
    }

    /// <summary>Each line a Wolfgate marker covers, with the module the marker names (empty for a standalone edit).</summary>
    private static IEnumerable<(int Line, string Module, string Code)> MarkedLines(string[] lines)
    {
        string? block = null;
        string? carried = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Contains("WOLFGATE END"))
            {
                block = null;
                continue;
            }

            var marker = MarkerPattern.Match(line);
            var code = marker.Success ? line[..marker.Index] : line;
            var own = marker.Success ? marker.Groups["module"].Value : null;
            if (block != null)
            {
                yield return (i + 1, own ?? block, code);
                continue;
            }

            if (carried != null)
            {
                if (marker.Groups["start"].Success)
                {
                    carried = null;
                    block = own;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    carried = null;
                    continue;
                }

                yield return (i + 1, own ?? carried, code);
                continue;
            }

            if (own == null)
                continue;
            if (marker.Groups["start"].Success)
                block = own;
            else if (!string.IsNullOrWhiteSpace(code))
                yield return (i + 1, own, code);
            else
                carried = own;
        }
    }

    /// <summary>Marked edits in the NPC core that name crew code, drive combat or steering for another module, or are crew hooks not allowed.</summary>
    private static List<string> MarkedEditViolations(string root)
    {
        var violations = new List<string>();
        foreach (var file in NpcSystemFiles)
        {
            var path = Path.Combine(root, file);
            Assert.That(File.Exists(path), $"{file} was not found");
            foreach (var (line, module, code) in MarkedLines(File.ReadAllLines(path)))
            {
                var trimmed = code.Trim();
                if (CrewReference.IsMatch(code))
                    violations.Add($"{file}:{line} ({module}) names crew code: {trimmed}");
                if (module != "Numob" && CombatSteeringReference.IsMatch(code))
                    violations.Add($"{file}:{line} ({module}) drives combat or steering outside numob: {trimmed}");
                if (module == "NpcCrew" && !CrewMarkerAllowed.ContainsKey((file, trimmed)))
                    violations.Add($"{file}:{line} is a crew hook in the NPC core: {trimmed}");
            }
        }

        return violations;
    }

    /// <summary>
    /// Compounds a numob root reaches that call the upstream fight operators outside numob's own prototypes, and
    /// Wolfgate compounds elsewhere that call them without an entry in <see cref="FightsOutsideNumob"/>.
    /// </summary>
    private static List<string> NumobRootViolations(string root)
    {
        var compounds = new Dictionary<string, (string File, List<string> Tasks, bool Fights)>();
        var rootIds = new HashSet<string> { NumobSystem.DefaultRoot.Id, "WGCrewCompound" };
        var prototypes = Path.Combine(root, "Resources", "Prototypes");
        foreach (var path in Directory.EnumerateFiles(prototypes, "*.yml", SearchOption.AllDirectories))
        {
            var file = Path.GetRelativePath(root, path).Replace('\\', '/');
            string? id = null;
            var tasks = new List<string>();
            var fights = false;
            var inCompound = false;
            foreach (var line in File.ReadLines(path))
            {
                if (line.StartsWith("- "))
                {
                    Close();
                    inCompound = CompoundStart.IsMatch(line);
                }

                // A numob component or mob family names its root; names that are no compound, such as a body's, drop out below.
                if (YamlRoot.Match(line) is { Success: true } named)
                    rootIds.Add(named.Groups[1].Value);
                if (!inCompound)
                    continue;

                if (id == null && YamlId.Match(line) is { Success: true } idMatch)
                    id = idMatch.Groups[1].Value;
                else if (YamlTask.Match(line) is { Success: true } task)
                    tasks.Add(task.Groups[1].Value);
                fights |= UpstreamCombatOperator.IsMatch(line);
            }

            Close();

            void Close()
            {
                if (inCompound && id != null)
                    compounds[id] = (file, tasks, fights);
                id = null;
                tasks = new List<string>();
                fights = false;
                inCompound = false;
            }
        }

        Assert.That(compounds, Does.ContainKey(NumobSystem.DefaultRoot.Id), "the numob root compound was not found");
        Assert.That(compounds, Does.ContainKey("WGCrewCompound"), "the crew root compound was not found");

        var reached = new HashSet<string>();
        var open = new Stack<string>(rootIds.Where(compounds.ContainsKey));
        while (open.TryPop(out var next))
        {
            if (!reached.Add(next))
                continue;
            foreach (var task in compounds[next].Tasks.Where(compounds.ContainsKey))
                open.Push(task);
        }

        var violations = new List<string>();
        foreach (var (id, (file, _, fights)) in compounds)
        {
            if (!fights || file.StartsWith("Resources/Prototypes/_WG/Numob/"))
                continue;
            if (reached.Contains(id))
                violations.Add($"{id} ({file}) is reached from a numob root and fights with an upstream operator");
            else if (file.StartsWith("Resources/Prototypes/_WG/") && !FightsOutsideNumob.ContainsKey(id))
                violations.Add($"{id} ({file}) fights with an upstream operator outside numob and has no allow-list entry");
        }

        return violations;
    }

    /// <summary>Server code outside numob, and upstream lines not marked for Numob, that set or remove a numob blackboard key.</summary>
    private static List<string> NumobKeyWriters(string root)
    {
        var keys = typeof(NumobBlackboard).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => $"NumobBlackboard\\.{field.Name}\\b|\"{Regex.Escape((string) field.GetRawConstantValue()!)}\"")
            .ToList();
        Assert.That(keys, Is.Not.Empty, "NumobBlackboard declares no keys, so the scan checks nothing");
        var write = new Regex($"\\b(SetValue|Remove|TryAdd)\\s*(<[^<>()]*>)?\\s*\\(\\s*({string.Join("|", keys)})");

        var violations = new List<string>();
        var server = Path.Combine(root, "Content.Server");
        foreach (var path in Directory.EnumerateFiles(server, "*.cs", SearchOption.AllDirectories))
        {
            var file = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (file.StartsWith("Content.Server/obj/") || file.StartsWith("Content.Server/bin/")
                || file.StartsWith("Content.Server/_WG/Numob/")
                || OwnBrainModules.Keys.Any(file.StartsWith))
                continue;

            var lines = File.ReadAllLines(path);
            if (!lines.Any(write.IsMatch))
                continue;

            // An upstream file may write a key only on lines marked for Numob; another Wolfgate module never may.
            var numob = file.StartsWith("Content.Server/_WG/")
                ? new HashSet<int>()
                : MarkedLines(lines).Where(marked => marked.Module == "Numob").Select(marked => marked.Line).ToHashSet();
            for (var i = 0; i < lines.Length; i++)
            {
                if (write.IsMatch(lines[i]) && !numob.Contains(i + 1))
                    violations.Add($"{file}:{i + 1}: {lines[i].Trim()}");
            }
        }

        return violations;
    }

    /// <summary>A crewman in a fight goes after numob's hostile and nothing else.</summary>
    [Test]
    public async Task FightingCrewTargetIsNumobsHostile()
    {
        var deck = await CreateDeck(new Vector2(6, 120), 9, gravity: true);
        // A hostile he was told of and finds no path to is forgotten, so the deck's navmesh comes first.
        await RunTicks(Ticks(1));
        EntityUid hand = default, hostile = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            hand = ConvoyCrew(deck, "WGCrewDeckhand", "brain", new Vector2(1.5f));
            SEntMan.GetComponent<HTNComponent>(hand).Enabled = true;
            hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(5.5f, 1.5f)));
            PointOut(hand, hostile);
        });

        var fought = false;
        await StayAwake(async () =>
        {
            for (var i = 0; i < 20; i++)
            {
                await RunTicks(10);
                await Server.WaitAssertion(() =>
                {
                    if (!SEntMan.GetComponent<HTNComponent>(hand).Blackboard.TryGetValue<EntityUid>("Target", out var target, SEntMan))
                        return;

                    fought = true;
                    Assert.That(target, Is.EqualTo(SEntMan.GetComponent<MobSensesComponent>(hand).Hostile),
                        $"the crewman's target is not numob's hostile. {Describe(hand)}");
                });
            }
        });

        Assert.That(fought, Is.True, $"Precondition: the crewman fought the hostile in sight. {Describe(hand)}");
        await Server.WaitPost(() => SEntMan.DeleteEntity(hostile));
    }
}
