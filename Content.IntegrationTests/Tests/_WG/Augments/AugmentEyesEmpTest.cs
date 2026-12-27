#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Systems;
using Content.Shared.Emp;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Overlays;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// An EMP switches cybernetic eyes off: they take back the night vision they gave a Human, and leave a Tajaran the one
/// it was born with.
/// </summary>
[TestFixture]
[TestOf(typeof(WGThermalTintsSystem))]
public sealed class AugmentEyesEmpTest
{
    private const string Eyes = "WGAugmentThermalTintEyes";

    [Test]
    public async Task TajaranKeepsItsOwnNightVision()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var tints = server.System<WGThermalTintsSystem>();

        EntityUid body = default;
        EntityUid eyes = default;
        EntityUid action = default;
        NightVisionComponent own = default!;
        Color phosphor = default;
        await server.WaitAssertion(() =>
        {
            body = entities.SpawnAttachedTo("MobTajaran", map.GridCoords);
            own = entities.GetComponent<NightVisionComponent>(body);
            phosphor = own.PhosphorColor;
            Assert.That(own.ActionEntity, Is.Not.Null, "Precondition: a Tajaran has a night vision action.");
            action = own.ActionEntity!.Value;

            eyes = FitEyes(entities, body, "Tajaran");
            Assert.That(tints.Pick(body, entities.GetComponent<WGThermalTintsComponent>(body).ActionEntity!.Value, 0));
            Assert.That(own.PhosphorColor, Is.Not.EqualTo(phosphor), "Precondition: the eyes recolour the night vision.");

            server.System<SharedEmpSystem>().TryEmpEffects(eyes, 0f, TimeSpan.FromSeconds(1));
            Assert.That(entities.HasComponent<EmpDisabledComponent>(eyes), "The EMP didn't reach the eyes.");
            Assert.That(entities.HasComponent<WGThermalTintsComponent>(body), Is.False, "The EMP left the eyes working.");
            Assert.That(entities.HasComponent<EyeProtectionComponent>(body), Is.False, "The EMP left the eyes working.");
        });

        void AssertOwn(string when)
        {
            Assert.That(entities.TryGetComponent<NightVisionComponent>(body, out var night), $"The night vision is gone {when}.");
            Assert.That(night, Is.SameAs(own), $"The night vision was replaced {when}.");
            Assert.That(night!.ActionEntity, Is.EqualTo(action), $"The action is gone {when}.");
            Assert.That(entities.EntityExists(action), $"The action is deleted {when}.");
            Assert.That(night.PhosphorColor, Is.EqualTo(phosphor), $"The eyes' phosphor stayed {when}.");
            Assert.That(night.Enabled, Is.False, $"The eyes left the night vision on {when}.");
        }

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => AssertOwn("during the EMP"));

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGThermalTintsComponent>(body), "The eyes didn't come back after the EMP.");
            AssertOwn("after the EMP");

            Assert.That(server.System<SharedBodySystem>().RemoveOrgan(eyes));
            Assert.That(entities.HasComponent<WGThermalTintsComponent>(body), Is.False);
            AssertOwn("once the eyes are out");
        });

        await server.WaitPost(() =>
        {
            entities.DeleteEntity(eyes);
            entities.DeleteEntity(body);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HumanLosesTheEyesNightVision()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var eyes = FitEyes(entities, body, "Human");
            Assert.That(entities.HasComponent<NightVisionComponent>(body), "The eyes gave no night vision.");

            server.System<SharedEmpSystem>().TryEmpEffects(eyes, 0f, TimeSpan.FromSeconds(1));
            Assert.That(entities.HasComponent<NightVisionComponent>(body), Is.False, "The EMP left the eyes' night vision.");
        });

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
            Assert.That(entities.HasComponent<NightVisionComponent>(body), "The night vision didn't come back after the EMP."));

        await server.WaitPost(() => entities.DeleteEntity(body));
        await pair.CleanReturnAsync();
    }

    /// <summary>Fits a body with the Tapetum eyes and returns them.</summary>
    private static EntityUid FitEyes(IEntityManager entities, EntityUid body, string species)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithAugments(
            new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new(Eyes, null) });
        var ev = new WGApplyAugmentsEvent(profile);
        entities.EventBus.RaiseLocalEvent(body, ref ev);

        return entities.System<SharedBodySystem>().GetBodyOrgans(body)
            .Single(organ => entities.GetComponent<MetaDataComponent>(organ.Id).EntityPrototype?.ID == Eyes).Id;
    }
}
