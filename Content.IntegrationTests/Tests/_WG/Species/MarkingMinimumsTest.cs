using System.Collections.Generic;
using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>Every species takes at least 6 head markings and 2 tails, horns and ears, unless it takes none at all.</summary>
[TestFixture]
[TestOf(typeof(MarkingSet))]
public sealed class MarkingMinimumsTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: markingPoints
  id: WGTestMinimumPoints
  points:
    Head:
      points: 4
      required: false
    HeadTop:
      points: 4
      required: false
    Tail:
      points: 0
      required: false
    Snout:
      points: 1
      required: false
";

    private static readonly Dictionary<MarkingCategories, int> Minimums = new()
    {
        { MarkingCategories.Head, 6 },
        { MarkingCategories.HeadTop, 2 },
        { MarkingCategories.HeadSide, 2 },
        { MarkingCategories.Tail, 2 },
    };

    [Test]
    public async Task PointsAreRaisedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var markings = server.ResolveDependency<MarkingManager>();

        await server.WaitAssertion(() =>
        {
            var set = new MarkingSet("WGTestMinimumPoints", markings, proto);
            Assert.Multiple(() =>
            {
                Assert.That(set.PointsLeft(MarkingCategories.Head), Is.EqualTo(6));
                Assert.That(set.PointsLeft(MarkingCategories.HeadTop), Is.EqualTo(4), "A higher limit was lowered.");
                Assert.That(set.PointsLeft(MarkingCategories.HeadSide), Is.EqualTo(-1), "An unlisted category was limited.");
                Assert.That(set.PointsLeft(MarkingCategories.Tail), Is.EqualTo(0), "A closed category was opened.");
                Assert.That(set.PointsLeft(MarkingCategories.Snout), Is.EqualTo(1), "Snout was raised.");
                Assert.That(set.PointsLeft(MarkingCategories.UndergarmentTop), Is.EqualTo(1), "Underwear was raised.");
                Assert.That(proto.Index<MarkingPointsPrototype>("WGTestMinimumPoints").Points[MarkingCategories.Head].Points, Is.EqualTo(4),
                    "The prototype changed.");

                foreach (var points in proto.EnumeratePrototypes<MarkingPointsPrototype>())
                {
                    var species = new MarkingSet(new List<Marking>(), points.ID, markings, proto);
                    foreach (var (category, minimum) in Minimums)
                    {
                        if (points.Points.TryGetValue(category, out var listed) && listed.Points > 0)
                            Assert.That(species.PointsLeft(category), Is.EqualTo(Math.Max(minimum, listed.Points)), $"{points.ID}: {category}");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Ears picked in place of the required ones don't get those beside them, two stay two, and none gets the default.</summary>
    [Test]
    public async Task DefaultsStayOutTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var markings = server.ResolveDependency<MarkingManager>();

        await server.WaitAssertion(() =>
        {
            var humanoids = entities.System<SharedHumanoidAppearanceSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Vulpkanin");
            var fallback = proto.Index<MarkingPointsPrototype>("MobVulpkaninMarkingLimits").Points[MarkingCategories.HeadTop];
            Assert.That(fallback.Required, Is.True, "Precondition: Vulpkanin ears are required.");
            var ears = markings.MarkingsByCategoryAndSpecies(MarkingCategories.HeadTop, "Vulpkanin").Values
                .Where(m => !fallback.DefaultMarkings.Contains(m.ID) && !m.ForcedColoring)
                .OrderBy(m => m.ID, StringComparer.Ordinal)
                .Take(2)
                .Select(m => m.ID)
                .ToArray();
            Assert.That(ears, Has.Length.EqualTo(2));

            string[] Worn(params string[] picked)
            {
                var appearance = profile.Appearance.WithMarkings(picked.Select(id => markings.Markings[id].AsMarking()).ToList());
                var valid = HumanoidCharacterAppearance.EnsureValid(appearance, "Vulpkanin", profile.Sex);
                var mob = entities.Spawn("MobVulpkanin", MapCoordinates.Nullspace);
                humanoids.LoadProfile(mob, profile.WithCharacterAppearance(valid));
                var set = entities.GetComponent<HumanoidAppearanceComponent>(mob).MarkingSet;
                var worn = set.TryGetCategory(MarkingCategories.HeadTop, out var list) ? list.Select(m => m.MarkingId).ToArray() : Array.Empty<string>();
                entities.DeleteEntity(mob);
                return worn;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Worn(ears[0]), Is.EqualTo(new[] { ears[0] }), "The default ears joined the ones picked.");
                Assert.That(Worn(ears), Is.EqualTo(ears), "Two pairs of ears don't both stay on.");
                Assert.That(Worn(), Is.EqualTo(fallback.DefaultMarkings), "A character without ears doesn't get the default.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
