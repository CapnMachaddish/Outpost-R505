#nullable enable
using System.Linq;
using System.Numerics;
using Content.Shared._WG.RMCCore.Actions;
using Content.Shared._WG.Xenonids.Energy;
using Content.Shared._WG.Xenonids.Fruit.Events;
using Content.Shared._WG.Xenonids.Heal;
using Content.Shared._WG.Xenonids.Leap;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using static Content.IntegrationTests.Tests._WG.Caverns.CavernFixture;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

public sealed partial class XenoPlanetTest
{
    /// <summary>A four-tile leap crosses open ground before returning to ground friction.</summary>
    [TestCase("CMXenoLurker", false, 20)]
    [TestCase("CMXenoRunner", true, 0)]
    public async Task PlanetLeapTravelsAndLands(string caste, bool underground, int cost)
    {
        await using var pair = await PoolManager.GetServerClient();
        var (planet, centre) = await Create(pair, underground: underground);
        var server = pair.Server;
        var entities = planet.Entities;
        var transform = server.System<SharedTransformSystem>();
        EntityUid xeno = default;
        Vector2 origin = default;
        await server.WaitPost(() => xeno = entities.SpawnAttachedTo(caste, planet.At(centre - new Vector2i(2, 0))));
        await server.WaitRunTicks(8);
        await server.WaitAssertion(() =>
        {
            origin = transform.GetWorldPosition(xeno);
            var plasma = entities.GetComponent<XenoPlasmaComponent>(xeno);
            var before = plasma.Plasma;
            var leap = new XenoLeapActionEvent
            {
                Performer = xeno,
                Action = server.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoLeapActionEvent>(xeno).Single(),
                Target = planet.At(centre + new Vector2i(2, 0)),
            };
            entities.EventBus.RaiseLocalEvent(xeno, leap);
            Assert.That(leap.Handled);
            Assert.That(plasma.Plasma, Is.EqualTo(before - cost));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(0.5f));
        await server.WaitAssertion(() =>
        {
            var displacement = transform.GetWorldPosition(xeno) - origin;
            Assert.That(displacement.X, Is.InRange(3f, 5f));
            Assert.That(displacement.Y, Is.EqualTo(0f).Within(0.1f));
            Assert.That(entities.HasComponent<XenoLeapingComponent>(xeno), Is.False);
            Assert.That(entities.GetComponent<PhysicsComponent>(xeno).BodyStatus, Is.EqualTo(BodyStatus.OnGround));
        });
        await Teardown(pair, planet.World);
        await pair.CleanReturnAsync();
    }

    /// <summary>Stacking salves pays only for uncovered wounds and cannot farm Sacrifice charge.</summary>
    [TestCase("CMXenoLurker", 37.5f, 45f, 60)]
    [TestCase("CMXenoDroneHealer", 50f, 60f, 0)]
    public async Task SalveCoversRemainingDamage(string caste, float firstCost, float totalCost, int charge)
    {
        await using var pair = await PoolManager.GetServerClient();
        var (planet, centre) = await Create(pair);
        var server = pair.Server;
        var entities = planet.Entities;
        EntityUid patient = default;
        await server.WaitAssertion(() =>
        {
            var hive = SpawnHive(planet);
            var healer = entities.SpawnAttachedTo("CMXenoDroneHealer", planet.At(centre));
            patient = entities.SpawnAttachedTo(caste, planet.At(centre + new Vector2i(1, 0)));
            SetHive(planet, hive, healer);
            SetHive(planet, hive, patient);
            server.System<DamageableSystem>().TryChangeDamage(patient,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 20, ["Heat"] = 40 } }, true);

            var action = server.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoApplySalveActionEvent>(healer).Single();
            bool ApplySalve()
            {
                var salve = new XenoApplySalveActionEvent { Performer = healer, Target = patient, Action = action };
                entities.EventBus.RaiseLocalEvent(healer, salve);
                return salve.Handled;
            }

            var damage = entities.GetComponent<DamageableComponent>(healer);
            var energy = entities.GetComponent<XenoEnergyComponent>(healer);
            var plasma = entities.GetComponent<XenoPlasmaComponent>(healer);
            var before = plasma.Plasma;
            Assert.That(ApplySalve());
            Assert.That(damage.TotalDamage, Is.EqualTo(FixedPoint2.New(firstCost)));
            Assert.That(ApplySalve());
            Assert.That(ApplySalve(), Is.False);
            Assert.That(damage.TotalDamage, Is.EqualTo(FixedPoint2.New(totalCost)));
            Assert.That(plasma.Plasma, Is.EqualTo(before - 120));
            Assert.That(energy.Current, Is.EqualTo(charge));
            Assert.That(energy.Max, Is.EqualTo(5000));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(6f));
        await server.WaitAssertion(() =>
            Assert.That(entities.GetComponent<DamageableComponent>(patient).TotalDamage, Is.EqualTo(FixedPoint2.Zero)));
        await Teardown(pair, planet.World);
        await pair.CleanReturnAsync();
    }

    /// <summary>Immediate and periodic healing from one resin fruit leave an injured Runner wounded.</summary>
    [TestCase("XenoFruitLesser", 25, 25)]
    [TestCase("XenoFruitGreater", 40, 90)]
    [TestCase("XenoFruitUnstable", 0, 40)]
    public async Task ResinFruitHealing(string prototype, int immediate, int total)
    {
        await using var pair = await PoolManager.GetServerClient();
        var (planet, centre) = await Create(pair);
        var server = pair.Server;
        var entities = planet.Entities;
        EntityUid runner = default;
        await server.WaitAssertion(() =>
        {
            runner = entities.SpawnAttachedTo("CMXenoRunner", planet.At(centre));
            server.System<DamageableSystem>().TryChangeDamage(runner,
                new DamageSpecifier { DamageDict = { ["Heat"] = 119 } }, true);
            var fruit = entities.SpawnAttachedTo(prototype, planet.At(centre));
            var consume = new XenoFruitConsumeDoAfterEvent();
            Finish(planet, consume, runner, runner);
            entities.EventBus.RaiseLocalEvent(fruit, consume);
            Assert.That(consume.Handled);
            Assert.That(entities.GetComponent<DamageableComponent>(runner).TotalDamage, Is.EqualTo(FixedPoint2.New(119 - immediate)));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(16f));
        await server.WaitAssertion(() =>
            Assert.That(entities.GetComponent<DamageableComponent>(runner).TotalDamage, Is.EqualTo(FixedPoint2.New(119 - total))));
        await Teardown(pair, planet.World);
        await pair.CleanReturnAsync();
    }
}
