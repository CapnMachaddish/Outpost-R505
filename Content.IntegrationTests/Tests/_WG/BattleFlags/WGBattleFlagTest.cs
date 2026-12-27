using System.Numerics;
using Content.Server._WG.BattleFlags;
using Content.Server.Atmos.Components;
using Content.Shared._Goobstation.DoAfter;
using Content.Shared._Mono.Company;
using Content.Shared._WG.BattleFlags;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.BattleFlags;

/// <summary>
/// A flag carried by its own side steadies that side in range and nobody else, takes both hands, stops when it is
/// dropped, and works again once planted.
/// </summary>
public sealed class WGBattleFlagTest
{
    [Test]
    public async Task RaisedFlagSteadiesItsOwnSideInRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var transform = entities.System<SharedTransformSystem>();
        var hands = entities.System<SharedHandsSystem>();
        var flags = entities.System<WGBattleFlagSystem>();
        var colours = entities.System<WGUnderColoursSystem>();
        var stamina = entities.System<StaminaSystem>();

        EntityUid bearer = default, beside = default, vanguard = default, far = default, flag = default;
        await server.WaitAssertion(() =>
        {
            var at = transform.ToMapCoordinates(map.GridCoords).Position;
            EntityUid Spawn(float x, string company)
            {
                var mob = entities.Spawn("MobHuman", new MapCoordinates(at + new Vector2(x, 0f), map.MapId));
                entities.EnsureComponent<CompanyComponent>(mob).CompanyName = company;
                return mob;
            }

            bearer = Spawn(0f, "TSF");
            beside = Spawn(2f, "TSF");
            vanguard = Spawn(-2f, "PDV");
            flag = entities.Spawn("WGBattleFlagTsf", new MapCoordinates(at, map.MapId));
            far = Spawn(entities.GetComponent<WGBattleFlagComponent>(flag).Range + 20f, "TSF");

            Assert.That(flags.IsRaised(flag), Is.False, "a flag lying on the ground counted as raised.");
            Assert.That(hands.TryPickupAnyHand(bearer, flag), Is.True, "a marine with two free hands could not take up the flag.");
            Assert.That(entities.GetComponent<HandsComponent>(bearer).CountFreeHands(), Is.Zero, "the flag left a hand free.");
            Assert.That(flags.IsRaised(flag), Is.True, "a flag in a marine's hands was not raised.");
        });

        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(colours.UnderColours(bearer), Is.True, "the bearer was not steadied.");
            Assert.That(colours.UnderColours(beside), Is.True, "the marine beside the flag was not steadied.");
            Assert.That(entities.HasComponent<WGUnderColoursComponent>(vanguard), Is.False, "the flag steadied the Vanguard.");
            Assert.That(entities.HasComponent<WGUnderColoursComponent>(far), Is.False, "the flag reached past its range.");

            stamina.TakeStaminaDamage(beside, 20f);
            stamina.TakeStaminaDamage(far, 20f);
            var eased = entities.GetComponent<StaminaComponent>(beside).StaminaDamage;
            var whole = entities.GetComponent<StaminaComponent>(far).StaminaDamage;
            Assert.That(eased, Is.LessThan(whole), "a marine under the flag took stamina damage in full.");

            Assert.That(hands.TryDrop(bearer, flag), Is.True);
            Assert.That(flags.IsRaised(flag), Is.False, "a dropped flag stayed raised.");
        });

        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGUnderColoursComponent>(beside), Is.False, "a dropped flag kept steadying.");

            flags.SetPlanted((flag, entities.GetComponent<WGBattleFlagComponent>(flag)), true);
            Assert.That(flags.IsRaised(flag), Is.True, "a planted flag was not raised.");
        });

        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(colours.UnderColours(beside), Is.True, "a planted flag steadied nobody.");

            Assert.That(hands.TryPickupAnyHand(vanguard, flag), Is.True, "the Vanguard could not take the planted flag.");
            Assert.That(entities.GetComponent<WGBattleFlagComponent>(flag).Planted, Is.False, "a flag taken up stayed planted.");
            Assert.That(flags.IsRaised(flag), Is.False, "a captured flag counted as raised.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PlantingTakesItsCooldownAndEachSideGetsItsOwnEffects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var transform = entities.System<SharedTransformSystem>();
        var flags = entities.System<WGBattleFlagSystem>();
        var colours = entities.System<WGUnderColoursSystem>();

        EntityUid marine = default, raider = default, tsfFlag = default, pdvFlag = default;
        var walk = 0f;
        await server.WaitAssertion(() =>
        {
            var at = transform.ToMapCoordinates(map.GridCoords).Position;
            EntityUid Spawn(string prototype, float x)
            {
                return entities.Spawn(prototype, new MapCoordinates(at + new Vector2(x, 0f), map.MapId));
            }

            marine = Spawn("MobHuman", 0f);
            entities.EnsureComponent<CompanyComponent>(marine).CompanyName = "TSF";
            raider = Spawn("MobHuman", 40f);
            entities.EnsureComponent<CompanyComponent>(raider).CompanyName = "PDV";
            tsfFlag = Spawn("WGBattleFlagTsf", 0f);
            pdvFlag = Spawn("WGBattleFlagPdv", 40f);
            // The cold of space slows a body too.
            entities.RemoveComponent<AtmosExposedComponent>(raider);
            walk = entities.GetComponent<MovementSpeedModifierComponent>(raider).CurrentWalkSpeed;

            // A flag set down from the hands waits out its cooldown; one planted at once does not.
            var flag = entities.GetComponent<WGBattleFlagComponent>(tsfFlag);
            flag.PlantCooldown = 4f;
            flags.SetPlanted((tsfFlag, flag), true, atOnce: false);
            Assert.That(flags.IsRaised(tsfFlag), Is.False, "a flag just set down was raised at once.");
            flags.SetPlanted((pdvFlag, entities.GetComponent<WGBattleFlagComponent>(pdvFlag)), true);
            Assert.That(flags.IsRaised(pdvFlag), Is.True);
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGUnderColoursComponent>(marine), Is.False,
                "a flag still settling steadied a marine.");
            Assert.That(colours.UnderColours(raider), Is.True, "the Vanguard's planted standard steadied nobody.");
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(raider).CurrentWalkSpeed, Is.GreaterThan(walk),
                "the Vanguard's standard did not quicken its own.");
        });

        await server.WaitRunTicks(240);
        await server.WaitAssertion(() =>
        {
            Assert.That(flags.IsRaised(tsfFlag), Is.True, "a planted flag never took hold.");
            Assert.That(colours.UnderColours(marine), Is.True, "a flag past its cooldown steadied nobody.");

            // Other systems already scale a body's timed actions, so the Vanguard under its own standard is the baseline.
            var haste = new GetDoAfterDelayMultiplierEvent();
            entities.EventBus.RaiseLocalEvent(marine, haste);
            var plain = new GetDoAfterDelayMultiplierEvent();
            entities.EventBus.RaiseLocalEvent(raider, plain);
            var drill = entities.GetComponent<WGBattleFlagComponent>(tsfFlag).DoAfterMultiplier;
            Assert.That(drill, Is.LessThan(1f));
            Assert.That(haste.Multiplier, Is.EqualTo(plain.Multiplier * drill).Within(0.001f),
                "the marines' colours did not quicken their work, or the Vanguard got the marines' haste.");
        });

        await pair.CleanReturnAsync();
    }
}