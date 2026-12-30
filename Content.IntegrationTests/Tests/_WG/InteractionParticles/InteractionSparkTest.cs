#nullable enable
using Content.Server.Explosion.EntitySystems;
using Content.Shared._ES.Sparks.Components;
using Content.Shared._WG.InteractionParticles;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Item.ItemToggle;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using static Robust.UnitTesting.RobustIntegrationTest;

namespace Content.IntegrationTests.Tests._WG.InteractionParticles;

/// <summary>
/// The spark effects the interaction particle port adds really spawn from triggers, item toggles and the bluespace
/// flash.
/// </summary>
[TestFixture]
[TestOf(typeof(Content.Shared._ES.Sparks.ESSparksSystem))]
public sealed class InteractionSparkTest
{
    [Test]
    public async Task SparksComeFromTriggersTogglesAndTheBluespaceFlash()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;

        var map = await pair.CreateTestMap();

        EntityUid igniter = default;
        EntityUid welder = default;

        await server.WaitPost(() =>
        {
            igniter = server.EntMan.SpawnAttachedTo("Igniter", map.GridCoords);
            welder = server.EntMan.SpawnAttachedTo("Welder", map.GridCoords);
        });

        await pair.RunTicksSync(2);

        // An igniter sparks through ESSparkOnTrigger, which the server-only trigger event feeds.
        Assert.That(CountProto(server, "ESEffectSparks"), Is.EqualTo(0), "an idle igniter already sparked");
        await server.WaitPost(() => server.System<TriggerSystem>().Trigger(igniter));
        await pair.RunTicksSync(2);
        Assert.That(CountProto(server, "ESEffectSparks"), Is.GreaterThan(0), "the trigger did not spark");

        // Toggling a welder on sparks through ESSparkOnItemToggle.
        Assert.That(CountProto(server, "WGEffectSparksSilent"), Is.EqualTo(0), "an idle welder already sparked");
        await server.WaitPost(() => server.System<ItemToggleSystem>().TryActivate(welder));
        await pair.RunTicksSync(2);
        Assert.That(CountProto(server, "WGEffectSparksSilent"), Is.GreaterThan(0), "toggling the welder did not spark");

        // The bluespace flash sparks on spawn and is blacklisted from the portals it spawns on.
        EntityUid flash = default;
        await server.WaitPost(() => flash = server.EntMan.SpawnAttachedTo("EffectFlashBluespace", map.GridCoords));
        await pair.RunTicksSync(2);
        Assert.That(CountProto(server, "WGEffectSparksBluespace"), Is.GreaterThan(0), "the bluespace flash did not spark");
        Assert.That(server.EntMan.HasComponent<PortalBlacklistComponent>(flash), Is.True,
            "the bluespace flash can be teleported by the portal it spawned on");

        await pair.CleanReturnAsync();
    }

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestSparkingBox
  components:
  - type: Damageable
    damageContainer: StructuralInorganic
  - type: ESSparkOnHit
    prob: 1
";

    /// <summary>
    /// A client rolling a predicted hit back to the server's damage is not a hit. Sparking then added a component while
    /// the engine resets predicted entities, which crashed a dev client mid-swing.
    /// </summary>
    [Test]
    public async Task RollingBackAPredictedHitDoesNotSpark()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;

        var map = await pair.CreateTestMap();

        EntityUid box = default;
        await server.WaitPost(() => box = server.EntMan.SpawnAttachedTo("WGTestSparkingBox", map.GridCoords));
        await pair.RunTicksSync(10);

        var clientBox = client.EntMan.GetEntity(server.EntMan.GetNetEntity(box));
        await client.WaitAssertion(() =>
        {
            Assert.That(client.Timing.InPrediction, Is.True, "Precondition: the client is predicting ahead of the server.");
            var damageable = client.EntMan.GetComponent<DamageableComponent>(clientBox);
            var predicted = new DamageSpecifier(damageable.Damage);
            predicted.DamageDict["Blunt"] = 10;
            // Set, not dealt: no hit event, so only the rollback can spark.
            client.System<DamageableSystem>().SetDamage(clientBox, damageable, predicted);
            Assert.That(client.EntMan.HasComponent<ESSparkCooldownComponent>(clientBox), Is.False,
                "Precondition: setting damage is not a hit.");
        });

        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.GetComponent<DamageableComponent>(clientBox).TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "the client did not roll its predicted damage back");
            Assert.That(client.EntMan.HasComponent<ESSparkCooldownComponent>(clientBox), Is.False,
                "rolling the damage back sparked");
        });

        await pair.CleanReturnAsync();
    }

    private static int CountProto(ServerIntegrationInstance server, string id)
    {
        var count = 0;
        var query = server.EntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == id)
                count++;
        }

        return count;
    }
}
