#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceSkrell.Dream;
using Content.Server.Ghost;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Ghost;
using Content.Shared.Light.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.SSDIndicator;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>Sleepers walk a shared garden, whatever touches a body takes its player back, and nobody is left behind.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellDreamSystem))]
public sealed class SharedDreamTest
{
    [Test]
    public async Task GuestsComeLeaveAGiftAndGoBackWhenTheirBodyIsHurt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var dreams = entMan.System<WGSkrellDreamSystem>();
        var sleep = entMan.System<SleepingSystem>();
        var guest = await server.AddDummySession("guest");

        EntityUid skrell = default, human = default, awake = default;
        WGSkrellDreamHostComponent host = default!;
        await server.WaitAssertion(() =>
        {
            skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            human = Player(entMan, map, guest, "MobHuman", 3);
            awake = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 4, 2);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            host = entMan.GetComponent<WGSkrellDreamHostComponent>(skrell);

            Assert.That(sleep.TrySleeping(human), Is.True);
            Assert.That(dreams.TryOpen((skrell, host)), Is.True);
            Assert.That(entMan.HasComponent<SleepingComponent>(skrell), Is.True);
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(540f).Within(1f));
            Assert.That(entMan.HasComponent<WGSkrellDreamSelfComponent>(pair.Player!.AttachedEntity), Is.True, "the Skrell isn't in its dream");
            Assert.That(entMan.GetComponent<SSDIndicatorComponent>(skrell).IsSSD, Is.False, "the body looks like a player who left");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellDreamInvitedComponent>(awake), Is.False, "someone awake was asked");
            var invite = entMan.GetComponent<WGSkrellDreamInvitedComponent>(human);
            Assert.That(dreams.TryJoin((human, invite)), Is.True);
            var self = guest.AttachedEntity!.Value;
            Assert.That(entMan.HasComponent<WGSkrellDreamSelfComponent>(self), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(self).MapUid, Is.EqualTo(host.Map));
            Assert.That(entMan.HasComponent<DamageableComponent>(self), Is.False, "someone can be hurt in a dream");
            Assert.That(host.Garden, Has.Count.EqualTo(1), "the guest left nothing");

            // Anything that hurts the body takes the player back to it at once.
            // The limbs are protected apart from the body, and a blow lands on a limb.
            entMan.System<SharedGodmodeSystem>().DisableGodmode(human);
            entMan.System<DamageableSystem>().TryChangeDamage(human, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, true);
            Assert.That(guest.AttachedEntity, Is.EqualTo(human), "the player learns nothing of the blow");
            Assert.That(entMan.HasComponent<WGSkrellDreamerComponent>(human), Is.False);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var garden = host.Map;
            Assert.That(sleep.TryWaking(skrell, force: true), Is.True);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(skrell));
            Assert.That(host.Map, Is.Null);
            Assert.That(host.Garden, Has.Count.EqualTo(1), "the garden forgot the gift");
            Assert.That(entMan.IsQueuedForDeletion(garden!.Value), Is.True, "the garden stays");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The garden has no lamps, so its map's light has to reach the ground, with no roof to shade it.</summary>
    [Test]
    public async Task TheGardenIsLitByItsMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid garden = default, ground = default;
        await server.WaitAssertion(() =>
        {
            var skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            var host = entMan.GetComponent<WGSkrellDreamHostComponent>(skrell);
            Assert.That(entMan.System<WGSkrellDreamSystem>().TryOpen((skrell, host)), Is.True, "the dream doesn't open");
            garden = host.Map!.Value;
            ground = host.Ground!.Value;

            Assert.That(entMan.GetComponent<MapLightComponent>(garden).AmbientLightColor, Is.EqualTo(Color.White), "the garden's map is dark");
            Assert.That(entMan.HasComponent<ImplicitRoofComponent>(ground), Is.False, "a roof shades the garden");
            Assert.That(entMan.HasComponent<RoofComponent>(ground), Is.False, "a roof shades the garden");
        });

        // The client draws the shade, so it must not have the roof either.
        var client = pair.Client;
        for (var tick = 0; tick < 300 && !client.EntMan.TryGetEntity(entMan.GetNetEntity(ground), out _); tick++)
        {
            await pair.RunTicksSync(1);
        }

        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.TryGetEntity(entMan.GetNetEntity(ground), out var seen), Is.True, "the dreamer's client never gets the garden");
            Assert.That(client.EntMan.HasComponent<ImplicitRoofComponent>(seen), Is.False, "the client shades the garden");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyIsLeftInADreamWhoseBodiesAreGone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var dreams = entMan.System<WGSkrellDreamSystem>();
        var sleep = entMan.System<SleepingSystem>();
        var first = await server.AddDummySession("first");
        var second = await server.AddDummySession("second");

        EntityUid skrell = default, one = default, two = default;
        EntityUid? garden = null;
        await server.WaitAssertion(() =>
        {
            skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            one = Player(entMan, map, first, "MobHuman", 2);
            two = Player(entMan, map, second, "MobHuman", 3);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            Assert.That(sleep.TrySleeping(one), Is.True);
            Assert.That(sleep.TrySleeping(two), Is.True);
            Assert.That(dreams.TryOpen((skrell, entMan.GetComponent<WGSkrellDreamHostComponent>(skrell))), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            foreach (var guest in new[] { one, two })
            {
                Assert.That(dreams.TryJoin((guest, entMan.GetComponent<WGSkrellDreamInvitedComponent>(guest))), Is.True);
            }

            garden = entMan.GetComponent<WGSkrellDreamHostComponent>(skrell).Map;
            Assert.That(garden, Is.Not.Null);
            entMan.DeleteEntity(one);
            Assert.That(entMan.HasComponent<WGSkrellDreamSelfComponent>(first.AttachedEntity), Is.False, "a player whose body is gone stays in the figure");

            entMan.DeleteEntity(skrell);
            Assert.That(second.AttachedEntity, Is.EqualTo(two), "a guest stays when the dreamer is gone");
            Assert.That(entMan.HasComponent<WGSkrellDreamerComponent>(two), Is.False);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGSkrellDreamSelfComponent>(), Is.Zero, "a figure is left");
            Assert.That(entMan.EntityExists(garden), Is.False, "the garden outlives the Skrell");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>One Skrell and two guests in a dream, for what can happen to them there.</summary>
    [Test]
    public async Task GhostingAndTakeoversEndTheDreamAndLeaveNobodyBehind()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var ghosts = entMan.System<GhostSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var asker = await server.AddDummySession("asker");
        var evicted = await server.AddDummySession("evicted");
        var admin = await server.AddDummySession("admin");

        var (_, one, two) = await Dream(pair, map, asker, evicted);
        await server.WaitAssertion(() =>
        {
            // Asking to ghost only wakes them.
            Assert.That(ghosts.OnGhostAttempt(asker.ContentData()!.Mind!.Value, true, viaCommand: true), Is.False);
            Assert.That(asker.AttachedEntity, Is.EqualTo(one));
            Assert.That(entMan.HasComponent<SleepingComponent>(one), Is.False);

            // An admin who takes over a dreaming body gets it, and its player becomes a ghost where the body lies.
            var desk = Player(entMan, map, admin, "MobHuman", 6);
            minds.TransferTo(admin.ContentData()!.Mind!.Value, two, ghostCheckOverride: true);
            Assert.That(admin.AttachedEntity, Is.EqualTo(two), "the body can't be taken over");
            Assert.That(entMan.HasComponent<WGSkrellDreamerComponent>(two), Is.False);
            Assert.That(entMan.HasComponent<GhostComponent>(evicted.AttachedEntity), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(evicted.AttachedEntity!.Value).MapUid, Is.EqualTo(map.MapUid), "the ghost is in the dream");
            entMan.DeleteEntity(desk);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ALostConnectionAndACarriedBodyEndTheDream()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var gone = await server.AddDummySession("gone");
        var carried = await server.AddDummySession("carried");

        var (skrell, one, two) = await Dream(pair, map, gone, carried);
        EntityUid mind = default;
        await server.WaitPost(() => mind = gone.ContentData()!.Mind!.Value);
        await server.RemoveDummySession(gone);
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellDreamerComponent>(one), Is.False);
            Assert.That(entMan.GetComponent<MindComponent>(mind).VisitingEntity, Is.Null, "they come back into a dream that is gone");
            Assert.That(entMan.HasComponent<ActorComponent>(one), Is.False);
            Assert.That(entMan.GetComponent<SSDIndicatorComponent>(one).IsSSD, Is.True);

            // Whoever is lifted wakes, and so does the Skrell itself.
            var carrier = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 5, 1);
            entMan.System<SharedTransformSystem>().SetCoordinates(two, new EntityCoordinates(carrier, default));
            Assert.That(carried.AttachedEntity, Is.EqualTo(two), "they are carried off in their sleep");
            entMan.System<SharedTransformSystem>().SetCoordinates(skrell, new EntityCoordinates(carrier, default));
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(skrell));
            Assert.That(entMan.GetComponent<WGSkrellDreamHostComponent>(skrell).Map, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WhoeverIsHeldOrDruggedAsleepCantStepIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var dreams = entMan.System<WGSkrellDreamSystem>();
        var free = await server.AddDummySession("free");
        var prisoner = await server.AddDummySession("prisoner");

        EntityUid skrell = default, one = default, two = default;
        await server.WaitAssertion(() =>
        {
            skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            one = Player(entMan, map, free, "MobHuman", 2);
            two = Player(entMan, map, prisoner, "MobHuman", 3);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            var sleep = entMan.System<SleepingSystem>();
            Assert.That(sleep.TrySleeping(one), Is.True);
            Assert.That(sleep.TrySleeping(two), Is.True);
            SkrellTestKit.Cuff(entMan, map, two);
            Assert.That(dreams.TryOpen((skrell, entMan.GetComponent<WGSkrellDreamHostComponent>(skrell))), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellDreamInvitedComponent>(two), Is.False, "a prisoner was asked");
            var invite = entMan.GetComponent<WGSkrellDreamInvitedComponent>(one);
            entMan.AddComponent<ForcedSleepingComponent>(one);
            Assert.That(dreams.TryJoin((one, invite)), Is.False, "someone under a drug stepped in");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Puts the pair's player to sleep as a Skrell at 1 and these two as humans beside it, all in one dream.</summary>
    private static async Task<(EntityUid Skrell, EntityUid One, EntityUid Two)> Dream(TestPair pair, TestMapData map, ICommonSession first, ICommonSession second)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var dreams = entMan.System<WGSkrellDreamSystem>();
        EntityUid skrell = default, one = default, two = default;
        await server.WaitAssertion(() =>
        {
            skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            one = Player(entMan, map, first, "MobHuman", 2);
            two = Player(entMan, map, second, "MobHuman", 3);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            var sleep = entMan.System<SleepingSystem>();
            Assert.That(sleep.TrySleeping(one), Is.True);
            Assert.That(sleep.TrySleeping(two), Is.True);
            Assert.That(dreams.TryOpen((skrell, entMan.GetComponent<WGSkrellDreamHostComponent>(skrell))), Is.True);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            foreach (var guest in new[] { one, two })
            {
                Assert.That(dreams.TryJoin((guest, entMan.GetComponent<WGSkrellDreamInvitedComponent>(guest))), Is.True);
            }
        });
        return (skrell, one, two);
    }

    private static EntityUid Player(IEntityManager entMan, TestMapData map, ICommonSession session, string prototype, int x)
    {
        var minds = entMan.System<SharedMindSystem>();
        minds.WipeMind(session.ContentData()?.Mind);
        var body = SkrellTestKit.PlaceSafe(entMan, map, prototype, x, 1);
        minds.TransferTo(minds.CreateMind(session.UserId).Owner, body);
        Assert.That(session.AttachedEntity, Is.EqualTo(body));
        return body;
    }
}
