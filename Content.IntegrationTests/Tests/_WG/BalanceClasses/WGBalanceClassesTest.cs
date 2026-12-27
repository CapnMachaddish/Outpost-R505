#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.BalanceClasses;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BalanceClasses;

/// <summary>
/// The groups and the written results make sense, and the arena still tells a strong weapon from a weak one. A new or
/// changed weapon fails nothing here: it only has no fresh row until the arena runs again.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBalanceMath))]
public sealed class WGBalanceClassesTest
{
    private static readonly ProtoId<WGBalanceGroupPrototype> Melee = "WGBalanceMelee";
    private static readonly EntProtoId Jack = "MaintenanceJack";
    private static readonly EntProtoId Kanabo = "WGOniClubStudded";

    [Test]
    public async Task GroupsAndResultsAreSound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ProtoMan;
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var situation in prototypes.EnumeratePrototypes<WGBalanceSituationPrototype>())
                {
                    Assert.That(loc.HasString(situation.Name), $"{situation.ID} has no name");
                    Assert.That(prototypes.HasIndex<EntityPrototype>(situation.Target), $"{situation.ID} has no target");
                    Assert.That(situation.Armor.Values.All(a => prototypes.HasIndex<EntityPrototype>(a)), $"{situation.ID} wears nothing real");
                    Assert.That(situation.TimeLimit, Is.GreaterThan(0f), situation.ID);
                    Assert.That(situation.Targets, Is.GreaterThan(0), situation.ID);
                }

                foreach (var group in prototypes.EnumeratePrototypes<WGBalanceGroupPrototype>())
                {
                    Assert.That(loc.HasString(group.Name), $"{group.ID} has no name");
                    Assert.That(group.Situations.Keys.All(s => prototypes.HasIndex(s)), $"{group.ID} names an unknown situation");
                    Assert.That(group.Screen.All(group.Situations.ContainsKey), $"{group.ID} screens in a situation it isn't measured in");
                    Assert.That(group.Situations.Values.All(s => s > 0f), $"{group.ID} needs a time above 0 for each situation");
                    Assert.That(group.Bands.Prepend(group.Floor), Is.Ordered.Ascending, $"{group.ID}'s bands go up");
                    Assert.That(group.Bands, Has.Count.EqualTo(4), $"{group.ID} makes five classes");
                    Assert.That(group.Relevant.Overlaps(group.Ignored), Is.False, $"{group.ID} both counts and ignores a component");
                }

                foreach (var entry in prototypes.EnumeratePrototypes<WGBalanceEntryPrototype>())
                {
                    Assert.That(entry.Items.Count + entry.Parents.Count, Is.GreaterThan(0), $"{entry.ID} is about nothing");
                    foreach (var id in entry.Items.Select(i => i.Id).Concat(entry.Parents))
                    {
                        Assert.That(prototypes.HasMapping<EntityPrototype>(id), $"{entry.ID} names {id}, which is gone");
                    }
                }

                var seen = new HashSet<string>();
                foreach (var result in prototypes.EnumeratePrototypes<WGBalanceResultPrototype>())
                {
                    var classes = prototypes.Index(result.Group).Bands.Count + 1;
                    Assert.That(result.Class, Is.InRange(WGBalanceMath.NotAWeapon, classes), result.ID);
                    Assert.That(result.Items.Count + result.NotWeapons.Count, Is.GreaterThan(0), $"{result.ID} stands for nothing");
                    foreach (var item in result.Items.Concat(result.NotWeapons))
                    {
                        Assert.That(prototypes.HasIndex<EntityPrototype>(item),
                            $"{item} is gone. Take it off {result.ID} in results.yml, or run the arena again.");
                        Assert.That(seen.Add(item), $"{item} is in two rows");
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The comparison that started all this: a jack hits harder than an Oni's best club.</summary>
    [Test]
    public async Task TheJackBeatsTheStuddedKanabo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var subjects = new List<WGBalanceSubject>();
        await server.WaitPost(() =>
        {
            var both = new[] { Jack, Kanabo };
            subjects.AddRange(new WGBalanceCatalogue(pair).Subjects(server.ProtoMan.Index(Melee)).Where(s => s.Items.Any(both.Contains)));
        });
        Assert.That(subjects, Has.Count.EqualTo(2));

        var rows = await WGBalanceArenaTest.Measure(pair, subjects, 20, repeats: 3);
        WGBalanceReport.Grade(rows, new Dictionary<string, int>(), new HashSet<string>());
        foreach (var row in rows)
        {
            TestContext.Out.WriteLine(WGBalanceReport.Line(row));
        }

        var jack = rows.Single(r => r.Subject.Items.Contains(Jack));
        var kanabo = rows.Single(r => r.Subject.Items.Contains(Kanabo));
        Assert.Multiple(() =>
        {
            Assert.That(jack.Fault ?? kanabo.Fault, Is.Null);
            Assert.That(jack.Strength, Is.GreaterThan(kanabo.Strength));
        });
        await pair.CleanReturnAsync();
    }
}
