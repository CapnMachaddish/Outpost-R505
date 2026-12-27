using System.Collections.Generic;
using System.Numerics;
using Content.Client._White.Overlays;
using Content.Client.Overlays;
using Content.Shared._White.Overlays;
using Content.Shared._WG.Augments;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Overlays;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// The Tapetum eyes: a body that gets them gets night vision with an action that opens a wheel of every phosphor and
/// off, and a thermal pulse on the thermal vision's own action, like a PDV helmet's. The pulse shows on the
/// owner's client, fades out, and runs alongside the night vision.
/// </summary>
[TestFixture]
[TestOf(typeof(WGThermalTintsSystem))]
public sealed class AugmentThermalEyesTest
{
    [Test]
    public async Task PickTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid body = default;
        List<Color> phosphors = default!;
        float pulseTime = default;
        Color thermalColor = default;
        Vector3 thermalTint = default;
        await server.WaitAssertion(() =>
        {
            body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithAugments(
                new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new("WGAugmentThermalTintEyes", null) });
            var ev = new WGApplyAugmentsEvent(profile);
            entities.EventBus.RaiseLocalEvent(body, ref ev);

            Assert.That(entities.TryGetComponent<WGThermalTintsComponent>(body, out var eyes), "The eyes gave no tints.");
            Assert.That(entities.TryGetComponent<ThermalVisionComponent>(body, out var thermal), "The eyes gave no thermal vision.");
            Assert.That(eyes!.ActionEntity, Is.Not.Null, "The eyes gave no night-vision action.");
            Assert.That(thermal!.ToggleActionEntity, Is.Not.Null, "The thermal vision has no pulse action.");
            Assert.That(thermal.PulseTime, Is.GreaterThan(0f), "The thermal vision doesn't pulse.");
            Assert.That(thermal.IsActive, Is.False);
            Assert.That(eyes.ThermalPulseTime, Is.EqualTo(thermal.PulseTime), "The eyes don't mirror the pulse length.");
            Assert.That(entities.TryGetComponent<NightVisionComponent>(body, out var night), "The eyes gave no night vision.");
            Assert.That(night!.Enabled, Is.False);
            Assert.That(night.ActionEntity, Is.Null, "The night vision has its own toggle.");
            Assert.That(entities.HasComponent<EyeProtectionComponent>(body));
            Assert.That(entities.HasComponent<FlashImmunityComponent>(body), Is.False, "The eyes are flash-proof.");
            Assert.That(eyes.Phosphors, Has.Count.GreaterThan(1));
            phosphors = eyes.Phosphors;
            pulseTime = thermal.PulseTime;
            thermalColor = thermal.Color;
            thermalTint = thermal.Tint;
        });
        await pair.RunTicksSync(5);

        var overlays = client.ResolveDependency<IOverlayManager>();
        var clientBody = pair.ToClientUid(body);
        var clientThermal = client.EntMan.GetComponent<ThermalVisionComponent>(clientBody);

        // Long enough for the action's half-second delay to pass before the next pick.
        async Task Pick(int index, bool allowed = true)
        {
            await server.WaitAssertion(() =>
            {
                var action = entities.GetComponent<WGThermalTintsComponent>(body).ActionEntity!.Value;
                Assert.That(server.System<WGThermalTintsSystem>().Pick(body, action, index), Is.EqualTo(allowed));
            });
            await pair.RunTicksSync(40);
        }

        async Task AssertNight(int index)
        {
            var isNight = index >= 0;
            await server.WaitAssertion(() =>
            {
                var night = entities.GetComponent<NightVisionComponent>(body);
                Assert.That(entities.GetComponent<WGThermalTintsComponent>(body).Index, Is.EqualTo(index));
                Assert.That(night.Enabled, Is.EqualTo(isNight), $"Night vision is wrong at phosphor {index}.");
                if (isNight)
                    Assert.That(night.PhosphorColor, Is.EqualTo(phosphors[index]));
            });
            await client.WaitAssertion(() =>
            {
                var night = client.EntMan.GetComponent<NightVisionComponent>(clientBody);
                Assert.That(night.Enabled, Is.EqualTo(isNight), $"The client's night vision is wrong at phosphor {index}.");
                Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.EqualTo(isNight), $"The night overlay is wrong at phosphor {index}.");
                if (!isNight)
                    return;
                Assert.That(night.PhosphorColor, Is.EqualTo(phosphors[index]), $"The client's phosphor is wrong at {index}.");
                // The phosphor is only drawn by the goggle shader.
                Assert.That(overlays.TryGetOverlay<NightVisionOverlay>(out var drawn));
                Assert.That(drawn!.GogglesEnabled, $"Phosphor {index} draws no tint.");
                Assert.That(drawn.PhosphorColor, Is.EqualTo(phosphors[index]));
            });
        }

        await AssertNight(-1);
        for (var i = 0; i < phosphors.Count; i++)
        {
            await Pick(i);
            await AssertNight(i);
        }

        // Only the options on the wheel can be picked.
        await Pick(phosphors.Count, false);
        await Pick(-2, false);
        await AssertNight(phosphors.Count - 1);

        await Pick(-1);
        await AssertNight(-1);

        // The client has the thermal vision's pulse length and wash, and nothing shows until a pulse.
        await client.WaitAssertion(() =>
        {
            Assert.That(clientThermal.PulseTime, Is.EqualTo(pulseTime), "The client's thermal vision doesn't pulse.");
            Assert.That(clientThermal.PulseAccumulator, Is.GreaterThanOrEqualTo(pulseTime), "The thermal pulsed on its own.");
            Assert.That(clientThermal.Color, Is.EqualTo(thermalColor));
            Assert.That(Vector3.Distance(clientThermal.Tint, thermalTint), Is.LessThan(0.001f), "The client's wash is wrong.");
            Assert.That(overlays.HasOverlay<ThermalVisionOverlay>(), Is.False, "Thermal shows before a pulse.");
        });

        // The pulse action, predicted on the client as a player's would be, shows heat alongside the night vision.
        await server.WaitPost(() =>
            entities.EventBus.RaiseLocalEvent(body, new ToggleThermalVisionEvent { Performer = body }));
        await client.WaitPost(() =>
            client.EntMan.EventBus.RaiseLocalEvent(clientBody, new ToggleThermalVisionEvent { Performer = clientBody }));
        await pair.RunTicksSync(5);
        await Pick(0);
        await AssertNight(0);
        await client.WaitAssertion(() =>
        {
            Assert.That(clientThermal.PulseAccumulator, Is.LessThan(pulseTime), "The pulse didn't fire.");
            Assert.That(clientThermal.IsActive, Is.False, "The pulse switched thermal on for good.");
            Assert.That(overlays.HasOverlay<ThermalVisionOverlay>(), "The pulse showed nothing.");
        });

        // It fades out by itself, and the night vision stays.
        var tickSeconds = (float) client.Timing.TickPeriod.TotalSeconds;
        await pair.RunTicksSync((int) MathF.Ceiling((pulseTime + 0.2f) / tickSeconds));
        await client.WaitAssertion(() =>
        {
            Assert.That(clientThermal.PulseAccumulator, Is.GreaterThanOrEqualTo(pulseTime), "The pulse didn't fade.");
            Assert.That(overlays.HasOverlay<ThermalVisionOverlay>(), Is.False, "Thermal stayed after the pulse.");
        });
        await AssertNight(0);

        await server.WaitPost(() => entities.DeleteEntity(body));
        await pair.CleanReturnAsync();
    }
}
