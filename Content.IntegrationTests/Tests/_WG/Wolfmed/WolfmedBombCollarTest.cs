#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Wolfmed.Explosion;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>A bomb collar takes the head of whoever wears it, and only of whoever wears it.</summary>
[TestFixture]
[TestOf(typeof(WolfmedDecapitateWearerOnTriggerSystem))]
public sealed class WolfmedBombCollarTest : WolfmedGameTest
{
    private const string Collar = "ClothingNeckBombCollar";

    [Test]
    public async Task WornCollarDecapitatesTheWearerTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        EntityUid body = default;

        await server.WaitAssertion(() =>
        {
            body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var collar = entities.SpawnAttachedTo(Collar, map.GridCoords);
            Assert.That(entities.System<InventorySystem>().TryEquip(body, collar, "neck", silent: true, force: true), Is.True);
            entities.System<TriggerSystem>().Trigger(collar);
        });

        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var heads = entities.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Head);
            Assert.That(heads.Any(), Is.False, "the collar went off and the wearer kept their head.");
            Assert.That(entities.System<MobStateSystem>().IsDead(body), Is.True, "the wearer survived losing their head.");
        });
    }

    [Test]
    public async Task UnwornCollarSparesTheHeadTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        EntityUid body = default;

        await server.WaitAssertion(() =>
        {
            body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var collar = entities.SpawnAttachedTo(Collar, map.GridCoords);
            entities.System<TriggerSystem>().Trigger(collar);
        });

        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var heads = entities.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Head);
            Assert.That(heads.Any(), Is.True, "a collar on the floor took a bystander's head.");
        });
    }
}
