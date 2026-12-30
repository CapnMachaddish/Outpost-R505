using Content.Server.Atmos.Components;
using Content.Server._WG.Species;
using Content.Shared._HL.Traits.Physical;
using Content.Shared._Starlight.Shadekin;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>#2776: covering eyewear takes one level off the light someone with a light sensitivity trait feels.</summary>
[TestFixture]
public sealed class EyewearShadeTest
{
    /// <summary>In high light the trait burns bare eyes and eyes behind clear glasses, but not behind sunglasses.</summary>
    [TestCase("WGMeridianClothingGlassesOsi")]
    [TestCase("ClothingEyesGlassesCheapSunglasses")]
    [TestCase("ClothingEyesGlassesSunglasses")]
    public async Task SunglassesLowerExposure(string eyewear)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var inventory = server.System<InventorySystem>();
        EntityUid body = default;
        EntityUid lamp = default;
        LightSensitivityComponent sensitivity = default!;

        float Heat() => em.GetComponent<DamageableComponent>(body).Damage.DamageDict["Heat"].Float();
        void Wear(string id)
        {
            inventory.TryUnequip(body, "eyes", silent: true, force: true);
            Assert.That(inventory.TryEquip(body, em.SpawnAttachedTo(id, map.GridCoords), "eyes", silent: true, force: true), Is.True);
        }

        await server.WaitPost(() =>
        {
            body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            em.RemoveComponent<BarotraumaComponent>(body); // The test map has no air, which burns too.
            // As the Light Sensitivity trait sets it.
            sensitivity = new LightSensitivityComponent { BurnThreshold = 4, SlowdownThreshold = 3, SpeedMultiplier = 0.8f };
            em.AddComponent(body, sensitivity);

            lamp = em.SpawnAttachedTo(null, map.GridCoords);
            var lights = server.System<PointLightSystem>();
            var light = lights.EnsureLight(lamp);
            lights.SetRadius(lamp, 10, light);
            lights.SetEnergy(lamp, 12, light);
            lights.SetEnabled(lamp, true, light);
        });

        await pair.RunSeconds(2.5f);
        var burned = 0f;
        await server.WaitAssertion(() =>
        {
            burned = Heat();
            Assert.That(sensitivity.CurrentLightExposure, Is.EqualTo((float) ShadekinState.High), "bare eyes");
            Assert.That(burned, Is.GreaterThan(0f), "High light didn't burn.");
            Wear("ClothingEyesGlasses");
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(sensitivity.CurrentLightExposure, Is.EqualTo((float) ShadekinState.High), "Clear glasses helped.");
            Assert.That(Heat(), Is.GreaterThan(burned));
            Wear(eyewear);
            burned = Heat();
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(sensitivity.CurrentLightExposure, Is.EqualTo((float) ShadekinState.Annoying), $"{eyewear} didn't help.");
            Assert.That(Heat(), Is.LessThanOrEqualTo(burned), $"They still burned behind {eyewear}.");
            server.System<PointLightSystem>().SetEnergy(lamp, 1);
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
            Assert.That(sensitivity.CurrentLightExposure, Is.EqualTo((float) ShadekinState.Low), "Eyewear made a lit place dark."));

        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Sunglasses and protective eyewear count, whether or not they stop flashes. Clear glasses and plain HUDs don't.</summary>
    [Test]
    public async Task CoveringEyewearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var shade = server.System<WGEyewearShadeSystem>();

        bool Covers(string id) => shade.Covers(em.SpawnAttachedTo(id, map.GridCoords));

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var id in new[]
                         {
                             "WGMeridianClothingGlassesOsi", "WGMeridianClothingGlassesOrange",
                             "WGMeridianClothingGlassesHudArAviator", "WGMeridianClothingGlassesHudArAviatorDiagnostic",
                             "WGMeridianClothingGlassesHudArAviatorHealth", "WGMeridianClothingGlassesHudArAviatorMeson",
                             "WGMeridianClothingGlassesHudArAviatorScience", "WGMeridianClothingGlassesHudArAviatorSecurity",
                             "ClothingEyesGlassesCheapSunglasses", "ClothingEyesGlassesSunglasses", "ClothingEyesChameleon",
                             "ClothingEyesPunkInfoShades", "ClothingEyesBallisticGogglesRedCrocus", "ClothingEyesGlassesMeson",
                             "ClothingEyesBlindfold",
                         })
                {
                    Assert.That(Covers(id), Is.True, id);
                }

                foreach (var id in new[] { "ClothingEyesGlasses", "ClothingEyesHudMedical", "WGMeridianClothingGlassesMonocle" })
                {
                    Assert.That(Covers(id), Is.False, id);
                }
            });
        });

        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
