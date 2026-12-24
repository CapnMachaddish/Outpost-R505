#nullable enable
using System.IO;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceDwarf;
using Content.Server.IdentityManagement;
using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Shared._Goobstation.Construction;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Lathe;
using Content.Shared.Mind;
using Content.Shared.Research.Prototypes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>A mark goes on the dwarf's own fresh metalwork, once, under a name everyone can already see, and stays.</summary>
[TestFixture]
[TestOf(typeof(WGMakersMarkSystem))]
public sealed class DwarfMakersMarkTest : WolfmedGameTest
{
    private WGMakersMarkSystem Marks => SEntMan.System<WGMakersMarkSystem>();

    [Test]
    public async Task OwnWorkIsMarkedOnceAndKeepsIt()
    {
        var map = await CreateTestMap();
        EntityUid dwarf = default, other = default, girder = default, welder = default;

        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            other = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0, 1));
            girder = SEntMan.SpawnAtPosition("Girder", At(map, 1));
            welder = SEntMan.SpawnAtPosition("Welder", At(map, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(dwarf, welder), Is.True);

            Assert.That(Marks.TryStrike(Ent(dwarf), girder, welder), Is.False, "a girder nobody built was marked.");
            var built = new ConstructedEvent(girder);
            SEntMan.EventBus.RaiseLocalEvent(dwarf, ref built);
            Assert.That(Marks.CanMark(Ent(dwarf), girder), Is.True);
            Assert.That(Marks.CanMark(Ent(other), girder), Is.False, "another dwarf could sign it.");

            Assert.That(Marks.TryStrike(Ent(dwarf), girder, welder), Is.False, "the welder isn't lit.");
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(welder), Is.True);

            var mask = SEntMan.SpawnAtPosition("ClothingMaskGas", At(map, 0));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(dwarf, mask, "mask", force: true), Is.True);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Marks.TryStrike(Ent(dwarf), girder, welder), Is.False, "a masked dwarf signed its real name.");
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(dwarf, "mask", force: true), Is.True);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() => Assert.That(Marks.TryStrike(Ent(dwarf), girder, welder), Is.True));
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            var name = SEntMan.GetComponent<MetaDataComponent>(dwarf).EntityName;
            Assert.That(name, Is.Not.Empty);
            var examine = SEntMan.System<ExamineSystemShared>();
            Assert.That(SEntMan.GetComponent<WGMakersMarkComponent>(girder).Maker, Is.EqualTo(name));
            Assert.That(examine.GetExamineText(girder, other).ToString(), Does.Contain(name));
            Assert.That(Marks.CanMark(Ent(dwarf), girder), Is.False, "it could be marked twice.");

            // The next stage of a build is this dwarf's work only if the dwarf made it so.
            var frame = SEntMan.SpawnAtPosition("Girder", At(map, 2));
            var strangers = new WGBuildAdvancedEvent(frame, frame);
            SEntMan.EventBus.RaiseLocalEvent(dwarf, ref strangers);
            Assert.That(Marks.CanMark(Ent(dwarf), frame), Is.False, "finishing someone else's work made it the dwarf's own.");
        });
    }

    [Test]
    public async Task APrintBelongsToWhoeverQueuedIt()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            var dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            var other = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0, 1));
            var lathe = SEntMan.SpawnAtPosition("Autolathe", At(map, 2));
            SEntMan.GetComponent<LatheComponent>(lathe).CurrentRecipe = SProtoMan.Index<LatheRecipePrototype>("Wrench");
            SEntMan.EnsureComponent<LatheProducingComponent>(lathe).Actor = dwarf;
            SEntMan.System<LatheSystem>().FinishProducing(lathe);

            var wrench = EntityUid.Invalid;
            var things = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (things.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "Wrench")
                    wrench = uid;
            }

            Assert.That(wrench.IsValid(), Is.True, "Precondition: nothing was printed.");
            Assert.That(Marks.CanMark(Ent(dwarf), wrench), Is.True);
            Assert.That(Marks.CanMark(Ent(other), wrench), Is.False);
            Assert.That(SEntMan.HasComponent<WGMakersMarkComponent>(wrench), Is.False, "the print was tagged.");
        });
    }

    [Test]
    public async Task TwoPeoplesPrintsStayApart()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            var dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            var human = SEntMan.SpawnAtPosition("MobHuman", At(map, 0, 1));
            var lathe = SEntMan.SpawnAtPosition("Autolathe", At(map, 2));
            var comp = SEntMan.GetComponent<LatheComponent>(lathe);
            var recipe = SProtoMan.Index<LatheRecipePrototype>("Wrench");
            var lathes = SEntMan.System<LatheSystem>();
            foreach (var person in new[] { dwarf, dwarf, human, dwarf })
            {
                Assert.That(lathes.TryAddToQueue(lathe, recipe, 1, comp, person, true), Is.True);
            }

            Assert.That(comp.Queue.Select(batch => batch.ItemsRequested), Is.EqualTo(new[] { 2, 1, 1 }));
            Assert.That(comp.Queue.Select(batch => batch.Actor),
                Is.EqualTo(new NetEntity?[] { SEntMan.GetNetEntity(dwarf), SEntMan.GetNetEntity(human), SEntMan.GetNetEntity(dwarf) }));
            Assert.That(comp.Queue.Select(batch => batch.Index), Is.Unique, "the menu couldn't tell them apart.");
        });
    }

    [Test]
    public async Task AScrambledBodyCantSign()
    {
        var map = await CreateTestMap();
        EntityUid dwarf = default, wrench = default, welder = default;
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            wrench = SEntMan.SpawnAtPosition("Wrench", At(map, 1));
            welder = SEntMan.SpawnAtPosition("Welder", At(map, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(dwarf, welder), Is.True);
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(welder), Is.True);
            Marks.Note(Ent(dwarf), wrench);

            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, SEntMan.GetComponent<MetaDataComponent>(dwarf).EntityName);
            minds.TransferTo(mind, dwarf);
            // As the DNA scrambler implant does.
            SEntMan.System<MetaDataSystem>().SetEntityName(dwarf, "Somebody Else", raiseEvents: false);
            SEntMan.System<IdentitySystem>().QueueIdentityUpdate(dwarf);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
            Assert.That(Marks.TryStrike(Ent(dwarf), wrench, welder), Is.False, "a scrambled dwarf signed with another name."));
    }

    [Test]
    public async Task AMarkOutlastsASave()
    {
        var map = await CreateTestMap();
        EntityUid dwarf = default, wrench = default, welder = default;
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            wrench = SEntMan.SpawnAtPosition("Wrench", At(map, 1));
            welder = SEntMan.SpawnAtPosition("Welder", At(map, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(dwarf, welder), Is.True);
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(welder), Is.True);
            Marks.Note(Ent(dwarf), wrench);
        });
        // A new body shows its name to others from its first update on.
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Marks.TryStrike(Ent(dwarf), wrench, welder), Is.True));
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            var struck = SEntMan.GetComponent<WGMakersMarkComponent>(wrench);
            var loader = SEntMan.System<MapLoaderSystem>();
            using var writer = new StringWriter();
            Assert.That(loader.TrySaveEntity(wrench, writer), Is.True);

            // This is how a deposit box and a stored ship keep things.
            using var reader = new StringReader(writer.ToString());
            Assert.That(loader.TryLoadEntity(reader, "a marked wrench", out var loaded), Is.True);
            var mark = SEntMan.GetComponent<WGMakersMarkComponent>(loaded!.Value);
            Assert.That(mark.Maker, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(dwarf).EntityName));
            Assert.That(mark.MadeAt, Is.EqualTo(struck.MadeAt).And.GreaterThan(0));
            SEntMan.DeleteEntity(loaded.Value);
        });
    }
    private Entity<WGMakerComponent> Ent(EntityUid dwarf)
    {
        return (dwarf, SEntMan.GetComponent<WGMakerComponent>(dwarf));
    }
}
