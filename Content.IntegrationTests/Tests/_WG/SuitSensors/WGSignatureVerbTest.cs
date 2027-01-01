#nullable enable
using System.Linq;
using Content.Server._Mono.Radar;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.SuitSensors;

/// <summary>Someone else can switch a worn uniform's radar signature only while its wearer can't act.</summary>
[TestFixture]
[TestOf(typeof(ToggleableSignatureSystem))]
public sealed class WGSignatureVerbTest
{
    [Test]
    public async Task SignatureSwitchesOnACorpse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mobState = server.System<MobStateSystem>();
            var transform = server.System<SharedTransformSystem>();
            var medic = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var patient = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var uniform = entMan.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            Assert.That(server.System<InventorySystem>().TryEquip(patient, uniform, "jumpsuit", silent: true, force: true));

            Assert.That(FindVerb(patient), Is.Not.Null, "the wearer can switch their own signature.");
            Assert.That(FindVerb(medic), Is.Null, "a wearer who can act keeps control of their signature.");

            mobState.ChangeMobState(patient, MobState.Dead);
            foreach (var enabled in new[] { true, false })
            {
                var verb = FindVerb(medic);
                Assert.That(verb, Is.Not.Null, "the verb is missing on a corpse's uniform.");
                server.System<SharedVerbSystem>().ExecuteVerb(verb!, medic, uniform);
                Assert.That(entMan.GetComponent<ToggleableSignatureComponent>(uniform).Enabled, Is.EqualTo(enabled));
                Assert.That(entMan.HasComponent<RadarBlipComponent>(uniform), Is.EqualTo(enabled));
            }

            transform.SetCoordinates(medic, map.GridCoords.Offset(new System.Numerics.Vector2(10, 0)));
            Assert.That(FindVerb(medic), Is.Null, "a corpse out of reach offers no verb.");

            entMan.DeleteEntity(medic);
            entMan.DeleteEntity(patient);

            Verb? FindVerb(EntityUid user)
            {
                var text = Loc.GetString("suit-sensor-signature-toggle",
                    ("status", Loc.GetString(entMan.GetComponent<ToggleableSignatureComponent>(uniform).Enabled
                        ? "suit-sensor-signature-verb-disable"
                        : "suit-sensor-signature-verb-enable")));
                return server.System<SharedVerbSystem>()
                    .GetLocalVerbs(uniform, user, typeof(Verb))
                    .FirstOrDefault(verb => verb.Text == text);
            }
        });

        await pair.CleanReturnAsync();
    }
}
