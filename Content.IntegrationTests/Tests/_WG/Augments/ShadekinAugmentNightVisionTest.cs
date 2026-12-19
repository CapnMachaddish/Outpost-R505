#nullable enable
using System.Collections.Generic;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.Augments;
using Content.Shared.Overlays;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// A Shadekin with the Tapetum eyes: the eyes' night vision holds in the light, and switching them off hands the night
/// vision back to the Shadekin's own, with its own phosphor.
/// </summary>
[TestFixture]
[TestOf(typeof(WGThermalTintsSystem))]
public sealed class ShadekinAugmentNightVisionTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGShadekinAugmentTestLight
  components:
  - type: PointLight
    radius: 6
    energy: 20
";

    /// <summary>Ticks for ShadekinSystem's once-a-second light check to run.</summary>
    private const int UpdateTicks = 90;

    [Test]
    public async Task EyesHoldInTheLight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid body = default;
        Color own = default;
        await server.WaitPost(() =>
        {
            body = entities.SpawnAttachedTo("MobShadekin", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Shadekin").WithAugments(
                new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new("WGAugmentThermalTintEyes", null) });
            var ev = new WGApplyAugmentsEvent(profile);
            entities.EventBus.RaiseLocalEvent(body, ref ev);
        });

        // The test map has no lights: the Shadekin's own night vision is on.
        await server.WaitRunTicks(UpdateTicks);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGThermalTintsComponent>(body), "The eyes weren't fitted.");
            Assert.That(entities.GetComponent<NightVisionComponent>(body).Enabled, "A Shadekin in the dark has no night vision.");
            own = entities.GetComponent<NightVisionComponent>(body).PhosphorColor;
        });

        await server.WaitPost(() =>
            entities.EventBus.RaiseLocalEvent(body, new WGCycleThermalTintEvent { Performer = body }));
        var light = EntityUid.Invalid;
        await server.WaitPost(() => light = entities.SpawnAttachedTo("WGShadekinAugmentTestLight", map.GridCoords));
        await server.WaitRunTicks(UpdateTicks);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<ShadekinComponent>(body).CurrentState, Is.Not.EqualTo(ShadekinState.Dark),
                "Precondition: the test light should lift the Shadekin out of the Dark state.");
            Assert.That(entities.GetComponent<NightVisionComponent>(body).Enabled,
                "The Shadekin's light check switched off the eyes' night vision.");
        });

        // Off in the light: no night vision.
        var phosphors = 0;
        await server.WaitPost(() =>
        {
            var tints = entities.GetComponent<WGThermalTintsComponent>(body);
            phosphors = tints.Phosphors.Count;
            for (var i = tints.Index; i < phosphors; i++)
            {
                entities.EventBus.RaiseLocalEvent(body, new WGCycleThermalTintEvent { Performer = body });
            }
        });
        await server.WaitRunTicks(UpdateTicks);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGThermalTintsComponent>(body).Index, Is.EqualTo(-1));
            Assert.That(entities.GetComponent<NightVisionComponent>(body).Enabled, Is.False,
                "A lit Shadekin with the eyes off still has night vision.");
        });

        // Back in the dark, the Shadekin's own night vision returns with its own phosphor.
        await server.WaitPost(() => entities.DeleteEntity(light));
        await server.WaitRunTicks(UpdateTicks);
        await server.WaitAssertion(() =>
        {
            var night = entities.GetComponent<NightVisionComponent>(body);
            Assert.That(night.Enabled, "The Shadekin's own night vision didn't come back in the dark.");
            Assert.That(night.PhosphorColor, Is.EqualTo(own), "The eyes' phosphor stayed after they were switched off.");
        });

        await server.WaitPost(() => entities.DeleteEntity(body));
        await pair.CleanReturnAsync();
    }
}
