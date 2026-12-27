#nullable enable
using Content.Server.Carrying;
using Content.Shared._WG.Xenonids.Devour;
using Content.Shared.DoAfter;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>A xeno devours a pulled human by toggling the pull, as in RMC-14.</summary>
[TestFixture]
public sealed class XenoDevourTest
{
    [Test]
    public async Task PullToggleStartsDevour()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var pulling = entities.System<PullingSystem>();
        var map = await pair.CreateTestMap();

        EntityUid drone = default;
        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            drone = entities.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.That(entities.HasComponent<DevourableComponent>(human), "Species can be devoured.");
            Assert.That(entities.HasComponent<XenoDevourComponent>(drone));
            Assert.That(pulling.TryStartPull(drone, human), "The drone grabs the human.");
            Assert.That(entities.GetComponent<PullerComponent>(drone).Pulling, Is.EqualTo(human));

            pulling.TogglePull(drone, entities.GetComponent<PullerComponent>(drone));
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<ActiveDoAfterComponent>(drone), "Toggling the pull starts the devour do-after.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A xeno can't drag a dead body, so it can't pick one up and carry it either (report 2601).</summary>
    [Test]
    public async Task XenoCantCarryTheDead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var carrying = entities.System<CarryingSystem>();
            var xeno = entities.SpawnAttachedTo("CMXenoPraetorian", map.GridCoords);
            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(carrying.CanCarry(xeno, human), "A living host can still be carried.");

            entities.System<MobStateSystem>().ChangeMobState(human, MobState.Dead);
            Assert.That(carrying.CanCarry(xeno, human), Is.False, "The Praetorian picked up a dead body.");
        });

        await pair.CleanReturnAsync();
    }
}
