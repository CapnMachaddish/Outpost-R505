#nullable enable
using Content.Shared._WG.Xenonids.Construction.EggMorpher;
using Content.Shared._WG.Xenonids.Projectile.Parasite;
using Content.Shared._WG.Xenonids.Destrain;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

[TestFixture]
public sealed class XenoHiveControlsTest
{
    [Test]
    public async Task MorpherKeepsParasitesThatDoNotFit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var carrier = ent.SpawnAttachedTo("CMXenoCarrier", map.GridCoords);
            var uid = ent.SpawnAttachedTo("HiveEggMorpherXeno", map.GridCoords);
            var storage = ent.GetComponent<XenoParasiteThrowerComponent>(carrier);
            var morpher = ent.GetComponent<EggMorpherComponent>(uid);
            storage.CurParasites = storage.MaxParasites - 1;
            morpher.CurParasites = 4;
            var system = ent.System<EggMorpherSystem>();
            system.EggMorpherEmpty((uid, morpher), (carrier, storage));
            Assert.That(storage.CurParasites, Is.EqualTo(storage.MaxParasites));
            Assert.That(morpher.CurParasites, Is.EqualTo(3));
            system.EggMorpherEmpty((uid, morpher), (carrier, storage));
            Assert.That(morpher.CurParasites, Is.EqualTo(3));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrainResetPreservesObserver()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var strain = ent.SpawnAttachedTo("RMCXenoRunnerAcider", map.GridCoords);
            var ghost = ent.SpawnAttachedTo("MobObserver", map.GridCoords);
            var reset = ent.GetComponent<XenoDestrainComponent>(strain);
            Assert.That(reset.DestrainTo.Id, Is.EqualTo("CMXenoRunner"));
            var cooldown = reset.Cooldown;
            Assert.That(cooldown.TotalMinutes, Is.EqualTo(40));
            ent.System<FollowerSystem>().StartFollowingEntity(ghost, strain);
            var runner = ent.System<XenoEvolutionSystem>().DevolveInto(strain, reset.DestrainTo);
            Assert.That(ent.GetComponent<FollowerComponent>(ghost).Following, Is.EqualTo(runner));
        });

        await pair.CleanReturnAsync();
    }
}
