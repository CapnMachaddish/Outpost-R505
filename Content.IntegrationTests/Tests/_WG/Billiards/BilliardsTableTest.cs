#nullable enable annotations

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Billiards;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Billiards;

/// <summary>Billiards tables in the world: pieces share one game, play takes a cue, and turns pass between seated players.</summary>
public sealed class BilliardsTableTest
{
    [Test]
    public async Task PiecesShareOneGameAndShotsNeedACue()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var ui = em.System<SharedUserInterfaceSystem>();
        var xforms = em.System<SharedTransformSystem>();

        EntityUid root = default;
        EntityUid farPiece = default;
        EntityUid alice = default;
        EntityUid bob = default;

        void Send(EntityUid actor, BoundUserInterfaceMessage message)
        {
            message.Actor = actor;
            ui.RaiseUiMessage(root, WGBilliardsUiKey.Key, message);
        }

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var billiards = em.System<SharedBilliardsTableSystem>();
            var pieces = new List<EntityUid>();
            for (var x = 0; x < 3; x++)
            {
                for (var y = 0; y < 2; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                    var piece = em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
                    Assert.That(em.GetComponent<TransformComponent>(piece).Anchored, Is.True);
                    pieces.Add(piece);
                }
            }

            root = pieces[0];
            farPiece = pieces[5];

            // Beside the far end of the table: three tiles from the root piece, one from the nearest.
            alice = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 3.5f, 0.5f));
            bob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 3.5f, 1.5f));

            foreach (var piece in pieces)
            {
                Assert.That(billiards.GetRoot((piece, em.GetComponent<WGBilliardsTableComponent>(piece))),
                    Is.EqualTo(root), "Every piece should lead to the bottom left one.");
            }

            em.EventBus.RaiseLocalEvent(farPiece, new ActivateInWorldEvent(alice, farPiece, true));
            em.EventBus.RaiseLocalEvent(farPiece, new ActivateInWorldEvent(bob, farPiece, true));
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, alice), Is.True);
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, bob), Is.True);
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var table = em.GetComponent<WGBilliardsTableComponent>(root);
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, alice), Is.True, "The window should stay open at the far end of the table.");
            Assert.That(table.Balls, Has.Count.EqualTo(BilliardsSimulation.BallCount), "The table starts racked.");

            Send(alice, new BilliardsNewGameMessage(BilliardsMode.Casual));
            Assert.That(table.Mode, Is.EqualTo(BilliardsMode.Unselected), "Alice picked a game without a cue.");

            var hands = em.System<SharedHandsSystem>();
            foreach (var player in new[] { alice, bob })
            {
                var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(player).Coordinates);
                Assert.That(hands.TryPickupAnyHand(player, cue), Is.True);
            }

            Send(bob, new BilliardsShootMessage(Vector2.UnitX, 1f));
            Assert.That(table.Shots, Is.EqualTo(0), "Bob shot before any game was picked.");

            Send(alice, new BilliardsNewGameMessage(BilliardsMode.Casual));
            Assert.That(table.Mode, Is.EqualTo(BilliardsMode.Casual));
            Assert.That(table.Players, Has.Count.EqualTo(1), "Starting the game seats Alice.");

            Send(bob, new BilliardsJoinMessage());
            Assert.That(table.Players, Has.Count.EqualTo(2));
            Assert.That(table.Turn, Is.EqualTo(0));

            Send(bob, new BilliardsNewGameMessage(BilliardsMode.Killer));
            Assert.That(table.Mode, Is.EqualTo(BilliardsMode.Casual), "Bob restarted a game in progress.");

            Send(bob, new BilliardsShootMessage(Vector2.UnitX, 1f));
            Assert.That(table.Shots, Is.EqualTo(0), "Bob shot out of turn.");

            Send(alice, new BilliardsShootMessage(Vector2.UnitX, 1f));
            Assert.That(table.Shots, Is.EqualTo(1));
            Assert.That(table.ShotEnd, Is.Not.Null);

            Send(alice, new BilliardsShootMessage(Vector2.UnitX, 1f));
            Assert.That(table.Shots, Is.EqualTo(1), "The balls were still rolling.");
        });

        // The longest a shot can roll, plus margin.
        await pair.RunSeconds(BilliardsSimulation.MaxSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var table = em.GetComponent<WGBilliardsTableComponent>(root);
            Assert.That(table.ShotEnd, Is.Null, "The shot should have come to rest.");
            Assert.That(table.Balls[BilliardsSimulation.CueBall].Position, Is.Not.EqualTo(BilliardsSimulation.HeadSpot));

            // Within the window's own range of the root piece, but over two tiles from every piece.
            xforms.SetCoordinates(alice, new EntityCoordinates(map.Grid.Owner, 1.5f, 4.5f));
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, alice), Is.False, "Alice walked away from the table.");
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, bob), Is.True);

            // A message to a piece that doesn't hold the game is ignored, though Bob holds a cue and that piece has
            // no game, so without the root check he could start one there. The engine drops a message to a piece
            // whose window nobody has open, so his window is opened on it directly.
            ui.OpenUi(farPiece, WGBilliardsUiKey.Key, bob);
            Assert.That(ui.IsUiOpen(farPiece, WGBilliardsUiKey.Key, bob), Is.True);
            ui.RaiseUiMessage(farPiece, WGBilliardsUiKey.Key, new BilliardsNewGameMessage(BilliardsMode.Freeplay) { Actor = bob });
            Assert.That(em.GetComponent<WGBilliardsTableComponent>(farPiece).Mode, Is.EqualTo(BilliardsMode.Unselected),
                "A piece that doesn't hold the game took a message.");
            Assert.That(em.GetComponent<WGBilliardsTableComponent>(root).Mode, Is.EqualTo(BilliardsMode.Casual));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WindowStaysOpenBesideAPieceFarFromTheRoot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var ui = em.System<SharedUserInterfaceSystem>();

        EntityUid root = default;
        EntityUid player = default;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var pieces = new List<EntityUid>();
            for (var x = 0; x <= 8; x++)
            {
                for (var y = 0; y < 2; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }

                // A row of eight pieces, under the twelve-piece limit.
                if (x < 8)
                    pieces.Add(em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, x + 0.5f, 0.5f)));
            }

            root = pieces[0];

            // Eight tiles from the root piece, past the window's own range of it, and one from the end piece.
            player = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 8.5f, 0.5f));
            em.EventBus.RaiseLocalEvent(pieces[7], new ActivateInWorldEvent(player, pieces[7], true));
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, player), Is.True);
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(root, WGBilliardsUiKey.Key, player), Is.True,
                "The window should stay open beside the far end of the table.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OversizedClusterHoldsAShotInProgress()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var ui = em.System<SharedUserInterfaceSystem>();

        EntityUid root = default;
        var gap = new List<EntityUid>();
        List<BilliardsBall> before = default!;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var pieces = new List<EntityUid>();
            for (var x = 0; x < 7; x++)
            {
                for (var y = 0; y < 3; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }

                // Two six-piece tables, with the middle column left open.
                for (var y = 0; y < 2; y++)
                {
                    if (x != 3)
                        pieces.Add(em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f)));
                }
            }

            root = pieces[0];
            var alice = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 1.5f, 2.5f));
            var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(alice).Coordinates);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(alice, cue), Is.True);
            em.EventBus.RaiseLocalEvent(root, new ActivateInWorldEvent(alice, root, true));

            ui.RaiseUiMessage(root, WGBilliardsUiKey.Key, new BilliardsNewGameMessage(BilliardsMode.Casual) { Actor = alice });
            ui.RaiseUiMessage(root, WGBilliardsUiKey.Key, new BilliardsShootMessage(Vector2.UnitX, 1f) { Actor = alice });
            var table = em.GetComponent<WGBilliardsTableComponent>(root);
            Assert.That(table.ShotEnd, Is.Not.Null);
            before = new List<BilliardsBall>(table.Balls);

            // Filling the gap mid-shot joins them into one fourteen-piece cluster.
            for (var y = 0; y < 2; y++)
            {
                gap.Add(em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, 3.5f, y + 0.5f)));
            }
        });

        await pair.RunSeconds(BilliardsSimulation.MaxSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var table = em.GetComponent<WGBilliardsTableComponent>(root);
            Assert.That(table.ShotEnd, Is.Not.Null, "An oversized cluster resolved its shot.");
            Assert.That(table.Balls, Is.EqualTo(before), "An oversized cluster moved its balls.");
            Assert.That(table.Players[0].Score, Is.Zero);

            foreach (var piece in gap)
            {
                em.DeleteEntity(piece);
            }
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var table = em.GetComponent<WGBilliardsTableComponent>(root);
            Assert.That(table.ShotEnd, Is.Null, "The shot should resolve once the table is put back.");
            Assert.That(table.Balls, Is.Not.EqualTo(before));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoloPlayerKeepsStripesOnRejoining()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var ui = em.System<SharedUserInterfaceSystem>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = 0; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            var table = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            var alice = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 0.5f, 1.5f));
            var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(alice).Coordinates);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(alice, cue), Is.True);
            em.EventBus.RaiseLocalEvent(table, new ActivateInWorldEvent(alice, table, true));

            void Send(BoundUserInterfaceMessage message)
            {
                message.Actor = alice;
                ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, message);
            }

            Send(new BilliardsNewGameMessage(BilliardsMode.SolidsStripes));
            Assert.That(comp.Players, Has.Count.EqualTo(1));

            // Alice took stripes, with two stripes and one solid down.
            comp.SolidsPlayer = 1;
            comp.AwaitingBreak = false;
            foreach (var ball in new[] { 1, 9, 10 })
            {
                comp.Balls[ball] = comp.Balls[ball] with { Pocketed = true };
            }

            Send(new BilliardsLeaveMessage());
            Assert.That(comp.Players, Is.Empty);

            Send(new BilliardsJoinMessage());
            Assert.That(comp.Players, Has.Count.EqualTo(1));
            Assert.That(comp.SolidsPlayer, Is.EqualTo(1), "Alice should get stripes back.");
            Assert.That(comp.Players[0].Score, Is.EqualTo(2), "Alice's score counts her two stripes.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CuesComeFromAndGoBackToTheRack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var hands = em.System<SharedHandsSystem>();
            var racks = em.System<WGBilliardsCueRackSystem>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = 0; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            var table = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var player = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 0.5f, 1.5f));
            var rack = racks.GetRack(table)!.Value;
            Assert.That(rack.Comp.Cues, Is.EqualTo(8), "A new table comes with a full rack.");

            Assert.That(racks.TryTakeCue(rack, player), Is.True);
            Assert.That(rack.Comp.Cues, Is.EqualTo(7));
            var cue = hands.EnumerateHeld(player).Single(held => em.HasComponent<WGBilliardsCueComponent>(held));

            Assert.That(racks.TryReturnCue(rack, cue), Is.True);
            Assert.That(rack.Comp.Cues, Is.EqualTo(8));
            Assert.That(racks.TryReturnCue(rack, em.SpawnAttachedTo("WGBilliardsCue", map.GridCoords)), Is.False,
                "A full rack took another cue.");

            for (var i = 0; i < 8; i++)
            {
                rack.Comp.Cues--;
            }

            Assert.That(racks.TryTakeCue(rack, player), Is.False, "An empty rack gave a cue.");

            // A table built by hand starts with an empty rack.
            var built = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 5.5f));
            new Content.Server._WG.Billiards.WGEmptyCueRack().PerformAction(built, null, em);
            Assert.That(em.GetComponent<WGBilliardsCueRackComponent>(built).Cues, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PryingUpATableDropsItsCues()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var construction = em.System<Content.Server.Construction.ConstructionSystem>();
            var racks = em.System<WGBilliardsCueRackSystem>();
            for (var x = -1; x <= 1; x++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            var table = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var rack = racks.GetRack(table)!.Value;
            rack.Comp.Cues = 5;

            Assert.That(construction.ChangeNode(table, null, "frame"), Is.True);
            Assert.That(em.Deleted(table) || em.IsQueuedForDeletion(table), Is.True, "The table became its frame.");
            Assert.That(CountCues(em), Is.EqualTo(5), "Prying up the table should drop its racked cues.");

            var frame = FindOne(em, "WGBilliardsTableFrame");
            Assert.That(construction.ChangeNode(frame, null, "table"), Is.True);
            var rebuilt = FindOne(em, "WGBilliardsTable");
            Assert.That(em.GetComponent<WGBilliardsCueRackComponent>(rebuilt).Cues, Is.Zero,
                "A table rebuilt on its frame should start with an empty rack.");
        });

        await pair.CleanReturnAsync();
    }

    private static int CountCues(IEntityManager em)
    {
        var count = 0;
        var query = em.AllEntityQueryEnumerator<WGBilliardsCueComponent>();
        while (query.MoveNext(out _))
        {
            count++;
        }

        return count;
    }

    private static EntityUid FindOne(IEntityManager em, string id)
    {
        var query = em.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == id && !em.IsQueuedForDeletion(uid))
                return uid;
        }

        Assert.Fail($"No {id} found.");
        return default;
    }

    [Test]
    public async Task OversizedClusterDoesNotOpenFromAnyPiece()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var ui = em.System<SharedUserInterfaceSystem>();
            var pieces = new List<EntityUid>();
            for (var x = 0; x < 7; x++)
            {
                for (var y = 0; y < 2; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                    pieces.Add(em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f)));
                }
            }

            var player = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 3.5f, 2.5f));
            foreach (var piece in pieces)
            {
                em.EventBus.RaiseLocalEvent(piece, new ActivateInWorldEvent(player, piece, true));
                foreach (var other in pieces)
                {
                    Assert.That(ui.IsUiOpen(other, WGBilliardsUiKey.Key, player), Is.False,
                        "Fourteen joined pieces are over the twelve-piece limit.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JoiningTwoOpenTablesPastTheLimitClosesBoth()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var ui = em.System<SharedUserInterfaceSystem>();

        EntityUid left = default;
        EntityUid right = default;
        EntityUid alice = default;
        EntityUid bob = default;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            for (var x = 0; x < 7; x++)
            {
                for (var y = 0; y < 2; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                    // Two six-piece tables, with the middle column left open.
                    if (x != 3)
                        em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
                }
            }

            var lookup = em.System<EntityLookupSystem>();
            var billiards = em.System<SharedBilliardsTableSystem>();
            EntityUid PieceAt(int x)
            {
                foreach (var uid in lookup.GetEntitiesIntersecting(map.MapId, new Box2(x + 0.4f, 0.4f, x + 0.6f, 0.6f)))
                {
                    if (em.TryGetComponent(uid, out WGBilliardsTableComponent? table))
                        return billiards.GetRoot((uid, table));
                }

                return default;
            }

            left = PieceAt(0);
            right = PieceAt(4);
            Assert.That(left, Is.Not.EqualTo(right));

            alice = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 1.5f, 2.5f));
            bob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 5.5f, 2.5f));
            var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(alice).Coordinates);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(alice, cue), Is.True);
            em.EventBus.RaiseLocalEvent(left, new ActivateInWorldEvent(alice, left, true));
            em.EventBus.RaiseLocalEvent(right, new ActivateInWorldEvent(bob, right, true));
            Assert.That(ui.IsUiOpen(left, WGBilliardsUiKey.Key, alice), Is.True);
            Assert.That(ui.IsUiOpen(right, WGBilliardsUiKey.Key, bob), Is.True);

            // Filling the gap joins them into one fourteen-piece cluster.
            for (var y = 0; y < 2; y++)
            {
                em.SpawnAttachedTo("CoyoteTableSnooker", new EntityCoordinates(map.Grid.Owner, 3.5f, y + 0.5f));
            }
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(left, WGBilliardsUiKey.Key, alice), Is.False, "The left table's window stayed open.");
            Assert.That(ui.IsUiOpen(right, WGBilliardsUiKey.Key, bob), Is.False, "The right table's window stayed open.");

            // The engine drops a message to a closed window, so open it again directly to reach the root guard.
            var table = em.GetComponent<WGBilliardsTableComponent>(left);
            ui.OpenUi(left, WGBilliardsUiKey.Key, alice);
            Assert.That(ui.IsUiOpen(left, WGBilliardsUiKey.Key, alice), Is.True);
            ui.RaiseUiMessage(left, WGBilliardsUiKey.Key, new BilliardsNewGameMessage(BilliardsMode.Freeplay) { Actor = alice });
            Assert.That(table.Mode, Is.EqualTo(BilliardsMode.Unselected), "An oversized cluster took a message.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EliminatedKillerPlayerCannotTakeTheTurnOnRejoining()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var ui = em.System<SharedUserInterfaceSystem>();
            var hands = em.System<SharedHandsSystem>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = 0; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            var table = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            var players = new EntityUid[3];
            for (var i = 0; i < players.Length; i++)
            {
                players[i] = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, i - 0.5f, 1.5f));
                var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(players[i]).Coordinates);
                Assert.That(hands.TryPickupAnyHand(players[i], cue), Is.True);
                em.EventBus.RaiseLocalEvent(table, new ActivateInWorldEvent(players[i], table, true));
            }

            var (a, b, c) = (players[0], players[1], players[2]);
            void Send(EntityUid actor, BoundUserInterfaceMessage message)
            {
                message.Actor = actor;
                ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, message);
            }

            Send(a, new BilliardsNewGameMessage(BilliardsMode.Killer));
            Send(b, new BilliardsJoinMessage());
            Send(c, new BilliardsJoinMessage());
            Assert.That(comp.Players, Has.Count.EqualTo(3));

            // A is out of lives; then everyone walks away from the unfinished rack.
            comp.Players[0] = comp.Players[0] with { Score = 0 };
            Send(a, new BilliardsLeaveMessage());
            Send(b, new BilliardsLeaveMessage());
            Send(c, new BilliardsLeaveMessage());
            Assert.That(comp.Players, Is.Empty);
            Assert.That(comp.Finished, Is.False);

            Send(a, new BilliardsJoinMessage());
            Send(a, new BilliardsShootMessage(Vector2.UnitX, 1f));
            Assert.That(comp.ShotEnd, Is.Null, "A has no lives left and shot anyway.");

            Send(b, new BilliardsJoinMessage());
            Assert.That(comp.Players[comp.Turn].Entity, Is.EqualTo(em.GetNetEntity(b)), "The turn should pass to B, who is alive.");
            Send(b, new BilliardsShootMessage(Vector2.UnitX, 1f));
            Assert.That(comp.ShotEnd, Is.Not.Null, "B should be able to shoot.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JoltDuringAShotSpoilsItAndTheShooterGoesAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var ui = em.System<SharedUserInterfaceSystem>();
        EntityUid table = default;
        int shots = default;
        TimeSpan? shotStart = null;
        List<BilliardsBall> balls = default!;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = 0; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            table = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var hands = em.System<SharedHandsSystem>();
            var players = new List<EntityUid>();
            foreach (var x in new[] { 0.5f, -0.5f })
            {
                var player = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, x, 1.5f));
                var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(player).Coordinates);
                Assert.That(hands.TryPickupAnyHand(player, cue), Is.True);
                em.EventBus.RaiseLocalEvent(table, new ActivateInWorldEvent(player, table, true));
                players.Add(player);
            }

            ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsNewGameMessage(BilliardsMode.Casual) { Actor = players[0] });
            ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsJoinMessage { Actor = players[1] });
            ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsShootMessage(Vector2.UnitX, 1f) { Actor = players[0] });
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            Assert.That(comp.ShotEnd, Is.Not.Null, "Alice's break should be rolling.");
            var start = comp.ShotStart;
            var velocity = comp.ShotVelocity;
            shots = comp.Shots;
            var rack = new List<BilliardsBall>(comp.Balls);

            var jolt = new Content.Server._WG.Billiards.WGGridJoltEvent(map.Grid.Owner, new Vector2(0f, 4f));
            em.EventBus.RaiseEvent(EventSource.Local, ref jolt);
            Assert.That(comp.ShotStart, Is.EqualTo(start), "The jolt should join the rolling shot, not restart it.");
            Assert.That(comp.ShotVelocity, Is.EqualTo(velocity), "The shot's own strike should stand.");
            Assert.That(comp.Jolts, Has.Count.EqualTo(1));
            Assert.That(comp.Jolts[0].At, Is.GreaterThan(0f));

            // A second blow in the same moment lands as one with the first.
            var again = new Content.Server._WG.Billiards.WGGridJoltEvent(map.Grid.Owner, new Vector2(4f, 0f));
            em.EventBus.RaiseEvent(EventSource.Local, ref again);
            Assert.That(comp.Jolts, Has.Count.EqualTo(1));
            shotStart = start;
            balls = rack;
        });

        // Later impacts while the balls still roll each join the shot, and past the cap are ridden out; none settles
        // the shot early.
        for (var i = 0; i < 20; i++)
        {
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                var comp = em.GetComponent<WGBilliardsTableComponent>(table);
                Assert.That(comp.ShotEnd, Is.Not.Null, "The balls stopped while still being jolted.");
                var jolt = new Content.Server._WG.Billiards.WGGridJoltEvent(map.Grid.Owner, new Vector2(i % 2 == 0 ? 3f : -3f, 0f));
                em.EventBus.RaiseEvent(EventSource.Local, ref jolt);
                Assert.That(comp.ShotStart, Is.EqualTo(shotStart), "An impact restarted the shot.");
                Assert.That(comp.Balls, Is.EqualTo(balls), "An impact settled the balls before landing.");
                Assert.That(comp.Jolts, Has.Count.LessThanOrEqualTo(16));
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGBilliardsTableComponent>(table).Jolts, Has.Count.EqualTo(16));
        });

        await pair.RunSeconds(BilliardsSimulation.MaxSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            Assert.That(comp.ShotEnd, Is.Null, "The spoiled shot should have settled.");
            Assert.That(comp.Jolts, Is.Empty);
            Assert.That(comp.Shots, Is.GreaterThan(shots));
            Assert.That(comp.Turn, Is.EqualTo(0), "A spoiled shot passed Alice's turn.");
            Assert.That(comp.AwaitingBreak, Is.True, "A spoiled break should be taken again.");
            Assert.That(comp.Players.All(player => player.Score == 0), Is.True, "A spoiled shot scored.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GridJoltRollsTheBallsWithoutTakingATurn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        var ui = em.System<SharedUserInterfaceSystem>();

        EntityUid table = default;
        EntityUid alice = default;
        List<BilliardsBall> before = default!;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = 0; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            table = em.SpawnAttachedTo("WGBilliardsTable", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            alice = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 0.5f, 1.5f));
            var bob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, -0.5f, 1.5f));
            var hands = em.System<SharedHandsSystem>();
            foreach (var player in new[] { alice, bob })
            {
                var cue = em.SpawnAttachedTo("WGBilliardsCue", em.GetComponent<TransformComponent>(player).Coordinates);
                Assert.That(hands.TryPickupAnyHand(player, cue), Is.True);
                em.EventBus.RaiseLocalEvent(table, new ActivateInWorldEvent(player, table, true));
            }

            // A real game for two: Alice starts it, so she is seated first and the rack waits for her break.
            ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsNewGameMessage(BilliardsMode.Casual) { Actor = alice });
            ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsJoinMessage { Actor = bob });
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            Assert.That(comp.Mode, Is.EqualTo(BilliardsMode.Casual));
            Assert.That(comp.Players, Has.Count.EqualTo(2));
            Assert.That(comp.AwaitingBreak, Is.True);

            // The one ball just short of the far side pocket, square in the jolt's path.
            comp.Balls[1] = new BilliardsBall(new Vector2(BilliardsSimulation.Length / 2f, BilliardsSimulation.Width - 0.1f), false);
            before = new List<BilliardsBall>(comp.Balls);

            var tooSoft = new Content.Server._WG.Billiards.WGGridJoltEvent(map.Grid.Owner, new Vector2(0.05f, 0f));
            em.EventBus.RaiseEvent(EventSource.Local, ref tooSoft);
            Assert.That(comp.ShotEnd, Is.Null, "A gentle bump leaves the balls be.");

            var jolt = new Content.Server._WG.Billiards.WGGridJoltEvent(map.Grid.Owner, new Vector2(0f, 4f));
            em.EventBus.RaiseEvent(EventSource.Local, ref jolt);
            Assert.That(comp.ShotEnd, Is.Not.Null, "The balls should be rolling.");
            Assert.That(comp.Jolts, Is.Not.Empty);
            Assert.That(comp.Turn, Is.EqualTo(0));
        });

        await pair.RunSeconds(BilliardsSimulation.MaxSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            Assert.That(comp.ShotEnd, Is.Null, "The jolt should have settled.");
            Assert.That(comp.Jolts, Is.Empty);
            Assert.That(comp.AwaitingBreak, Is.True, "A jolt used up Alice's break.");
            Assert.That(comp.Balls[1].Pocketed, Is.True, "The jolt should have dropped the one ball.");
            Assert.That(comp.Turn, Is.EqualTo(0), "A jolt passed Alice's turn.");
            Assert.That(comp.Players[0].Score, Is.Zero, "A jolt scored for Alice.");
            Assert.That(comp.Players[1].Score, Is.Zero, "A jolt scored for Bob.");

            var moved = 0;
            for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
            {
                if (comp.Balls[ball] != before[ball])
                    moved++;
            }

            Assert.That(moved, Is.GreaterThan(1), "The jolt should move the balls.");

            if (comp.BallInHand)
            {
                var spot = BilliardsSimulation.FreeSpot(comp.Balls, BilliardsSimulation.HeadSpot);
                ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsPlaceCueMessage(spot) { Actor = alice });
            }

            ui.RaiseUiMessage(table, WGBilliardsUiKey.Key, new BilliardsShootMessage(Vector2.UnitX, 1f) { Actor = alice });
            Assert.That(comp.ShotEnd, Is.Not.Null, "Alice's break should be rolling.");
        });

        await pair.RunSeconds(BilliardsSimulation.MaxSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGBilliardsTableComponent>(table);
            Assert.That(comp.ShotEnd, Is.Null);
            Assert.That(comp.AwaitingBreak, Is.False, "Alice's shot after the jolt should count as the break.");
        });

        await pair.CleanReturnAsync();
    }
}
