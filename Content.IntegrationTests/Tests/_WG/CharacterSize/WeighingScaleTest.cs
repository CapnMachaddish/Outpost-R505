using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.StepTrigger.Components;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Physics;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>The weighing platform can be wrenched loose, moved and broken, and still weighs whoever steps on it.</summary>
public sealed class WeighingScaleTest : InteractionTest
{
    private const string Scale = "WGWeighingScale";

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task AWrenchLoosensAndFastensIt()
    {
        await SpawnTarget(Scale);
        AssertAnchored();

        await InteractUsing(Wrench);
        AssertAnchored(false);

        await Drop(); // Pulling takes the player's only hand.
        await Server.WaitAssertion(() =>
        {
            var pulling = SEntMan.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(SPlayer, STarget!.Value), "A loose platform can't be pulled.");
            Assert.That(pulling.TryStopPull(STarget.Value, Comp<PullableComponent>()), "The pull didn't end.");
        });

        await InteractUsing(Wrench);
        AssertAnchored();
    }

    [Test]
    public async Task ASwingDamagesItAndEnoughDamageBreaksIt()
    {
        await SpawnTarget(Scale);
        var crowbar = ToServer(await PlaceInHands(Pry));

        await Server.WaitAssertion(() =>
        {
            var combat = SEntMan.System<SharedCombatModeSystem>();
            combat.SetInCombatMode(SPlayer, true);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(crowbar);
            melee.NextAttack = STiming.CurTime; // A weapon just picked up isn't ready yet.
            Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(SPlayer, crowbar, melee, STarget!.Value),
                "No swing was made.");
        });

        for (var tick = 0; tick < 120 && Comp<DamageableComponent>().TotalDamage == 0; tick++)
            await RunTicks(1);
        Assert.That(Comp<DamageableComponent>().TotalDamage.Float(), Is.GreaterThan(0f), "The swing did no damage.");

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 200 } };
            SEntMan.System<DamageableSystem>().TryChangeDamage(STarget!.Value, damage);
        });
        for (var tick = 0; tick < 60 && !CEntMan.Deleted(CEntMan.GetEntity(Target!.Value)); tick++) // The client hears of it later.
            await RunTicks(1);
        AssertDeleted();
    }

    [Test]
    public async Task ItIsStillSteppedOnNotBumpedInto()
    {
        await AddGravity();
        await SpawnTarget(Scale);

        await Server.WaitAssertion(() =>
        {
            var fixtures = Comp<FixturesComponent>().Fixtures;
            Assert.That(fixtures.Keys, Is.EqualTo(new[] { "platform" }), "The platform took on another collision shape.");
            Assert.That(fixtures.Values.Any(f => f.Hard), Is.False, "The platform blocks movement.");
        });

        var steppedOn = Comp<StepTriggerComponent>().CurrentlySteppedOn;
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        for (var tick = 0; tick < 120 && !steppedOn.Contains(SPlayer); tick++)
            await RunTicks(1);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        Assert.That(steppedOn, Does.Contain(SPlayer), "The platform didn't weigh the player.");
    }
}