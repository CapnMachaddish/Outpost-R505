#nullable enable
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceOni.Feast;
using Content.Shared._WG.RaceOni.Feast;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>A feast makes home-cooked dishes last half as long again, but only once its host has finished two.</summary>
[TestFixture]
[TestOf(typeof(WGFeastSystem))]
public sealed class FeastTest
{
    private const string Dish = "WGFoodQuiche";

    [Test]
    public async Task DishesLastLongerOnceTheHostHasEatenTwo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGFeastSystem>();

        EntityUid oni = default, guest = default;
        var minutes = 0f;
        var speed = 0f;
        TimeSpan eaten = default;
        void Eat(EntityUid eater)
        {
            var dish = entMan.SpawnAttachedTo(Dish, OniTestFloor.At(map, 0));
            minutes = entMan.GetComponent<WGMealComponent>(dish).Minutes;
            var ev = new AfterFullyEatenEvent(eater);
            entMan.EventBus.RaiseLocalEvent(dish, ref ev);
            entMan.DeleteEntity(dish);
        }

        double Lasts(EntityUid uid) => (entMan.GetComponent<WGWellFedComponent>(uid).Until - eaten).TotalMinutes;

        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            guest = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 2));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var host = (oni, entMan.GetComponent<WGFeastHostComponent>(oni));
            Assert.That(system.TryCall(host), Is.False, "a feast without a table");
            entMan.SpawnAttachedTo("Table", OniTestFloor.At(map, 1));
            Assert.That(system.TryCall(host), Is.True);
            Assert.That(system.TryCall(host), Is.False, "two feasts at once");

            eaten = server.Timing.CurTime;
            speed = entMan.GetComponent<MovementSpeedModifierComponent>(oni).CurrentSprintSpeed;
            Eat(guest);
            Eat(oni);
            Assert.That(Lasts(guest), Is.EqualTo(minutes).Within(0.01), "it counted before the host had eaten");
            Assert.That(entMan.HasComponent<WGStuffedComponent>(oni), Is.False);

            Eat(oni);
            Assert.That(Lasts(guest), Is.EqualTo(minutes * 1.5f).Within(0.01));
            Assert.That(Lasts(oni), Is.EqualTo(minutes * 1.5f).Within(0.01));
            Eat(guest);
            Assert.That(Lasts(guest), Is.EqualTo(minutes * 1.5f).Within(0.01), "a second dish added up");
            Assert.That(entMan.GetComponent<WGStuffedComponent>(oni).Until - eaten, Is.EqualTo(TimeSpan.FromMinutes(5)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(oni).CurrentSprintSpeed, Is.EqualTo(speed * 0.9f).Within(0.02f)));

        await pair.CleanReturnAsync();
    }
}
