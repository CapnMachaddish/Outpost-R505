#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.RaceHarpy;
using Content.IntegrationTests.Tests._WG.Synthetics;
using Content.Server.Humanoid;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Augments;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Planets;
using Content.Shared._WG.RaceMoth;
using Content.Shared.Actions;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>The flight button starts a flight and nothing else, and a refused take-off says why.</summary>
[TestFixture]
[TestOf(typeof(WingedFlightSystem))]
public sealed class FlightToggleTest
{
    /// <summary>A body that glows has two buttons with the same event: each does its own thing.</summary>
    [Test]
    public async Task GlowingBodyFliesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid body = default;

        await server.WaitAssertion(() =>
        {
            body = HarpyTestKit.PlaceBody(entMan, map.Grid, "MobChitinid", 0, 0);
            var looks = entMan.System<HumanoidAppearanceSystem>();
            looks.LoadProfile(body, HumanoidCharacterProfile.DefaultWithSpecies("Chitinid")
                .WithInnateOrgans(new[] { new WGOrganPick("WGFlightMuscles", WGAugmentSlot.Chest) }));
            looks.AddMarking(body, "BatWingsBubber", Color.White, forced: true);

            var light = entMan.GetComponent<UnpoweredFlashlightComponent>(body);
            // With lazy actions on, the light's button is only made once a mind is in the body.
            if (light.ToggleActionEntity == null)
                entMan.System<ActionContainerSystem>().EnsureAction(body, ref light.ToggleActionEntity, light.ToggleAction);
            Press(server, body, light.ToggleActionEntity);
            Assert.That(light.LightOn, Is.True, "The light button doesn't work.");
            Press(server, body, light.ToggleActionEntity);
            Assert.That(light.LightOn, Is.False);

            Press(server, body, entMan.GetComponent<CEControllableFlightComponent>(body).ZLevelToggleActionEntity);
            Assert.That(light.LightOn, Is.False, "The flight button switched the light on.");
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<CEZFlyerComponent>(body).Active, Is.True, "The flight button didn't start a flight."));
        await pair.CleanReturnAsync();
    }

    /// <summary>A light implant is switched by the implant's action, which isn't the light's own.</summary>
    [Test]
    public async Task LightImplantStillWorksTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = HarpyTestKit.PlaceBody(entMan, map.Grid, "MobHuman", 0, 0);
            var implant = entMan.System<SharedSubdermalImplantSystem>().AddImplant(body, "LightImplant");
            Assert.That(implant, Is.Not.Null);
            Press(server, body, entMan.GetComponent<SubdermalImplantComponent>(implant!.Value).Action);
            Assert.That(entMan.GetComponent<UnpoweredFlashlightComponent>(implant.Value).LightOn, Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The player hears why the wings don't work.</summary>
    [TestCase("MobHarpy", "hardsuit", "wg-winged-flight-hardsuit")]
    [TestCase("MobHarpy", "orbit", "wg-orbit-flight-refused")]
    [TestCase("MobMoth", "bare", "wg-wing-dust-bare")]
    [TestCase("MobHarpy", "up", "ce-zflyer-notflying")]
    [TestCase("MobHarpy", "down", "ce-zflyer-notflying")]
    public async Task RefusalIsToldTest(string mob, string why, string message)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var popups = pair.Client.System<WGLooseCouplingPopupProbeSystem>();
        EntityUid body = default;

        await server.WaitAssertion(() =>
        {
            body = HarpyTestKit.PlaceBody(entMan, map.Grid, mob, 0, 0);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            switch (why)
            {
                case "hardsuit":
                    var suit = entMan.SpawnAttachedTo("ClothingOuterHardsuitEngineering", map.GridCoords);
                    Assert.That(entMan.System<InventorySystem>().TryEquip(body, suit, "outerClothing", silent: true, force: true), Is.True);
                    break;
                case "orbit":
                    entMan.EnsureComponent<WGOrbitLayerComponent>(map.MapUid);
                    break;
                case "bare":
                    entMan.GetComponent<WGWingDustComponent>(body).BareUntil = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(1);
                    break;
            }
        });

        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(popups.Start);
        await server.WaitPost(() =>
        {
            var flight = entMan.GetComponent<CEControllableFlightComponent>(body);
            Press(server, body, why switch
            {
                "up" => flight.ZLevelUpActionEntity,
                "down" => flight.ZLevelDownActionEntity,
                _ => flight.ZLevelToggleActionEntity,
            });
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<CEZFlyerComponent>(body).Active, Is.False));
        await pair.Client.WaitAssertion(() =>
            Assert.That(popups.Received.Count(text => text == pair.Client.ResolveDependency<ILocalizationManager>().GetString(message)),
                Is.EqualTo(1), $"Received: {string.Join(" | ", popups.Received)}"));

        await pair.Client.WaitPost(popups.Stop);
        await server.WaitPost(() => entMan.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Uses an action as the button does.</summary>
    private static void Press(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid user, EntityUid? action)
    {
        Assert.That(action, Is.Not.Null);
        var comp = server.EntMan.GetComponent<InstantActionComponent>(action!.Value);
        var now = server.ResolveDependency<IGameTiming>().CurTime;
        server.System<SharedActionsSystem>().PerformAction(user, null, action.Value, comp, comp.BaseEvent, now, false);
    }
}
