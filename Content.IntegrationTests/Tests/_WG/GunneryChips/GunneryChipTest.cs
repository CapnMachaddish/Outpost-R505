#nullable enable
using System.Linq;
using Content.Server._Mono.FireControl;
using Content.Server._WG.GunneryChips;
using Content.Shared.Interaction;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.GunneryChips;

/// <summary>Gunnery chips fit into a server up to the limit, and wreck crates come packed with guns or chips.</summary>
[TestFixture]
[TestOf(typeof(WGGunneryChipSystem))]
public sealed class GunneryChipTest
{
    [Test]
    public async Task ChipsRaiseAServersProcessingPowerUpToTheLimit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var gunnery = entMan.SpawnAttachedTo("GunneryServerLow", map.GridCoords);
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var comp = entMan.GetComponent<FireControlServerComponent>(gunnery);
            var start = comp.ProcessingPower;
            var interaction = server.System<SharedInteractionSystem>();

            foreach (var id in new[] { "WGGunneryChipBasic", "WGGunneryChipAdvanced", "WGGunneryChipMilitary", "WGGunneryChipMilitary" })
            {
                var chip = entMan.SpawnAttachedTo(id, map.GridCoords);
                var ev = new InteractUsingEvent(user, chip, gunnery, entMan.GetComponent<TransformComponent>(gunnery).Coordinates);
                entMan.EventBus.RaiseLocalEvent(gunnery, ev);
            }

            Assert.That(comp.ProcessingPower, Is.EqualTo(start + 6 + 12 + 24), "Three chips should fit and the fourth be refused.");
            Assert.That(entMan.GetComponent<WGGunneryChipsComponent>(gunnery).Fitted, Is.EqualTo(WGGunneryChipSystem.MaxChips));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WreckCratesComePacked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var containers = server.System<SharedContainerSystem>();
            for (var i = 0; i < 10; i++)
            {
                var guns = entMan.SpawnAttachedTo("WGWreckShipgunCrate", map.GridCoords);
                var packed = containers.GetContainer(guns, "entity_storage").ContainedEntities
                    .Select(item => entMan.GetComponent<MetaDataComponent>(item).EntityPrototype!.ID).ToList();
                Assert.That(packed.Count(id => id.StartsWith("WGFlatpackTurret")), Is.EqualTo(1), "An armament crate holds one gun.");
                Assert.That(packed.Count(id => id.StartsWith("WGFlatpackHardpoint")), Is.EqualTo(1), "...and the hardpoint it mounts on.");

                // A found record (LostWorlds) may lie among them.
                var chips = entMan.SpawnAttachedTo("WGWreckGunneryChipCrate", map.GridCoords);
                var boards = containers.GetContainer(chips, "entity_storage").ContainedEntities
                    .Where(item => !entMan.GetComponent<MetaDataComponent>(item).EntityPrototype!.ID.StartsWith("WGLostWorlds")).ToList();
                Assert.That(boards.All(chip => entMan.HasComponent<WGGunneryChipComponent>(chip)), Is.True);
                Assert.That(boards, Has.Count.InRange(1, 2));
            }
        });
        await pair.CleanReturnAsync();
    }
}
