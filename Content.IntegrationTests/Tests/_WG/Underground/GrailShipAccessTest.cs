#nullable enable
using System.Linq;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>Ships sold at the Grail must work without the retired faction's credentials.</summary>
[TestFixture]
public sealed class GrailShipAccessTest
{
    [Test]
    public async Task AirlocksAndRepairsNeedNoUndergroundAccess()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var loader = entities.System<MapLoaderSystem>();
        var maps = entities.System<SharedMapSystem>();
        var readers = entities.System<AccessReaderSystem>();

        await server.WaitAssertion(() =>
        {
            var vessels = server.ProtoMan.EnumeratePrototypes<VesselPrototype>()
                .Where(v => v.Group == ShipyardConsoleUiKey.Syndicate).ToList();
            Assert.That(vessels, Is.Not.Empty);
            foreach (var vessel in vessels)
            {
                maps.CreateMap(out var map);
                try
                {
                    Assert.That(loader.TryLoadGrid(map, vessel.ShuttlePath, out var grid), Is.True, vessel.ID);
                    var ship = grid!.Value.Owner;
                    var doors = entities.EntityQueryEnumerator<AirlockComponent, TransformComponent>();
                    var count = 0;
                    while (doors.MoveNext(out var door, out _, out var transform))
                    {
                        if (transform.GridUid != ship)
                            continue;

                        count++;
                        Assert.That(readers.GetMainAccessReader(door, out var reader), Is.True, vessel.ID);
                        Assert.That(reader!.Value.Comp.AccessLists.SelectMany(list => list).Select(level => level.Id),
                            Has.None.EqualTo("Underground").And.None.EqualTo("Godfather"), $"{vessel.ID} at {transform.LocalPosition}");
                    }

                    Assert.That(count, Is.Positive, vessel.ID);
                    if (entities.TryGetComponent<ShipRepairDataComponent>(ship, out var repair))
                    {
                        Assert.That(repair.EntityPalette.Any(p => p.Id.StartsWith("Airlock")
                            && (p.Id.Contains("Underground") || p.Id.Contains("Godfather"))), Is.False, vessel.ID);
                    }
                }
                finally
                {
                    maps.DeleteMap(map);
                }
            }
        });
        await pair.CleanReturnAsync();
    }
}
