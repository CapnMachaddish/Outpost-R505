#nullable enable
using System.Numerics;
using Content.Server._WG.DownedFriend;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceCanine.CollarDrag;
using Content.Server._WG.RaceCanine.Pack;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Mind;
using Content.Server.Speech.Components;
using Content.Shared._WG.DownedFriend;
using Content.Shared._WG.RaceCanine.CollarDrag;
using Content.Shared._WG.RaceCanine.Mouth;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceCanine;

/// <summary>A Canine drags a downed packmate with its hands free, can't fight meanwhile, and lets go when they get up.</summary>
[TestFixture]
[TestOf(typeof(WGCollarDragSystem))]
public sealed class CollarDragTest
{
    private const string Ask = "WGPackAsk";

    [Test]
    public async Task DragsOnlyADownedPackmate()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FarHowlTest.Airy(pair);
        var drag = server.System<WGCollarDragSystem>();
        var pack = server.System<WGPackSystem>();
        var downed = server.System<WGDownedFriendSystem>();
        var consciousness = server.System<WolfmedConsciousnessSystem>();

        EntityUid dog = default, mate = default, stranger = default;
        await server.WaitPost(() =>
        {
            dog = entMan.SpawnAttachedTo("WGMobCanine", map.GridCoords);
            mate = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.6f, 0f)));
            stranger = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0f, 0.6f)));
            foreach (var uid in new[] { dog, mate, stranger })
            {
                server.System<SharedGodmodeSystem>().EnableGodmode(uid);
            }
        });
        await CanineTestPlayers.Play(pair, mate, stranger);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(pack.TryAsk((dog, entMan.GetComponent<WGPackComponent>(dog)), mate), Is.True);
            Assert.That(pack.IsMember(dog, mate), Is.False, "joined without a yes");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(mate, Ask), Is.True);
            Assert.That(pack.IsMember(dog, mate), Is.True);
            Assert.That(drag.TryDrag(dog, mate), Is.False, "dragged someone on their feet");

            consciousness.SetExternalPressure(mate, "canine-test", 0.71f);
            consciousness.SetExternalPressure(stranger, "canine-test", 0.71f);
            Assert.That(downed.IsDowned(mate), Is.True, "the test could not put the packmate down");
            Assert.That(drag.TryDrag(dog, stranger), Is.False, "dragged someone who never agreed");
            Assert.That(drag.TryDrag(dog, mate), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            var blocker = server.System<ActionBlockerSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<PullerComponent>(dog).Pulling, Is.EqualTo(mate));
                Assert.That(entMan.GetComponent<HandsComponent>(dog).CountFreeHands(), Is.EqualTo(2), "the drag took a hand");
                Assert.That(blocker.CanAttack(dog, stranger), Is.False, "fought while dragging");
                Assert.That(blocker.CanInteract(dog, stranger), Is.False, "used its hands while dragging");
                Assert.That(entMan.HasComponent<MumbleAccentComponent>(dog), Is.True);
                Assert.That(entMan.GetComponent<WGDownedFriendSenseComponent>(dog).Felt, Is.EqualTo(mate), "did not feel a packmate go down");
            });

            var mask = entMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(server.System<InventorySystem>().TryEquip(dog, mask, "mask", silent: true), Is.False, "put a mask on over the collar");
            consciousness.SetExternalPressure(mate, "canine-test", 0f);
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(downed.IsDowned(mate), Is.False, "the packmate never got up");
                Assert.That(entMan.HasComponent<WGCollarDragComponent>(dog), Is.False, "still dragging someone who is up");
                Assert.That(entMan.HasComponent<WGMouthFullComponent>(dog), Is.False);
                Assert.That(entMan.HasComponent<MumbleAccentComponent>(dog), Is.False);
                Assert.That(entMan.GetComponent<PullerComponent>(dog).Pulling, Is.Null);
                Assert.That(entMan.GetComponent<PullerComponent>(dog).NeedsHands, Is.True, "a later pull would take no hand");
                Assert.That(entMan.GetComponent<WGDownedFriendSenseComponent>(dog).Felt, Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThreePlayersAtMostEachInTheirOwnBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FarHowlTest.Airy(pair);
        var pack = server.System<WGPackSystem>();
        var ask = server.System<WGPlayerAskSystem>();

        EntityUid dog = default;
        var mates = new EntityUid[4];
        await server.WaitPost(() =>
        {
            dog = entMan.SpawnAttachedTo("WGMobCanine", map.GridCoords);
            for (var i = 0; i < mates.Length; i++)
            {
                mates[i] = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            }
        });
        var users = await CanineTestPlayers.Play(pair, mates);

        await server.WaitAssertion(() =>
        {
            var ent = (dog, entMan.GetComponent<WGPackComponent>(dog));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(pack.TryAsk(ent, mates[i]) && ask.TryAccept(mates[i], Ask), Is.True);
            }

            Assert.That(pack.TryAsk(ent, mates[3]), Is.False, "a fourth was asked in");

            pack.Remove(ent, users[0]);
            Assert.That(pack.IsMember(dog, mates[0]), Is.False);
            Assert.That(pack.TryAsk(ent, mates[3]), Is.True, "nobody fits in after one left");

            // Someone else's body is nobody's friend.
            var minds = server.System<MindSystem>();
            Assert.That(minds.TryGetMind(mates[1], out var mind, out _), Is.True);
            minds.TransferTo(mind, null, createGhost: false);
            Assert.That(pack.IsMember(dog, mates[1]), Is.False, "the body stayed in the pack without its player");
            Assert.That(pack.IsMember(dog, mates[2]), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
