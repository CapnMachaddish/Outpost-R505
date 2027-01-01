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

/// <summary>Checks light rounds ricochet off the Juggernaut while heavier, piercing and grazing ones get through.</summary>
[TestFixture]
public sealed class WGArmorDeflectTest
{
    private const string Suit = "ClothingOuterHardsuitJuggernaut";

    /// <summary>Light enough to bounce, but the Juggernaut lets them graze through.</summary>
    private static readonly string[] Grazes = ["Bullet9x19mmFMJ", "Bullet45_ACPFMJ", "Bullet556x45mmFMJ", "Bullet68x52mmCaseless"];
    private static readonly string[] Bounces = ["Bullet9x19mmHP", "Bullet9x19mmRIP", "Bullet45_ACPUranium", "Bullet762x39mmSubsonic"];
    private static readonly string[] Penetrates = ["Bullet46x30mm", "Bullet762x39mmFMJ", "Bullet762x51mmFMJ", "Bullet127x99mm"];

    [Test]
    public async Task LightRoundsBounceAndHeavyOnesDoNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            void Check(string suit, string[] rounds, bool bounces)
            {
                Assert.That(prototypes.Index<EntityPrototype>(suit).TryComp<WGArmorDeflectComponent>(out var armor, factory), Is.True, suit);
                foreach (var id in rounds)
                {
                    Assert.That(prototypes.Index<EntityPrototype>(id).TryComp<ProjectileComponent>(out var round, factory), Is.True, id);
                    Assert.That(WGArmorDeflectSystem.Bounces(armor!, round!, id), Is.EqualTo(bounces), $"{id} against {suit}");
                }
            }

            Check(Suit, Bounces, true);
            Check(Suit, Grazes, false);
            Check(Suit, Penetrates, false);
            Check("ClothingOuterHardsuitUIDirector", Grazes, true);
            Check("ClothingOuterHardsuitWizard", Grazes, true);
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
            var human = entities.Spawn("MobHuman", coords);
            var suit = entities.Spawn(Suit, coords);
            Assert.That(inventory.TryEquip(human, suit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(entities.HasComponent<WGArmorDeflectWearerComponent>(human), Is.True);

            var light = entities.Spawn("Bullet9x19mmHP", new MapCoordinates(2, 0, mapId));
            var lightEv = new ProjectileReflectAttemptEvent(light, entities.GetComponent<ProjectileComponent>(light), false);
            entities.EventBus.RaiseLocalEvent(human, ref lightEv);
            Assert.That(lightEv.Cancelled, Is.True, "A hollow-point 9mm round ricochets off the plate.");

            var heavy = entities.Spawn("Bullet762x51mmFMJ", new MapCoordinates(2, 0, mapId));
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
            var round = entities.Spawn("Bullet9x19mmHP", new MapCoordinates(2, 0, coords.MapId));
            var ev = new ProjectileReflectAttemptEvent(round, entities.GetComponent<ProjectileComponent>(round), false);
            entities.EventBus.RaiseLocalEvent(human, ref ev);
            return ev.Cancelled;
        }

        await server.WaitAssertion(() =>
        {
            entities.System<SharedMapSystem>().CreateMap(out var mapId);
            coords = new MapCoordinates(0, 0, mapId);
            human = entities.Spawn("MobHuman", coords);
            emitter = entities.Spawn("WGEnergyShieldBulwark", coords);
            Assert.That(inventory.TryEquip(human, entities.Spawn(Suit, coords), "outerClothing", silent: true, force: true));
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
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, human);
            Assert.That(inventory.TryEquip(human, entities.SpawnAttachedTo(Suit, map.GridCoords), "outerClothing", silent: true, force: true));
            if (!field)
                return;
            var emitter = entities.SpawnAttachedTo("WGEnergyShieldBulwark", map.GridCoords);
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
