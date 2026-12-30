#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceArachnid.Dragline;
using Content.Server._WG.Tether;
using Content.Server.Polymorph.Systems;
using Content.Shared._WG.Tether;
using Content.Shared.Bed.Sleep;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceArachnid;

/// <summary>A dragline holds its spinner within reach of the hull, brings home what is clipped to it, and never moves the hull.</summary>
[TestFixture]
[TestOf(typeof(WGDraglineSystem))]
public sealed class DraglineTest
{
    private const string Alert = "WGDraglineClip";

    /// <summary>A spinner beside the deck in open space, with a line fixed to the deck's first tile.</summary>
    private static async Task<(TestMapData Map, Entity<WGDraglineHolderComponent> Line)> OnALine(TestPair pair, bool played = false)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        EntityUid spider = default, silk = default;
        await server.WaitAssertion(() =>
        {
            spider = entMan.SpawnAttachedTo(ArachnidTestKit.Arachnid, new EntityCoordinates(map.MapUid, -0.8f, 0.5f));
            ArachnidTestKit.Protect(entMan, spider);
            if (played)
                server.PlayerMan.SetAttachedEntity(server.PlayerMan.GetSessionById(pair.Client.Session!.UserId), spider);

            var spinner = (spider, entMan.GetComponent<WGDraglineComponent>(spider));
            Assert.That(server.System<WGDraglineSystem>().TryFix(spinner, map.Grid, Vector2i.Zero), Is.False, "fixed without silk");
            silk = ArachnidTestKit.GiveSilk(entMan, spider, 8);
            Assert.That(server.System<WGDraglineSystem>().TryFix(spinner, map.Grid, Vector2i.Zero), Is.True);
        });
        await pair.RunSeconds(5);

        Entity<WGDraglineHolderComponent> line = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGDraglineHolderComponent>(spider, out var holder), Is.True, "no line");
            Assert.That(ArachnidTestKit.Left(entMan, silk), Is.Zero);
            line = (spider, holder!);
        });
        return (map, line);
    }

    [Test]
    public async Task HoldsAndReelsIn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, line) = await OnALine(pair);
        var system = server.System<WGDraglineSystem>();
        var physics = server.System<SharedPhysicsSystem>();

        await server.WaitPost(() =>
        {
            Put(entMan, line, map, -13f, 0.5f);
            physics.SetLinearVelocity(line, new Vector2(-3f, 0f));
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGDraglineHolderComponent>(line.Owner), Is.True, "a slow drift parted it");
            Assert.That(Distance(entMan, line, line.Comp!.Anchor), Is.LessThan(16.5f), "it let them drift off");
            Assert.That(system.TryReel(line), Is.True);
        });
        await pair.RunSeconds(2);

        var fastest = 0f;
        await server.WaitPost(() => fastest = entMan.GetComponent<PhysicsComponent>(line.Owner).LinearVelocity.Length());
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            Assert.That(fastest, Is.InRange(0.5f, 2.5f), "reeled in at the wrong speed");
            Assert.That(Distance(entMan, line, line.Comp!.Anchor), Is.LessThan(3f), "not reeled home");
            Assert.That(line.Comp!.Reeling, Is.False, "still reeling at home");
            var hull = entMan.GetComponent<PhysicsComponent>(map.Grid.Owner);
            Assert.That(hull.LinearVelocity.Length(), Is.LessThan(0.01f), "the line pulled the hull");
            system.End(line, "wg-dragline-dropped");
            Assert.That(entMan.HasComponent<RopeAttachPointComponent>(line.Owner), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PartsCleanly([Values] Ending ending)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, line) = await OnALine(pair);
        var anchor = line.Comp!.Anchor;
        var rope = line.Comp!.Rope;

        await server.WaitPost(() =>
        {
            switch (ending)
            {
                case Ending.Cut:
                    server.System<RopeSystem>().BreakRope(rope);
                    break;
                case Ending.TooFar:
                    Put(entMan, line, map, -40f, 0.5f);
                    break;
                case Ending.OtherMap:
                    var other = server.System<SharedMapSystem>().CreateMap();
                    server.System<SharedTransformSystem>().SetCoordinates(line, new EntityCoordinates(other, Vector2.Zero));
                    break;
                case Ending.PutInside:
                    var crate = entMan.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(map.MapUid, -4f, 0.5f));
                    var containers = server.System<SharedContainerSystem>();
                    Assert.That(containers.Insert(line.Owner, containers.EnsureContainer<Container>(crate, "wg-test"), force: true), Is.True);
                    break;
                case Ending.Polymorphed:
                    Assert.That(server.System<PolymorphSystem>().PolymorphEntity(line.Owner, "Mouse"), Is.Not.Null);
                    break;
                case Ending.HullEndGone:
                    entMan.DeleteEntity(anchor);
                    break;
                case Ending.SpinnerGone:
                    entMan.DeleteEntity(line.Owner);
                    break;
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(rope), Is.True);
            Assert.That(entMan.Deleted(anchor), Is.True, "the hull end was left behind");
            Assert.That(entMan.HasComponent<WGDraglineHolderComponent>(line.Owner), Is.False);
            Assert.That(entMan.HasComponent<RopeAttachPointComponent>(line.Owner), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    public enum Ending
    {
        Cut,
        TooFar,
        OtherMap,
        PutInside,
        Polymorphed,
        HullEndGone,
        SpinnerGone,
    }

    [Test]
    public async Task PartsWhenItsPlayerLeaves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, line) = await OnALine(pair, played: true);
        var anchor = line.Comp!.Anchor;
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IClientNetManager>().ClientDisconnect("test"));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGDraglineHolderComponent>(line.Owner), Is.False);
            Assert.That(entMan.Deleted(anchor), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesACrateWithSomeoneInIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, line) = await OnALine(pair);
        var system = server.System<WGDraglineSystem>();
        var containers = server.System<SharedContainerSystem>();

        EntityUid crate = default, mouse = default, bag = default;
        await server.WaitAssertion(() =>
        {
            Put(entMan, line, map, -8f, 0.5f);
            crate = entMan.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(map.MapUid, -9f, 0.5f));
            bag = entMan.SpawnAttachedTo("ClothingBackpack", new EntityCoordinates(map.MapUid, -9f, 0.5f));
            mouse = ArachnidTestKit.Protect(entMan, entMan.SpawnAttachedTo("MobMouse", new EntityCoordinates(map.MapUid, -9f, 0.5f)));
            Assert.That(Insert(mouse, bag) && Insert(bag, crate), Is.True, "Precondition: the mouse is not in the crate.");
            Assert.That(system.TryClip(line, crate), Is.False, "clipped a crate with a mouse in a bag in it");

            Assert.That(containers.Remove(mouse, containers.GetContainer(bag, "wg-test"), force: true), Is.True);
            Put(entMan, mouse, map, -20f, 5f);
            Assert.That(system.TryClip(line, crate), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Load, Is.EqualTo(crate));
            Assert.That(Insert(mouse, crate), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Load, Is.Null, "a mouse climbed in, and it is still on the line");
            Assert.That(entMan.HasComponent<RopeAttachPointComponent>(crate), Is.False);
        });
        await pair.CleanReturnAsync();

        bool Insert(EntityUid what, EntityUid into)
        {
            return containers.Insert(what, containers.EnsureContainer<Container>(into, "wg-test"), force: true);
        }
    }

    [Test]
    public async Task AYesCountsOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, line) = await OnALine(pair);
        var system = server.System<WGDraglineSystem>();

        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            Put(entMan, line, map, -8f, 0.5f);
            human = ArachnidTestKit.Protect(entMan, entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.MapUid, -9f, 0.5f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryClip(line, human), Is.True);
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, Alert), Is.True);
            Assert.That(line.Comp!.ClipAgreed, Is.True);
            Put(entMan, human, map, -14f, 0.5f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Clipping, Is.Null, "clipped on from afar");
            Assert.That(line.Comp!.ClipAgreed, Is.False, "the yes outlived the clip");
            Put(entMan, human, map, -9f, 0.5f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // Falls asleep, so nobody asks, and wakes before it is done.
            entMan.EnsureComponent<SleepingComponent>(human);
            Assert.That(system.TryClip(line, human), Is.True);
            entMan.RemoveComponent<SleepingComponent>(human);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() => Assert.That(line.Comp!.Load, Is.Null, "an old yes was used again"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AsksWhoIsAwake()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, line) = await OnALine(pair);
        var system = server.System<WGDraglineSystem>();

        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            Put(entMan, line, map, -8f, 0.5f);
            human = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.MapUid, -9f, 0.5f));
            ArachnidTestKit.Protect(entMan, human);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryClip(line, human), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Load, Is.Null, "clipped on without a yes");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, Alert), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Load, Is.EqualTo(human));
            Assert.That(system.TryReel(line), Is.True);
        });
        await pair.RunSeconds(12);

        await server.WaitAssertion(() =>
        {
            Assert.That(Distance(entMan, human, line.Comp!.Anchor), Is.LessThan(3.5f), "the load was left behind");
            Assert.That(line.Comp!.Load, Is.Null, "still clipped on at home");
            Assert.That(entMan.HasComponent<RopeAttachPointComponent>(human), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClipsTheSleepingAndTheLoose()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, line) = await OnALine(pair);
        var system = server.System<WGDraglineSystem>();

        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            Put(entMan, line, map, -8f, 0.5f);
            human = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.MapUid, -9f, 0.5f));
            ArachnidTestKit.Protect(entMan, human);
            entMan.EnsureComponent<SleepingComponent>(human);

            var wall = ArachnidTestKit.Place(entMan, map, "WallSolid", 0, 2);
            Assert.That(system.TryClip(line, wall), Is.False, "clipped a wall");
            Assert.That(system.TryClip(line, map.Grid), Is.False, "clipped a ship");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() => Assert.That(system.TryClip(line, human), Is.True));
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Load, Is.EqualTo(human), "the unconscious had to agree");
            entMan.DeleteEntity(human);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(line.Comp!.Load, Is.Null);
            Assert.That(entMan.HasComponent<WGDraglineHolderComponent>(line.Owner), Is.True, "losing the load parted the line");
        });
        await pair.CleanReturnAsync();
    }

    private static void Put(IEntityManager entMan, EntityUid uid, TestMapData map, float x, float y)
    {
        entMan.System<SharedTransformSystem>().SetCoordinates(uid, new EntityCoordinates(map.MapUid, x, y));
    }

    private static float Distance(IEntityManager entMan, EntityUid from, EntityUid to)
    {
        var transform = entMan.System<SharedTransformSystem>();
        return (transform.GetWorldPosition(from) - transform.GetWorldPosition(to)).Length();
    }
}
