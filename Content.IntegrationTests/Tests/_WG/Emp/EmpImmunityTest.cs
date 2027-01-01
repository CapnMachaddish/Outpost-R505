using System.Numerics;
using Content.Server._WG.Fauna;
using Content.Server.Emp;
using Content.Shared.Emp;
using Content.Shared.Power.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Emp;

/// <summary>
/// An EMP disables ordinary computers but leaves shuttle consoles and APCs running.
/// </summary>
public sealed class EmpImmunityTest
{
    /// <summary>A pulse released during deletion still reaches the other items in the worm.</summary>
    [Test]
    public async Task PulseDuringWormDeletion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var worm = em.SpawnAttachedTo("PolarisMobSpaceWormLong", map.GridCoords);
            var stomach = em.GetComponent<FaunaWormComponent>(worm).Stomach;
            var containers = server.System<SharedContainerSystem>();
            var cell = em.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
            var battery = em.GetComponent<BatteryComponent>(cell);
            Assert.That(battery.CurrentCharge, Is.Positive);

            // EmptyContainer releases the last item first, while the cell is still parented to the worm.
            Assert.That(containers.Insert(cell, stomach), Is.True);
            Assert.That(containers.Insert(em.SpawnAttachedTo("DelayedEMP", map.GridCoords), stomach), Is.True);
            em.DeleteEntity(worm);
            Assert.That(em.EntityExists(cell), Is.True);
            Assert.That(battery.CurrentCharge, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmpSkipsConsolesAndApcs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var map = await pair.CreateTestMap();

        var entManager = server.ResolveDependency<IEntityManager>();
        var emp = entManager.System<EmpSystem>();

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            var console = entManager.SpawnAttachedTo("ComputerShuttle", coords);
            var apc = entManager.SpawnAttachedTo("APCBasic", coords);
            var other = entManager.SpawnAttachedTo("ComputerAlert", coords);

            var battery = entManager.GetComponent<BatteryComponent>(apc);
            var charge = battery.CurrentCharge;

            emp.EmpPulse(coords, 2f, 100000f, TimeSpan.FromSeconds(30));

            Assert.That(entManager.HasComponent<EmpDisabledComponent>(other), Is.True,
                "An ordinary computer should be disabled by the EMP.");
            Assert.That(entManager.HasComponent<EmpDisabledComponent>(console), Is.False,
                "A shuttle console should ignore the EMP.");
            Assert.That(entManager.HasComponent<EmpDisabledComponent>(apc), Is.False,
                "An APC should ignore the EMP.");
            Assert.That(battery.CurrentCharge, Is.EqualTo(charge),
                "An APC's battery should not be drained by the EMP.");
        });

        await pair.CleanReturnAsync();
    }
}
