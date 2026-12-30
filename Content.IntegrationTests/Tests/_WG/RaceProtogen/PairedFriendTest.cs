#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceProtogen.Pair;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Emp;
using Content.Server.Mind;
using Content.Shared._WG.DownedFriend;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>A pairing needs a yes, tells rough steps, points only at a friend who is down, and ends when either wants.</summary>
[TestFixture]
[TestOf(typeof(WGPairedFriendSystem))]
public sealed class PairedFriendTest : WolfmedGameTest
{
    private const string Ask = "WGPairAsk";

    public override PoolSettings PoolSettings => new() { Dirty = true };

    [Test]
    public async Task FeelsAFriendWhoSaidYes()
    {
        var map = await CreateTestMap();
        Entity<WGPairedFriendComponent> pair = default;
        EntityUid friend = default, other = default;

        await Server.WaitPost(() =>
        {
            pair = Protogen(map);
            friend = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.6f, 0f)));
            other = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0f, 0.6f)));
        });
        await Play(pair, friend, other);

        await Server.WaitAssertion(() =>
        {
            var pairs = SEntMan.System<WGPairedFriendSystem>();
            Assert.That(pairs.TryAsk(pair, friend), Is.True);
            Assert.That(pairs.IsPaired(pair), Is.False, "paired without a yes.");
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(friend, Ask), Is.True);
            Assert.That(pairs.IsPaired(pair), Is.True);
            Assert.That(pair.Comp!.State, Is.EqualTo(WGFriendState.Well));
            Assert.That(pairs.TryAsk(pair, other), Is.False, "asked a second friend.");
            Assert.That(Sense(pair).Friends, Is.Empty, "knows the way to a friend who is well.");
            SEntMan.System<WolfmedConsciousnessSystem>().SetExternalPressure(friend, "protogen-test", 0.71f);
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pair.Comp!.State, Is.EqualTo(WGFriendState.Down));
            Assert.That(Sense(pair).Felt, Is.EqualTo(friend), "no way to a friend who is down.");
            Assert.That(SEntMan.HasComponent<SlowedDownComponent>(pair), Is.True, "no shock.");
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(pair).Effect, Is.EqualTo(WGVisorEffect.Glitch));
        });

        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SlowedDownComponent>(pair), Is.False, "the shock never ends.");
            var where = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(friend);
            SEntMan.System<EmpSystem>().EmpPulse(where, 0.2f, 100f, TimeSpan.FromSeconds(1));
            Assert.That(pair.Comp!.State, Is.EqualTo(WGFriendState.Lost), "an EMP didn't break the link.");
            Assert.That(Sense(pair).Friends, Is.Empty);

            var pairs = SEntMan.System<WGPairedFriendSystem>();
            pairs.End(pair);
            Assert.That(pair.Comp!.Pairing, Is.Null);
            Assert.That(SEntMan.HasComponent<WGPairedToComponent>(friend), Is.False);
            Assert.That(pairs.TryAsk(pair, other), Is.False, "no wait before another friend.");
        });
    }

    /// <summary>The agreement is the player's, so it ends when they leave the body.</summary>
    [Test]
    public async Task EndsWithThePlayer()
    {
        var map = await CreateTestMap();
        Entity<WGPairedFriendComponent> pair = default;
        EntityUid friend = default;

        await Server.WaitPost(() =>
        {
            pair = Protogen(map);
            friend = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.6f, 0f)));
        });
        await Play(pair, friend);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGPairedFriendSystem>().TryAsk(pair, friend), Is.True);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(friend, Ask), Is.True);
            var minds = SEntMan.System<MindSystem>();
            Assert.That(minds.TryGetMind(friend, out var mind, out _), Is.True);
            minds.TransferTo(mind, null, createGhost: false);
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(pair.Comp!.Pairing, Is.Null));
    }

    private Entity<WGPairedFriendComponent> Protogen(TestMapData map)
    {
        var uid = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
        return (uid, SEntMan.GetComponent<WGPairedFriendComponent>(uid));
    }

    private WGDownedFriendSenseComponent Sense(EntityUid uid)
    {
        return SEntMan.GetComponent<WGDownedFriendSenseComponent>(uid);
    }

    private async Task Play(params EntityUid[] bodies)
    {
        var sessions = await Server.AddDummySessions(bodies.Length);
        await Server.WaitPost(() =>
        {
            var minds = SEntMan.System<MindSystem>();
            for (var i = 0; i < bodies.Length; i++)
            {
                var mind = minds.CreateMind(sessions[i].UserId);
                minds.TransferTo(mind, bodies[i], mind: mind.Comp);
            }
        });
        await Pair.RunTicksSync(5);
    }
}
