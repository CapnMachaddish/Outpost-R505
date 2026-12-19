using System.Linq;
using Content.Server._WG.Reckoning;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Reckoning;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Reckoning;

/// <summary>Each side's arrivals carry that side's year, and the marines carry their sealed orders.</summary>
public sealed class WGReckoningTest
{
    [Test]
    public async Task EachSideKeepsItsOwnYear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var protos = server.ResolveDependency<IPrototypeManager>();
        var inventory = entities.System<InventorySystem>();
        var reckonings = entities.System<WGReckoningSystem>();

        await server.WaitAssertion(() =>
        {
            (EntityUid Mob, EntityUid Pda, EntityUid Pack) Arrive(string company)
            {
                var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
                entities.EnsureComponent<CompanyComponent>(mob).CompanyName = company;
                var pda = entities.SpawnAttachedTo("PassengerPDA", map.GridCoords);
                var pack = entities.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
                Assert.That(inventory.TryEquip(mob, pda, "id", force: true), $"could not give the {company} arrival a PDA.");
                Assert.That(inventory.TryEquip(mob, pack, "back", force: true), $"could not give the {company} arrival a pack.");
                reckonings.Apply(mob);
                return (mob, pda, pack);
            }

            int Year(EntityUid pda) => entities.GetComponent<PdaComponent>(pda).DateOverride?.Year ?? 0;

            var marine = Arrive("TSF");
            var vanguard = Arrive("PDV");
            var drifter = Arrive("None");

            Assert.That(Year(marine.Pda), Is.EqualTo(protos.Index<WGReckoningPrototype>("WGReckoningUnitedNations").Year));
            Assert.That(Year(vanguard.Pda), Is.EqualTo(protos.Index<WGReckoningPrototype>("WGReckoningDynasty").Year));
            Assert.That(Year(drifter.Pda), Is.EqualTo(protos.Index<WGReckoningPrototype>("WGReckoningCivil").Year),
                "someone with no side did not get the civil calendar.");
            Assert.That(Year(marine.Pda), Is.Not.EqualTo(Year(vanguard.Pda)), "the marines and the Vanguard agree on the year.");

            var card = entities.GetComponent<PdaComponent>(marine.Pda).ContainedId;
            Assert.That(card, Is.Not.Null, "the test PDA came without an ID card.");
            Assert.That(entities.TryGetComponent<WGIdLineComponent>(card, out var line), Is.True, "a marine's card has no muster year.");
            var years = protos.Index<WGReckoningPrototype>("WGReckoningUnitedNations").IdYears;
            Assert.That(line!.Year, Is.InRange(years.X, years.Y));

            var drifterCard = entities.GetComponent<PdaComponent>(drifter.Pda).ContainedId;
            Assert.That(entities.HasComponent<WGIdLineComponent>(drifterCard), Is.False, "a card with no side carries a dated line.");

            // The marine's pack holds the sealed orders, sealed, with the orders inside. Nobody else is issued any.
            var orders = entities.GetComponent<StorageComponent>(marine.Pack).Container.ContainedEntities
                .Where(e => entities.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "WGSealedOrdersUN").ToList();
            Assert.That(orders, Has.Count.EqualTo(1), "a marine arrived without sealed orders.");
            Assert.That(entities.GetComponent<EnvelopeComponent>(orders[0]).State, Is.EqualTo(EnvelopeComponent.EnvelopeState.Sealed));
            var slots = entities.System<ItemSlotsSystem>();
            Assert.That(slots.GetItemOrNull(orders[0], "letter_slot"), Is.Not.Null, "the sealed envelope is empty.");
            Assert.That(entities.GetComponent<StorageComponent>(vanguard.Pack).Container.ContainedEntities, Is.Empty,
                "the Vanguard was issued papers.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void LeapDayFitsEveryYear()
    {
        Assert.That(DateTime.DaysInMonth(2139, 2), Is.EqualTo(28));
        var leap = new DateTime(2024, 2, 29);
        foreach (var year in new[] { 392, 2139, 2481, 2526 })
        {
            var day = Math.Min(leap.Day, DateTime.DaysInMonth(year, leap.Month));
            Assert.That(() => new DateTime(year, leap.Month, day), Throws.Nothing);
        }
    }
}
