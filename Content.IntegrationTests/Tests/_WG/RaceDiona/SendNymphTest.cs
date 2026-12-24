#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Mind;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Damage;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.SSDIndicator;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A player looks through a nymph and always gets back, and no nymph is ever in two places.</summary>
[TestFixture]
[TestOf(typeof(WGSentNymphSystem))]
public sealed class SendNymphTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaSender
  components:
  - type: WGNymphSender
    sendTime: 1
    hurtWait: 0
";

    [Test]
    public async Task HitsAndActionsBringItBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var sent = entMan.System<WGSentNymphSystem>();
        var (diona, mind, nymph) = await Send(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(Visiting(entMan, mind), Is.EqualTo(nymph));
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(diona.Owner), "left its body for good");
            Assert.That(entMan.GetComponent<SSDIndicatorComponent>(diona).IsSSD, Is.False, "looks like its player left");

            var eat = new IngestionAttemptEvent();
            entMan.EventBus.RaiseLocalEvent(diona, eat);
            Assert.That(eat.Cancelled, Is.True, "ate without a stomach");
            Assert.That(sent.TrySend(diona, WGNymphPart.Lungs), Is.False, "sent out a second");

            var pen = entMan.SpawnAttachedTo("Pen", entMan.GetComponent<TransformComponent>(nymph).Coordinates);
            var holder = (nymph, entMan.GetComponent<WGSentNymphComponent>(nymph));
            Assert.That(sent.TryCarry(holder, pen), Is.True);
            var locker = entMan.SpawnAttachedTo("LockerSteel", entMan.GetComponent<TransformComponent>(nymph).Coordinates);
            Assert.That(sent.TryCarry(holder, locker), Is.False);
            entMan.DeleteEntity(locker);

            entMan.EventBus.RaiseLocalEvent(nymph, new WGOpenEyesActionEvent());
            Assert.That(Visiting(entMan, mind), Is.Null);
            Assert.That(entMan.Deleted(nymph), Is.False, "the nymph didn't wait");
            Assert.That(sent.TryLook(diona), Is.True);

            Hurt(entMan, diona, 5);
            Assert.That(Visiting(entMan, mind), Is.Null, "a hit left it away");

            // What carrying does: the body hangs on whoever lifted it.
            Assert.That(sent.TryLook(diona), Is.True);
            var transform = entMan.System<SharedTransformSystem>();
            var place = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            var carrier = entMan.SpawnAttachedTo("MobHuman", place);
            transform.SetParent(diona, carrier);
            Assert.That(Visiting(entMan, mind), Is.Null, "carried off while its player was away");
            Assert.That(sent.TryLook(diona), Is.False, "looked away on someone's shoulder");
            transform.SetCoordinates(diona, place);

            Assert.That(sent.TryLook(diona), Is.True);
            var tank = DionaTestKit.HangTank(entMan, nymph);
            Assert.That(sent.TryTakeBack(diona), Is.True);
            Assert.That(entMan.Deleted(tank), Is.False, "took a gas tank in with it");
            Assert.That(Visiting(entMan, mind), Is.Null);
            Assert.That(entMan.Deleted(nymph), Is.True);
            Assert.That(entMan.Deleted(pen), Is.False, "ate the pen");
            Assert.That(diona.Comp!.Out, Is.Null);
            entMan.DeleteEntity(mind);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LosingItStunsAndLeavesAGap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, mind, nymph) = await Send(pair);
        EntityUid tank = default;

        await server.WaitPost(() =>
        {
            tank = DionaTestKit.HangTank(entMan, nymph);
            Hurt(entMan, nymph, 40);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.True);
            Assert.That(Visiting(entMan, mind), Is.Null);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(diona.Owner));
            Assert.That(entMan.HasComponent<StunnedComponent>(diona), Is.True);
            Assert.That(diona.Comp!.Regrowing.Keys, Is.EquivalentTo(new[] { WGNymphPart.Stomach }));
            Assert.That(entMan.System<WGSentNymphSystem>().TrySend(diona, WGNymphPart.Stomach), Is.False);
            Assert.That(entMan.Deleted(tank), Is.False, "what hung on it died with it");
            entMan.DeleteEntity(mind);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The body comes apart while one is out, or while a lost one grows back: three nymphs in all, so that its player can always be whole again.
    /// The one that was out is among them.
    /// </summary>
    [Test]
    public async Task ThreeNymphsWhateverHappened([Values] bool lost)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, mind, nymph) = await Send(pair);
        if (lost)
        {
            await server.WaitPost(() => Hurt(entMan, nymph, 40));
            await pair.RunTicksSync(5);
        }

        await server.WaitPost(() =>
        {
            entMan.System<MobStateSystem>().ChangeMobState(diona, MobState.Dead);
            entMan.System<BodySystem>().GibBody(diona, gibOrgans: true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var family = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<WGGestaltNymphComponent>();
            while (query.MoveNext(out var uid, out var gestalt))
            {
                Assert.That(gestalt.Body, Is.EqualTo(diona.Owner));
                family.Add(uid);
            }

            Assert.That(family, Has.Count.EqualTo(3));
            Assert.That(family.Contains(nymph), Is.EqualTo(!lost));
            var head = entMan.GetComponent<MindComponent>(mind).OwnedEntity;
            Assert.That(head, Is.Not.EqualTo(nymph));
            Assert.That(family.Any(uid => uid == head), Is.True, "the player isn't in the head");
            Assert.That(Visiting(entMan, mind), Is.Null);
            entMan.DeleteEntity(mind);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A stomach that was cut out is a nymph already, and doesn't climb down as another.</summary>
    [Test]
    public async Task NoOrganNoNymph()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var body = entMan.SpawnAttachedTo("WGTestDionaSender", DionaTestKit.At(map.Grid, 2, 2));
            DionaTestKit.Protect(entMan, body);
            var diona = (body, entMan.GetComponent<WGNymphSenderComponent>(body));
            var bodies = entMan.System<BodySystem>();
            var stomachs = bodies.GetBodyOrgans(body).Where(organ => entMan.HasComponent<StomachComponent>(organ.Id)).ToList();
            Assert.That(stomachs, Has.Count.EqualTo(1));
            Assert.That(bodies.RemoveOrgan(stomachs[0].Id), Is.True);

            var sent = entMan.System<WGSentNymphSystem>();
            Assert.That(sent.TrySend(diona, WGNymphPart.Stomach), Is.False, "made a second stomach");
            Assert.That(sent.TrySend(diona, WGNymphPart.Lungs), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    private static EntityUid? Visiting(IEntityManager entMan, EntityUid mind)
    {
        return entMan.GetComponent<MindComponent>(mind).VisitingEntity;
    }

    private static void Hurt(IEntityManager entMan, EntityUid uid, int amount)
    {
        var hurt = new DamageSpecifier();
        hurt.DamageDict["Blunt"] = amount;
        entMan.System<DamageableSystem>().TryChangeDamage(uid, hurt, ignoreResistances: true);
    }

    /// <summary>A Diona with a player in it has let its stomach go, and looks through it.</summary>
    private static async Task<(Entity<WGNymphSenderComponent> Diona, EntityUid Mind, EntityUid Nymph)> Send(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        Entity<WGNymphSenderComponent> diona = default;
        EntityUid mind = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var body = entMan.SpawnAttachedTo("WGTestDionaSender", DionaTestKit.At(map.Grid, 2, 2));
            DionaTestKit.Protect(entMan, body);
            diona = (body, entMan.GetComponent<WGNymphSenderComponent>(body));

            var minds = entMan.System<MindSystem>();
            mind = minds.CreateMind(server.PlayerMan.Sessions.First().UserId, "Tester");
            minds.TransferTo(mind, body);
            Assert.That(entMan.System<WGSentNymphSystem>().TrySend(diona, WGNymphPart.Stomach), Is.True);
        });
        await pair.RunSeconds(1.5f);

        EntityUid nymph = default;
        await server.WaitAssertion(() =>
        {
            nymph = diona.Comp!.Out ?? EntityUid.Invalid;
            Assert.That(entMan.HasComponent<WGSentNymphComponent>(nymph), Is.True, "no nymph climbed down");
            DionaTestKit.Protect(entMan, nymph);
        });
        return (diona, mind, nymph);
    }
}
