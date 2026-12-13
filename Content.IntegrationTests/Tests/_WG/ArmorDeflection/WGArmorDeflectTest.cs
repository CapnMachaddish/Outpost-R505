using Content.Shared._Mono.PersonalShield;
using Content.Shared._WG.ArmorDeflection;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ArmorDeflection;

/// <summary>Checks light rounds ricochet off the Juggernaut while rifles and armour-piercing rounds get through.</summary>
[TestFixture]
public sealed class WGArmorDeflectTest
{
    private const string Suit = "ClothingOuterHardsuitJuggernaut";

    private static readonly string[] Bounces = ["Bullet9x19mmFMJ", "Bullet9x19mmHP", "Bullet9x19mmRIP", "Bullet45_ACPFMJ"];
    private static readonly string[] Penetrates = ["Bullet9x19mmPlasteelAP", "Bullet762x39mmFMJ", "Bullet762x51mmFMJ", "Bullet127x99mm"];

    [Test]
    public async Task LightRoundsBounceAndHeavyOnesDoNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            Assert.That(prototypes.Index<EntityPrototype>(Suit).TryComp<WGArmorDeflectComponent>(out var armor, factory), Is.True);
            foreach (var id in Bounces)
            {
                Assert.That(prototypes.Index<EntityPrototype>(id).TryComp<ProjectileComponent>(out var round, factory), Is.True, id);
                Assert.That(WGArmorDeflectSystem.IsLightRound(armor!, round!), Is.True, $"{id} should ricochet.");
            }
            foreach (var id in Penetrates)
            {
                Assert.That(prototypes.Index<EntityPrototype>(id).TryComp<ProjectileComponent>(out var round, factory), Is.True, id);
                Assert.That(WGArmorDeflectSystem.IsLightRound(armor!, round!), Is.False, $"{id} should get through.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WearerRicochetsALightRound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = entities.System<SharedMapSystem>();
        var inventory = entities.System<InventorySystem>();

        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);
            var human = entities.SpawnEntity("MobHuman", coords);
            var suit = entities.SpawnEntity(Suit, coords);
            Assert.That(inventory.TryEquip(human, suit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(entities.HasComponent<WGArmorDeflectWearerComponent>(human), Is.True);

            var light = entities.SpawnEntity("Bullet9x19mmFMJ", new MapCoordinates(2, 0, mapId));
            var lightEv = new ProjectileReflectAttemptEvent(light, entities.GetComponent<ProjectileComponent>(light), false);
            entities.EventBus.RaiseLocalEvent(human, ref lightEv);
            Assert.That(lightEv.Cancelled, Is.True, "A 9mm round ricochets off the plate.");

            var heavy = entities.SpawnEntity("Bullet762x51mmFMJ", new MapCoordinates(2, 0, mapId));
            var heavyEv = new ProjectileReflectAttemptEvent(heavy, entities.GetComponent<ProjectileComponent>(heavy), false);
            entities.EventBus.RaiseLocalEvent(human, ref heavyEv);
            Assert.That(heavyEv.Cancelled, Is.False, "A full-power rifle round gets through.");

            Assert.That(entities.GetComponent<DamageableComponent>(human).TotalDamage.Float(), Is.Zero);

            Assert.That(inventory.TryUnequip(human, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(entities.HasComponent<WGArmorDeflectWearerComponent>(human), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARunningFieldGoesBeforeThePlate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var inventory = entities.System<InventorySystem>();
        EntityUid human = default, emitter = default;
        MapCoordinates coords = default;

        bool Bounces()
        {
            var round = entities.SpawnEntity("Bullet9x19mmFMJ", new MapCoordinates(2, 0, coords.MapId));
            var ev = new ProjectileReflectAttemptEvent(round, entities.GetComponent<ProjectileComponent>(round), false);
            entities.EventBus.RaiseLocalEvent(human, ref ev);
            return ev.Cancelled;
        }

        await server.WaitAssertion(() =>
        {
            entities.System<SharedMapSystem>().CreateMap(out var mapId);
            coords = new MapCoordinates(0, 0, mapId);
            human = entities.SpawnEntity("MobHuman", coords);
            emitter = entities.SpawnEntity("WGEnergyShieldBulwark", coords);
            Assert.That(inventory.TryEquip(human, entities.SpawnEntity(Suit, coords), "outerClothing", silent: true, force: true));
            Assert.That(inventory.TryEquip(human, emitter, "neck", silent: true, force: true));
            Assert.That(entities.System<ItemToggleSystem>().TryActivate(emitter, human, predicted: false), Is.True);
        });

        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            var field = entities.GetComponent<PersonalShieldComponent>(emitter);
            Assert.That(field.IsUp, Is.True, "The bulwark forms over the Juggernaut.");
            Assert.That(Bounces(), Is.False, "A round the field would stop is left to the field.");

            entities.System<SharedPersonalShieldSystem>().Fracture((emitter, field));
            Assert.That(Bounces(), Is.True, "With the field down, the plate turns it.");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AClientPredictsTakingThePlateOff(bool field)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        var inventory = entities.System<InventorySystem>();
        EntityUid human = default;

        await pair.Server.WaitAssertion(() =>
        {
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
            pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, human);
            Assert.That(inventory.TryEquip(human, entities.SpawnEntity(Suit, map.GridCoords), "outerClothing", silent: true, force: true));
            if (!field)
                return;
            var emitter = entities.SpawnEntity("WGEnergyShieldBulwark", map.GridCoords);
            Assert.That(inventory.TryEquip(human, emitter, "neck", silent: true, force: true));
            Assert.That(entities.System<ItemToggleSystem>().TryActivate(emitter, human, predicted: false), Is.True);
        });
        await pair.RunTicksSync(300);

        // What the inventory window sends; the client predicts it and then resets to the server's state.
        await pair.Client.WaitPost(() =>
            pair.Client.EntMan.RaisePredictiveEvent(new UseSlotNetworkMessage("outerClothing")));
        await pair.RunTicksSync(300);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(human, "outerClothing", out _), Is.False, "The suit came off.");
            Assert.That(entities.HasComponent<WGArmorDeflectWearerComponent>(human), Is.False);
        });
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.EntMan.HasComponent<WGArmorDeflectWearerComponent>(pair.Client.EntMan.GetEntity(entities.GetNetEntity(human))),
                Is.False, "The client drops the marker with the server."));

        await pair.CleanReturnAsync();
    }
}
