using System.Linq;
using Content.Server._Starlight.Shadekin;
using Content.Shared.Body.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>#3056: the glow a cobra gland gives its owner isn't light falling on them.</summary>
[TestFixture]
public sealed class CobraGlandLightTest
{
    [Test]
    public async Task OwnGlowIsNotExposure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var bodies = server.System<SharedBodySystem>();
        EntityUid body = default;

        await server.WaitAssertion(() =>
        {
            body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var heart = bodies.GetBodyOrgans(body).Single(organ => organ.Component.SlotId == "heart").Id;
            var chest = em.GetComponent<TransformComponent>(heart).ParentUid;
            Assert.That(bodies.RemoveOrgan(heart), Is.True);
            Assert.That(bodies.InsertOrgan(chest, em.SpawnAttachedTo("OrganCobraHeart", map.GridCoords), "heart"), Is.True);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedPointLightSystem>().TryGetLight(body, out _), Is.True, "The gland gave no glow.");
            Assert.That(server.System<ShadekinSystem>().GetLightExposure(body), Is.Zero, "Their own glow counts against them.");
        });

        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
