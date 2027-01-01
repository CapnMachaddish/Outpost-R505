#nullable enable
using System.Numerics;
using Content.Server.Power.Generator;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power.Generator;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI opens, starts and stops the fuel generators on its own ship.</summary>
[TestFixture]
[TestOf(typeof(PortableGeneratorSystem))]
public sealed class WGAiGeneratorTest
{
    [TestCase("PortableGeneratorPacman", "FuelGradePlasma")]
    [TestCase("PortableGeneratorSuperPacman", "FuelGradeUranium")]
    public async Task AiWorksGeneratorTest(string proto, string fuel)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, generator = default;
        await server.WaitAssertion(() =>
        {
            for (var x = 1; x < 6; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            generator = SpawnFuelled(entMan, proto, fuel, new EntityCoordinates(map.Grid.Owner, new Vector2(4.5f, 0.5f)));

            entMan.System<SharedInteractionSystem>().InteractionActivate(brain, generator);
            Assert.That(ui.IsUiOpen(generator, GeneratorComponentUiKey.Key, brain), Is.True, "An AI can't open its ship's generator.");
            ui.RaiseUiMessage(generator, GeneratorComponentUiKey.Key, new PortableGeneratorStartMessage { Actor = brain });
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FuelGeneratorComponent>(generator).On, Is.True, "An AI can't start its ship's generator.");
            ui.RaiseUiMessage(generator, GeneratorComponentUiKey.Key, new PortableGeneratorStopMessage { Actor = brain });
            Assert.That(entMan.GetComponent<FuelGeneratorComponent>(generator).On, Is.False, "An AI can't stop its ship's generator.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Anyone but an AI still needs hands to start one.</summary>
    [TestCase("MobHuman", true)]
    [TestCase("MobMouse", false)]
    public async Task OthersNeedHandsTest(string proto, bool starts)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid generator = default;
        await server.WaitAssertion(() =>
        {
            generator = SpawnFuelled(entMan, "PortableGeneratorPacman", "FuelGradePlasma", map.GridCoords);
            var user = entMan.SpawnAttachedTo(proto, map.GridCoords);
            entMan.System<SharedGodmodeSystem>().EnableGodmode(user);
            entMan.EventBus.RaiseLocalEvent(generator, new PortableGeneratorStartMessage { Actor = user });
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<FuelGeneratorComponent>(generator).On, Is.EqualTo(starts)));
        await pair.CleanReturnAsync();
    }

    /// <summary>A generator that is bolted down, has fuel and starts at the first try.</summary>
    private static EntityUid SpawnFuelled(IEntityManager entMan, string proto, string fuel, EntityCoordinates coords)
    {
        var generator = entMan.SpawnAttachedTo(proto, coords);
        entMan.System<SharedTransformSystem>().AnchorEntity(generator);
#pragma warning disable RA0002
        entMan.GetComponent<PortableGeneratorComponent>(generator).StartChance = 1f;
#pragma warning restore RA0002
        Assert.That(entMan.System<SharedMaterialStorageSystem>().TryChangeMaterialAmount(generator, fuel, 1000), Is.True,
            "Precondition: the generator has fuel.");
        return generator;
    }
}
