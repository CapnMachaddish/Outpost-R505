#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Guards the rule that numob is the one brain for the mobs it runs: no Wolfgate module outside numob writes combat
/// components, aggro or steering, except the modules listed here with the reason they may.
/// </summary>
[TestFixture]
public sealed class NumobSingleBrainTest
{
    /// <summary>Second-brain writes, by name.</summary>
    private static readonly (string Rule, Regex Pattern)[] Rules =
    {
        ("combat", new Regex(@"(RemComp|RemCompDeferred|EnsureComp|AddComp)\s*<\s*NPC(Ranged|Melee)CombatComponent\s*>", RegexOptions.Compiled)),
        ("aggro", new Regex(@"\.(AggroEntity|DeAggroEntity)\s*\(", RegexOptions.Compiled)),
        ("steering", new Regex(@"_steering\.Register\s*\(", RegexOptions.Compiled)),
    };

    /// <summary>Files under Content.Server/_WG allowed a rule, with why.</summary>
    private static readonly Dictionary<(string File, string Rule), string> Allowed = new()
    {
        [("Xenonids/Wild/WGXenoGuardSystem.cs", "combat")] = "the wild guard root drops nested targets outside the conversion roots",
        [("ShipSquatters/WGShipSquatterSystem.cs", "combat")] = "squatters run their own scripted brain; no numob family takes them",
        [("ShipSquatters/WGShipSquatterSystem.cs", "aggro")] = "squatters run their own scripted brain; no numob family takes them",
        [("ShipSquatters/WGShipSquatterSystem.cs", "steering")] = "squatters run their own scripted brain; no numob family takes them",
        [("Strangers/WGStrangerSystem.cs", "aggro")] = "strangers keep their HTN off while they talk and hand over when they turn hostile",
        [("Strangers/WGStrangerSystem.cs", "steering")] = "strangers keep their HTN off while they talk and hand over when they turn hostile",
        [("Fauna/FaunaMeleeEffectSystem.cs", "aggro")] = "fauna run their own roots, not numob",
        [("ShipCommand/WGShipSentrySystem.cs", "aggro")] = "sentries are turrets, not mobs",
        [("Vehicles/Npc/VehicleOccupantFactionSystem.cs", "aggro")] = "carries a grudge from an occupant to his vehicle; numob reads the same aggro",
        [("Vehicles/Npc/WGNpcBoardingSystem.cs", "steering")] = "switches the HTN off while it walks a boarder to a vehicle door",
        [("Cowardice/WGCowardiceSystem.cs", "steering")] = "steers only while the coward's HTN is off",
        [("Remade/Roster/WGSkirmishOperator.cs", "steering")] = "Remade keep their own director and trees, an explicit exception to numob",
    };

    /// <summary>No module outside numob writes combat components, aggro or steering unless it is allowed here.</summary>
    [Test]
    public void OnlyNumobDrivesTheMobsItRuns()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SpaceStation14.slnx")))
            root = root.Parent;
        Assert.That(root, Is.Not.Null, "the repository root was not found");

        var wg = Path.Combine(root!.FullName, "Content.Server", "_WG");
        var found = new HashSet<(string File, string Rule)>();
        foreach (var path in Directory.EnumerateFiles(wg, "*.cs", SearchOption.AllDirectories))
        {
            var file = Path.GetRelativePath(wg, path).Replace('\\', '/');
            if (file.StartsWith("Numob/"))
                continue;

            var text = File.ReadAllText(path);
            foreach (var (rule, pattern) in Rules)
            {
                if (pattern.IsMatch(text))
                    found.Add((file, rule));
            }
        }

        var unallowed = found.Where(hit => !Allowed.ContainsKey(hit)).Select(hit => $"{hit.File} ({hit.Rule})").ToList();
        var stale = Allowed.Keys.Where(key => !found.Contains(key)).Select(key => $"{key.File} ({key.Rule})").ToList();
        Assert.Multiple(() =>
        {
            Assert.That(unallowed, Is.Empty,
                "a module outside numob drives combat, aggro or steering; configure numob instead, or allow it here with a reason");
            Assert.That(stale, Is.Empty, "an allow-list entry no longer matches its file; remove it");
        });
    }
}
