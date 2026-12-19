using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Disposal.Unit;
using Content.Server.Power.EntitySystems;
using Content.Shared.Disposal.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks the ASF disk chute: it takes every disk and nothing else, and sends them down a disposal run.</summary>
[TestFixture]
public sealed class AsfDiskChuteTest
{
    private static readonly string[] Disks =
        ["ResearchDisk", "ResearchDisk5000", "ResearchDisk10000", "ResearchDisk35000", "ResearchDisk65000",
         "RogueSiliconResearchDisk5000", "RogueSiliconResearchDisk10000", "RogueSiliconResearchDisk25000",
         "RogueSiliconResearchDisk50000", "TechDiskBluespaceBags"];

    private static readonly string[] Refused = ["MobHuman", "MobMouse", "Crowbar", "GrenadeFlashBang"];

    /// <summary>How many tiles apart the two chutes stand.</summary>
    private const int Length = 6;

    [Test]
    public async Task OnlyDisksGoThrough()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = entities.System<SharedMapSystem>();
        var transforms = entities.System<SharedTransformSystem>();
        var disposals = entities.System<DisposalUnitSystem>();
        EntityUid chute = default, end = default;
        EntityUid[] disks = [];

        // A straight run as a mapper would lay it: a chute on a trunk at each end, pipes between.
        await server.WaitAssertion(() =>
        {
            EntityUid Place(string id, int y, Angle rotation = default)
            {
                var uid = entities.SpawnAttachedTo(id, new EntityCoordinates(map.Grid, 0.5f, y + 0.5f));
                transforms.SetLocalRotation(uid, rotation);
                var xform = entities.GetComponent<TransformComponent>(uid);
                if (!xform.Anchored)
                    transforms.AnchorEntity(uid, xform);
                return uid;
            }

            for (var y = 0; y <= Length; y++)
            {
                maps.SetTile(map.Grid, map.Grid, new Vector2i(0, y), map.Tile.Tile);
            }

            Place("DisposalTrunk", Length);
            for (var y = 1; y < Length; y++)
            {
                Place("DisposalPipe", y);
            }

            Place("DisposalTrunk", 0, Math.PI);
            chute = Place("WGAsfDiskChute", Length);
            end = Place("WGAsfDiskChute", 0);
            foreach (var uid in new[] { chute, end })
            {
                entities.System<PowerReceiverSystem>().SetNeedsPower(uid, false);
            }
        });

        // The chute builds pressure before it can flush.
        await server.WaitRunTicks(1200);

        await server.WaitAssertion(() =>
        {
            var unit = entities.GetComponent<DisposalUnitComponent>(chute);
            var at = entities.GetComponent<TransformComponent>(chute).Coordinates;
            foreach (var id in Refused)
            {
                var other = entities.SpawnAttachedTo(id, at);
                Assert.That(disposals.CanInsert(chute, unit, other), Is.False, $"The disk chute takes {id}.");
                entities.DeleteEntity(other);
            }

            // Dumping takes the disks and leaves the rest in the box. The construction box holds both.
            var storage = entities.System<SharedStorageSystem>();
            var box = entities.SpawnAttachedTo("NFMagnetBoxConstruction", at);
            var steel = entities.SpawnAttachedTo("SheetSteel1", at);
            var dumped = entities.SpawnAttachedTo("ResearchDisk", at);
            Assert.That(storage.Insert(box, steel, out _, playSound: false), Is.True);
            Assert.That(storage.Insert(box, dumped, out _, playSound: false), Is.True);

            var user = entities.SpawnAttachedTo("MobHuman", at);
            var contents = entities.GetComponent<StorageComponent>(box).Container;
            Assert.That(contents.ContainedEntities, Is.EquivalentTo(new[] { steel, dumped }));
            var dump = new DumpEvent(new Queue<EntityUid>(contents.ContainedEntities), user, false, false);
            entities.EventBus.RaiseLocalEvent(chute, ref dump);
            Assert.That(unit.Container.Contains(dumped), Is.True, "Dumping a box doesn't put its disk in the chute.");
            Assert.That(unit.Container.Contains(steel), Is.False, "Dumping a box puts steel in the disk chute.");
            Assert.That(contents.ContainedEntities, Is.EquivalentTo(new[] { steel }), "The box should keep the steel and nothing else.");
            entities.DeleteEntity(user);
            entities.DeleteEntity(box);

            disks = Disks.Select(id => entities.SpawnAttachedTo(id, at)).ToArray();
            foreach (var disk in disks)
            {
                Assert.That(disposals.TryInsert(chute, disk, null), Is.True, $"The disk chute refuses {entities.ToPrettyString(disk)}.");
            }

            disposals.ManualEngage(chute, unit);
        });

        await server.WaitRunTicks(300);

        await server.WaitAssertion(() =>
        {
            foreach (var disk in disks)
            {
                Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(disk), Is.False, $"{entities.ToPrettyString(disk)} is stuck.");
                var distance = Vector2.Distance(transforms.GetWorldPosition(disk), transforms.GetWorldPosition(end));
                Assert.That(distance, Is.LessThan(2f), $"{entities.ToPrettyString(disk)} didn't come out at the far chute.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
