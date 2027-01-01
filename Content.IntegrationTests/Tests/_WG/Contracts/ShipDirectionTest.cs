#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Shipyard;
using Content.Shared.Buckle;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>The message that says where a lent or bought ship is goes by the deck its reader is on, seated or not.</summary>
[TestFixture]
[TestOf(typeof(ShipyardDirectionSystem))]
public sealed class ShipDirectionTest
{
    private const string ShipName = "WG Direction Test Ship";

    [Test]
    public async Task ASeatedPlayerGetsTheSameDirection()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        string[] Lines() => chat.History.Select(line => line.Msg.Message).Where(text => text.Contains(ShipName)).ToArray();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var transforms = entMan.System<SharedTransformSystem>();
            var directions = entMan.System<ShipyardDirectionSystem>();

            // A deck turned a quarter to the left: what lies east of it in the world lies south by its own compass.
            var deck = maps.CreateGridEntity(map.MapId);
            maps.SetTile(deck.Owner, deck.Comp, Vector2i.Zero, map.Tile.Tile);
            transforms.SetWorldPosition(deck.Owner, new Vector2(200f, 0f));
            transforms.SetWorldRotation(deck.Owner, Angle.FromDegrees(90));
            var ship = maps.CreateGridEntity(map.MapId);
            maps.SetTile(ship.Owner, ship.Comp, Vector2i.Zero, map.Tile.Tile);
            transforms.SetWorldPosition(ship.Owner, new Vector2(300f, 0f));
            entMan.System<MetaDataSystem>().SetEntityName(ship.Owner, ShipName);

            var at = new EntityCoordinates(deck.Owner, 0.5f, 0.5f);
            var chair = entMan.SpawnAttachedTo("Chair", at);
            var mob = entMan.SpawnAttachedTo("MobHuman", at);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            directions.SendShipDirectionMessage(mob, ship.Owner);

            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(mob, mob, chair), Is.True, "Precondition: they can sit down.");
            Assert.That(entMan.GetComponent<TransformComponent>(mob).ParentUid, Is.EqualTo(chair), "Precondition: the chair is their parent.");
            directions.SendShipDirectionMessage(mob, ship.Owner);
        });

        for (var tick = 0; tick < 300 && Lines().Length < 2; tick++)
            await pair.RunTicksSync(1);

        Assert.That(Lines(), Has.Length.EqualTo(2), "Both messages should arrive.");
        Assert.That(Lines(), Has.All.Contain("south"));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}
