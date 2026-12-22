#nullable enable
using System.Linq;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._WG.Augments;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>Species that can't buy the sole sensors avoid floor traps by nature (report 2588), and nothing else they step on.</summary>
[TestFixture]
[TestOf(typeof(WGNaturalTrapAvoiderSystem))]
public sealed class NaturalTrapAvoiderTest
{
    private static readonly string[] Traps =
        ["LandMineExplosive", "WGLandMineExplosive", "Mousetrap", "WGRemadeSnare", "XenoTrapperTrap", "TrashBananaPeel"];

    /// <summary>Step triggers that aren't traps.</summary>
    private static readonly string[] Others =
        ["WGXenoEggWild", "XenoResinHole", "FloorWaterEntity", "FloorLiquidFrezonEntity", "LavaFountainLargeRound", "WGWeighingScale"];

    [Test]
    public async Task SpeciesBarredFromTheSolesDontTripMines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var id in Traps.Concat(Others))
                Assert.That(Cancelled(id, human), Is.False, $"Something else keeps a human from stepping on {id}.");
            Assert.That(OpensEgg(human), Is.True, "An egg ignores a human.");

            foreach (var sole in new[] { "WGAugmentLeftThreatSole", "WGAugmentRightThreatSole" })
            {
                var barred = prototypes.Index<WGAugmentPrototype>(sole).SpeciesBlacklist;
                Assert.That(barred, Does.Contain(new ProtoId<SpeciesPrototype>("Tajaran")));
                foreach (var species in barred)
                {
                    var body = entities.SpawnAttachedTo(prototypes.Index(species).Prototype, map.GridCoords);
                    foreach (var id in Traps)
                        Assert.That(Cancelled(id, body), Is.True, $"{species} can't buy {sole} and sets off {id}.");
                    foreach (var id in Others)
                        Assert.That(Cancelled(id, body), Is.False, $"{id} ignores {species}.");
                    Assert.That(OpensEgg(body), Is.True, $"An egg ignores {species}.");
                    entities.DeleteEntity(body);
                }
            }

            // Soles fitted anyway, from a specialist kit, do all they do for others, and losing them leaves the species' own.
            var tajaran = entities.SpawnAttachedTo("MobTajaran", map.GridCoords);
            Assert.That(entities.HasComponent<TrapAvoiderComponent>(tajaran), Is.False, "Losing a fitted sole would take the species' own away.");
            entities.AddComponent<TrapAvoiderComponent>(tajaran);
            Assert.That(OpensEgg(tajaran), Is.False, "Fitted soles no longer keep an egg shut.");
            entities.RemoveComponent<TrapAvoiderComponent>(tajaran);
            Assert.That(Cancelled("LandMineExplosive", tajaran), Is.True, "A Tajaran that lost its soles sets off mines.");

            bool Cancelled(string id, EntityUid body)
            {
                return Step(id, body).Cancelled;
            }

            bool OpensEgg(EntityUid body)
            {
                var ev = Step("WGXenoEggWild", body);
                return ev.Continue && !ev.Cancelled;
            }

            StepTriggerAttemptEvent Step(string id, EntityUid body)
            {
                var trigger = entities.SpawnAttachedTo(id, map.GridCoords);
                var ev = new StepTriggerAttemptEvent { Source = trigger, Tripper = body };
                entities.EventBus.RaiseLocalEvent(trigger, ref ev);
                entities.DeleteEntity(trigger);
                return ev;
            }
        });

        await pair.CleanReturnAsync();
    }
}
