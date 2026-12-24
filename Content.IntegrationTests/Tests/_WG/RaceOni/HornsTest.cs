#nullable enable
using System.Numerics;
using Content.Server._WG.RaceOni.Horns;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Horns;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>A charge runs down the lane it showed, takes the first fighter along on their feet, and ends badly at a wall.</summary>
[TestFixture]
[TestOf(typeof(WGHornsSystem))]
public sealed class HornsTest : OniClientTest
{
    private float Hurt(EntityUid uid)
    {
        var total = SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage;
        return total.Float();
    }

    private async Task Charge()
    {
        await Server.WaitPost(() => OniTestFloor.Face(SEntMan, SPlayer, true));
        await Use(SEntMan.GetComponent<WGHornsComponent>(SPlayer).ActionEntity);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGChargingComponent>(SPlayer), Is.True, "the head never went down");
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(SPlayer), Is.False);
        });
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<WGChargingComponent>(CPlayer).Length, Is.GreaterThan(1f), "nobody is shown the lane"));
        Assert.That(X(SPlayer), Is.EqualTo(0f).Within(0.1f), "ran without warning");
    }

    [Test]
    public async Task TakesTheFirstFighterAlong()
    {
        var aside = await Person(1.5f, fighting: false);
        var target = await Person(3f);
        await Charge();
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(X(SPlayer), Is.InRange(6f, 7.1f));
            Assert.That(X(target), Is.GreaterThan(5f), "they were left standing");
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.False, "they fell");
            Assert.That(Hurt(target), Is.GreaterThan(5f));
            Assert.That(X(aside), Is.LessThan(3f), "a bystander was taken along");
            Assert.That(Hurt(aside), Is.Zero);
            Assert.That(SEntMan.HasComponent<WGHornsStuckComponent>(SPlayer), Is.False, "stuck in thin air");
            Assert.That(SEntMan.System<WGHornsSystem>().TryCharge((SPlayer, SEntMan.GetComponent<WGHornsComponent>(SPlayer))), Is.False, "again at once");
        });
    }

    [Test]
    public async Task ADodgeSlipsIt()
    {
        var target = await Person(3f);
        await Charge();
        for (var i = 0; i < 90 && X(target) - X(SPlayer) > 1.6f; i++)
        {
            await RunTicks(1);
        }

        // They dodge to the side, as a player holding a movement key does.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGChargingComponent>(SPlayer).UnderWay, Is.True);
            SEntMan.System<SharedMoverController>().SetWishDir((target, SEntMan.GetComponent<InputMoverComponent>(target)), new Vector2(0f, 1f));
            Assert.That(SEntMan.System<WGMeleeCombatSystem>().TryDodge(target), Is.True);
        });
        await RunSeconds(1.5f);
        Assert.That(X(target), Is.EqualTo(3f).Within(0.5f));
        Assert.That(Hurt(target), Is.Zero);
        Assert.That(X(SPlayer), Is.GreaterThan(6f), "it stopped at someone who dodged");
    }

    [Test]
    public async Task OnlyThePaintedLaneHits()
    {
        var beside = await Person(3f);
        var stepping = await Person(4f);
        var last = await Person(5f);
        await Server.WaitPost(() => Transform.SetCoordinates(beside, Beside(3f, 1f)));
        await Charge();
        await Server.WaitPost(() => Transform.SetCoordinates(stepping, Beside(4f, -1f)));
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(X(beside), Is.EqualTo(3f).Within(0.1f), "hit someone a tile beside the lane");
            Assert.That(X(stepping), Is.EqualTo(4f).Within(0.1f), "hit someone who stepped out of it");
            Assert.That(Hurt(beside) + Hurt(stepping), Is.Zero);
            Assert.That(Hurt(last), Is.GreaterThan(5f), "missed the one still in it");
        });
    }

    [Test]
    public async Task ThePacifiedDoNotCharge()
    {
        await Server.WaitAssertion(() =>
        {
            OniTestFloor.Face(SEntMan, SPlayer, true);
            var oni = (SPlayer, SEntMan.GetComponent<WGHornsComponent>(SPlayer));
            SEntMan.EnsureComponent<PacifiedComponent>(SPlayer);
            Assert.That(SEntMan.System<WGHornsSystem>().TryCharge(oni), Is.False);
            SEntMan.RemoveComponent<PacifiedComponent>(SPlayer);
            Assert.That(SEntMan.System<WGHornsSystem>().TryCharge(oni), Is.True);
        });
    }

    [Test]
    public async Task AWallHoldsTheHorns()
    {
        EntityUid human = default;
        await Server.WaitPost(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                SEntMan.SpawnAttachedTo("WallSolid", Beside(4f, y));
            }
        });
        human = await Person(-2f);
        await Charge();
        await RunSeconds(1.8f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(X(SPlayer), Is.InRange(2.5f, 3.5f), "went into the wall");
            Assert.That(SEntMan.TryGetComponent<WGHornsStuckComponent>(SPlayer, out var stuck), Is.True, "walked away from it");
            Assert.That(SEntMan.System<WGMeleeCombatSystem>().IsExposed(SPlayer), Is.True);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(SPlayer), Is.False);

            var until = stuck!.Until;
            var system = SEntMan.System<WGHornsSystem>();
            Assert.That(system.TryHold((SPlayer, stuck), human), Is.True);
            Assert.That(stuck.Until - until, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(system.TryHold((SPlayer, stuck), human), Is.False, "held on twice");
        });
        await RunSeconds(5.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGHornsStuckComponent>(SPlayer), Is.False, "never came loose");
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(SPlayer), Is.True);
        });
    }
}
