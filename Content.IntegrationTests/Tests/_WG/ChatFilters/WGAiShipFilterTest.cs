#nullable enable
using System.Numerics;
using Content.Client._WG.ChatFilters;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.ShipAi;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ChatFilters;

/// <summary>The Ship quick filter knows the ship an AI owns, in its core and out in its cyborg.</summary>
[TestFixture]
[TestOf(typeof(WGChatFiltersUIController))]
public sealed class WGAiShipFilterTest
{
    [Test]
    public async Task FilterKnowsTheShipAnAiOwnsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var session = pair.Player!;
        var minds = entMan.System<SharedMindSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var meta = entMan.System<MetaDataSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, borg = default, card = default;
        await server.WaitPost(() =>
        {
            for (var x = 1; x < 5; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            meta.SetEntityName(map.Grid.Owner, "Ambition NX-432");
            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            borg = entMan.SpawnAttachedTo("WGBorgAiShip", new EntityCoordinates(map.Grid.Owner, new Vector2(2.5f, 0.5f)));
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId, "Testing Designation").Owner, brain);
        });
        await pair.RunSeconds(4);
        Assert.That(await ReadShip(pair), Is.Empty, "An AI that owns no ship has one in its filters.");

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGAiDeedServerSystem>().TryIssue(brain, out card), Is.True);
            ShipAccessTest.GiveDeed(entMan, card, map.Grid.Owner);
        });
        await pair.RunSeconds(4);
        Assert.That(await ReadShip(pair), Is.EqualTo("Ambition"), "In its core.");

        await server.WaitPost(() => remotes.AiTakeControl(brain, borg));
        await pair.RunSeconds(4);
        Assert.That(session.AttachedEntity, Is.EqualTo(borg));
        Assert.That(await ReadShip(pair), Is.EqualTo("Ambition"), "Out in its cyborg.");

        await server.WaitPost(() => meta.SetEntityName(map.Grid.Owner, "Second Wind NX-432"));
        await pair.RunSeconds(4);
        Assert.That(await ReadShip(pair), Is.EqualTo("Second Wind"), "After the ship was renamed.");

        await server.WaitPost(() => remotes.ReturnMindIntoAi(borg));
        await pair.RunSeconds(4);
        Assert.That(session.AttachedEntity, Is.EqualTo(brain));
        Assert.That(await ReadShip(pair), Is.EqualTo("Second Wind"), "Back in its core.");

        await server.WaitPost(() => entMan.DeleteEntity(card));
        await pair.RunSeconds(4);
        Assert.That(await ReadShip(pair), Is.Empty, "The filters still have a ship the AI no longer owns.");

        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>The ship the client's filters read for the character being played.</summary>
    private static async Task<string> ReadShip(TestPair pair)
    {
        var ship = string.Empty;
        await pair.Client.WaitPost(() =>
        {
            var filters = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<WGChatFiltersUIController>();
            filters.RefreshIdentity();
            ship = filters.Identity.Ship ?? string.Empty;
        });
        return ship;
    }
}
