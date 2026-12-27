using System.Linq;
using Content.Server._WG.Augments;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Systems;
using Content.Shared.Overlays;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>Security and diagnostic eyes switch their HUD off and on, and take it with them when cut out.</summary>
[TestFixture]
[TestOf(typeof(WGHudEyesSystem))]
public sealed class AugmentHudEyesTest
{
    [TestCase("SecurityCyberneticEyes", typeof(ShowJobIconsComponent), typeof(ShowCriminalRecordIconsComponent))]
    [TestCase("MedicalCyberneticEyes", typeof(ShowHealthBarsComponent), typeof(ShowHealthIconsComponent))]
    public async Task TogglesTheHud(string eyesId, Type first, Type second)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bodies = server.System<SharedBodySystem>();
        var map = await pair.CreateTestMap();

        EntityUid mob = default, eyes = default;
        void Hud(bool shown, string because)
        {
            Assert.That(entities.HasComponent(mob, first), Is.EqualTo(shown), because);
            Assert.That(entities.HasComponent(mob, second), Is.EqualTo(shown), because);
        }

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var own = bodies.GetBodyOrgans(mob).First(o => o.Component.SlotId == "eyes").Id;
            var head = entities.GetComponent<TransformComponent>(own).ParentUid;
            bodies.RemoveOrgan(own);
            entities.DeleteEntity(own);
            eyes = entities.SpawnAttachedTo(eyesId, map.GridCoords);
            Assert.That(bodies.InsertOrgan(head, eyes, "eyes"));

            Hud(true, "The eyes don't start with their HUD on.");
            Assert.That(entities.GetComponent<WGHudEyesComponent>(mob).ActionEntity, Is.Not.Null);
            entities.EventBus.RaiseLocalEvent(mob, new WGToggleHudEyesEvent());
            Hud(false, "The action didn't switch the HUD off.");
        });

        // Longer than the organ effect refresh, which puts missing components back every five seconds.
        await pair.RunTicksSync(200);

        await server.WaitAssertion(() =>
        {
            Hud(false, "The HUD came back by itself.");
            entities.EventBus.RaiseLocalEvent(mob, new WGToggleHudEyesEvent());
            Hud(true, "The action didn't switch the HUD back on.");

            bodies.RemoveOrgan(eyes);
            Hud(false, "The HUD stayed after the eyes came out.");
            Assert.That(entities.HasComponent<WGHudEyesComponent>(mob), Is.False);

            entities.DeleteEntity(mob);
            entities.DeleteEntity(eyes);
        });

        await pair.CleanReturnAsync();
    }
}
