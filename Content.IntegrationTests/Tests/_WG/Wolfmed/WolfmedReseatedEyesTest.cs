#nullable enable
using System.Linq;
using Content.Server._WG.Wolfmed.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>Taking damaged eyes out and putting them back doesn't mend them (report 2742).</summary>
[TestFixture]
[TestOf(typeof(WolfmedOpticsSystem))]
public sealed class WolfmedReseatedEyesTest : WolfmedGameTest
{
    private const int Damage = 5;

    [Test]
    public async Task ReseatedEyesKeepTheirDamageTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<SharedBodySystem>();
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var sight = SEntMan.GetComponent<BlindableComponent>(mob);
            var eyes = bodies.GetBodyOrgans(mob).First(organ => organ.Component.SlotId == "eyes").Id;
            var head = SEntMan.GetComponent<TransformComponent>(eyes).ParentUid;

            void Reseat()
            {
                Assert.That(bodies.RemoveOrgan(eyes), Is.True);
                Assert.That(bodies.InsertOrgan(head, eyes, "eyes"), Is.True);
            }

            SEntMan.System<BlindableSystem>().AdjustEyeDamage(mob, Damage);
            Reseat();
            Assert.That(sight.EyeDamage, Is.EqualTo(Damage), "reseating the eyes cleared their damage.");
            Reseat();
            Assert.That(sight.EyeDamage, Is.EqualTo(Damage), "reseating the eyes twice cleared their damage.");

            SEntMan.System<WolfmedOpticsSystem>().ClearEyeDamage(mob);
            Reseat();
            Assert.That(sight.EyeDamage, Is.Zero, "mended eyes brought damage back.");
        });
    }
}
