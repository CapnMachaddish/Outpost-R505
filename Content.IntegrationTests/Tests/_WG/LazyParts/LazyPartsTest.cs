#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server._WG.Companies;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters;
using Content.Server._WG.LazyParts;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.LazyParts;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers;
using Content.Shared.DoAfter;
using Content.Shared.Exchanger;
using Content.Shared.Stacks;
using Content.Shared.StationRecords;
using Content.Shared.Storage;
using Robust.Server.GameStates;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.LazyParts;

/// <summary>
/// Parts of machines, doors and computers stay data until something asks, and are then what they always were: each test
/// sets one left as data beside one made the old way.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLazyPartsSystem))]
public sealed class LazyPartsTest
{
    private const string Lathe = "Autolathe";
    private const string Door = "AirlockEngineeringLocked";
    private const string Computer = "ComputerPowerMonitoring";

    /// <summary>A machine, a door and a computer are worth the same, count the same parts and turn out the same.</summary>
    [TestCase(Lathe)]
    [TestCase("Protolathe")]
    [TestCase("Gyroscope")]
    [TestCase(Door)]
    [TestCase("Airlock")]
    [TestCase("Firelock")]
    [TestCase(Computer)]
    public async Task PartsWaitAndComeOutTheSame(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var pricing = server.System<PricingSystem>();
        var construction = server.System<ConstructionSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (made, lazy) = SpawnBoth(pair, id, map.GridCoords);
            Assert.That(Contents(entMan, made), Is.Not.Empty, $"precondition: {id} has parts");
            Assert.That(Contents(entMan, lazy), Is.Empty, $"{id} made parts nobody asked for");

            Assert.That(pricing.GetPrice(lazy), Is.EqualTo(pricing.GetPrice(made)), $"{id} is priced differently");
            Assert.That(pricing.GetPriceConditional(lazy), Is.EqualTo(pricing.GetPriceConditional(made)), $"{id} is appraised differently");
            Assert.That(pricing.GetPriceWithVendingDiscount(lazy, map.Grid), Is.EqualTo(pricing.GetPriceWithVendingDiscount(made, map.Grid)),
                $"{id} sells for something else");

            if (entMan.HasComponent<MachineComponent>(made))
                Assert.That(Ratings(construction, lazy), Is.EqualTo(Ratings(construction, made)), $"{id} counts other parts");

            Assert.That(Contents(entMan, lazy), Is.Empty, $"looking at {id} made its parts");

            server.System<WGLazyPartsSystem>().Make(lazy);
            Assert.That(Contents(entMan, lazy), Is.EqualTo(Contents(entMan, made)), $"{id} was given other parts");
            Assert.That(pricing.GetPrice(lazy), Is.EqualTo(pricing.GetPrice(made)), $"{id} changed its price once made");

            server.System<WGLazyPartsSystem>().Make(lazy);
            Assert.That(Contents(entMan, lazy), Is.EqualTo(Contents(entMan, made)), $"{id} was given its parts twice");
            entMan.DeleteEntity(made);
            entMan.DeleteEntity(lazy);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Taking a machine apart leaves a frame that holds its board and every part.</summary>
    [Test]
    public async Task DeconstructingGivesTheParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var construction = server.System<ConstructionSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (made, lazy) = SpawnBoth(pair, Lathe, map.GridCoords);
            var expected = Contents(entMan, made);
            entMan.DeleteEntity(made);

            Assert.That(construction.ChangeNode(lazy, null, "machineFrame"), Is.True);
            var frames = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<MachineFrameComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                frames.Add(uid);
            }

            Assert.That(frames, Has.Count.EqualTo(1));
            Assert.That(Contents(entMan, frames[0]), Is.EquivalentTo(expected), "the frame lacks what the lathe was made of");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A part exchanger puts better parts in and takes the stock ones out.</summary>
    [Test]
    public async Task AnExchangerSwapsPartsNeverMade()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var construction = server.System<ConstructionSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazyPartsCVars.Machines, true);
            var lathe = entMan.SpawnAttachedTo(Lathe, map.GridCoords);
            var bins = construction.GetAllParts(lathe).Where(part => part.Part.PartType.Id == "MatterBin").Sum(part => part.Quantity());
            Assert.That(bins, Is.GreaterThan(0), "precondition: the lathe has matter bins");

            var exchanger = entMan.SpawnAttachedTo("RPED", map.GridCoords);
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var storage = entMan.GetComponent<StorageComponent>(exchanger);
            for (var i = 0; i < bins; i++)
            {
                Assert.That(containers.Insert(entMan.SpawnAttachedTo("AdvancedMatterBinStockPart", map.GridCoords), storage.Container), Is.True);
            }

            var done = new ExchangerDoAfterEvent();
            var args = new DoAfterArgs(entMan, user, TimeSpan.Zero, done, exchanger, target: lathe, used: exchanger);
            done.DoAfter = new Content.Shared.DoAfter.DoAfter(0, args, TimeSpan.Zero);
            entMan.EventBus.RaiseLocalEvent(exchanger, done);

            Assert.That(construction.GetAllParts(lathe).Where(part => part.Part.PartType.Id == "MatterBin").Select(part => part.Part.Rating),
                Is.All.GreaterThan(1), "the lathe kept its stock bins");
            Assert.That(storage.Container.ContainedEntities
                .Where(part => entMan.GetComponent<MetaDataComponent>(part).EntityPrototype?.ID == "MatterBinStockPart")
                .Sum(part => entMan.GetComponent<StackComponent>(part).Count), Is.EqualTo(bins), "the stock bins are gone");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A machine blown open drops its parts.</summary>
    [Test]
    public async Task BreakingDropsTheParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (made, lazy) = SpawnBoth(pair, Lathe, map.GridCoords);
            var expected = Yield(entMan, map.MapUid, made, uid => Break(server.System<DestructibleSystem>(), uid));
            var dropped = Yield(entMan, map.MapUid, lazy, uid => Break(server.System<DestructibleSystem>(), uid));
            Assert.That(expected, Is.Not.Empty);
            Assert.That(dropped, Is.EqualTo(expected), "the wreck didn't drop what it was made of");
            Assert.That(Contents(entMan, lazy), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every machine, computer and fixture with parts that wait gives exactly what it would have with them made: the
    /// same parts, the same price, and the same things in the same places on emptying it, on each of its own damage
    /// thresholds that empties or rebuilds it, and on each way its construction graph leads on. Anything more would be
    /// free money.
    /// </summary>
    [Test]
    public async Task EveryMachineGivesTheSameAsMade()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var factory = entMan.ComponentFactory;
        var pricing = server.System<PricingSystem>();
        var construction = server.System<ConstructionSystem>();
        var destructible = server.System<DestructibleSystem>();
        var lazyParts = server.System<WGLazyPartsSystem>();
        var map = await pair.CreateTestMap();
        var ids = new List<string>();
        var withParts = 0;
        var waited = 0;
        var problems = new List<string>();

        await server.WaitPost(() =>
        {
            ids = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !proto.Abstract && !pair.IsTestPrototype(proto))
                .Where(proto => proto.HasComp<MachineComponent>(factory)
                    || proto.HasComp<ComputerComponent>(factory)
                    || proto.TryComp<ContainerFillComponent>(out var fill, factory)
                    && fill.Containers.ContainsKey(SharedWGLazyPartsSystem.BoardContainer))
                .Select(proto => proto.ID)
                .Order()
                .ToList();
        });

        for (var first = 0; first < ids.Count; first += Slice)
        {
            var slice = ids.Skip(first).Take(Slice).ToList();
            await server.WaitPost(() =>
            {
                foreach (var id in slice)
                {
                    try
                    {
                        CompareOne(id);
                    }
                    catch (Exception e)
                    {
                        problems.Add($"{id}: {e.GetType().Name}: {e.Message}");
                    }

                    Clear();
                }
            });
            // Lets what was queued for deletion go.
            await server.WaitRunTicks(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(withParts, Is.GreaterThan(100), "hardly anything with parts was looked at");
            Assert.That(waited, Is.GreaterThan(withParts * 9 / 10), $"only {waited} of {withParts} left their parts as data");
        });

        await pair.CleanReturnAsync();
        return;

        void CompareOne(string id)
        {
            var (made, lazy) = SpawnBoth(pair, id, map.GridCoords);
            var expected = Contents(entMan, made);
            if (expected.Count == 0)
            {
                Check(id, "parts", expected, Contents(entMan, lazy));
                return;
            }

            withParts++;
            if (entMan.HasComponent<WGUnmadePartsComponent>(lazy) || entMan.HasComponent<WGUnmadeBoardComponent>(lazy))
            {
                waited++;
                if (Contents(entMan, lazy).Count > 0)
                    problems.Add($"{id}: holds parts and still waits for them");
            }

            // The same one before and after, as what else is in it may be rolled at random.
            var price = pricing.GetPrice(lazy);
            var conditional = pricing.GetPriceConditional(lazy);
            var resale = pricing.GetPriceWithVendingDiscount(lazy, map.Grid);
            lazyParts.Make(lazy);
            Check(id, "parts", expected, Contents(entMan, lazy));
            if (pricing.GetPrice(lazy) != price
                || pricing.GetPriceConditional(lazy) != conditional
                || pricing.GetPriceWithVendingDiscount(lazy, map.Grid) != resale)
                problems.Add($"{id}: was priced {price}, and {pricing.GetPrice(lazy)} with its parts made");

            // Counted while this one is still there: each comparison clears the map first.
            var edges = entMan.TryGetComponent(made, out ConstructionComponent? built)
                ? construction.GetCurrentNode(made, built)?.Edges.Count ?? 0
                : 0;
            var thresholds = new List<int>();
            if (entMan.TryGetComponent(made, out DestructibleComponent? fragile))
            {
                for (var i = 0; i < fragile.Thresholds.Count; i++)
                {
                    if (fragile.Thresholds[i].Behaviors.Any(behavior => ReachesParts(behavior) && behavior is not DoActsBehavior))
                        thresholds.Add(i);
                }
            }

            Compare(id, "breaking", uid => Break(destructible, uid));

            foreach (var index in thresholds)
            {
                Compare(id, $"damage threshold {index}", uid =>
                    RunThreshold(destructible, uid, entMan.GetComponent<DestructibleComponent>(uid).Thresholds[index]));
            }

            // What the construction system does at the end of an edge, for each edge out of the state it is placed in.
            for (var i = 0; i < edges; i++)
            {
                var index = i;
                Compare(id, $"construction edge {index}", uid =>
                {
                    var edge = construction.GetCurrentNode(uid)!.Edges[index];
                    construction.PerformActions(uid, null, edge.Completed);
                    if (entMan.EntityExists(uid))
                        construction.ChangeNode(uid, null, edge.Target);
                });
            }
        }

        void Compare(string id, string what, Action<EntityUid> act)
        {
            Clear();
            var made = SpawnBoth(pair, id, map.GridCoords).Made;
            var expected = Yield(entMan, map.MapUid, made, act);
            Clear();
            var lazy = SpawnBoth(pair, id, map.GridCoords).Lazy;
            Check(id, what, expected, Yield(entMan, map.MapUid, lazy, act));
        }

        void Check(string id, string what, List<string> expected, List<string> found)
        {
            if (!expected.SequenceEqual(found))
                problems.Add($"{id}, {what}: [{string.Join(", ", found)}] and not [{string.Join(", ", expected)}]");
        }

        void Clear()
        {
            foreach (var uid in Inside(entMan, map.MapUid))
            {
                if (uid != map.Grid.Owner && entMan.EntityExists(uid))
                    entMan.DeleteEntity(uid);
            }
        }
    }

    /// <summary>The sheets a machine is built with are not cargo, whether they have been made or not; the same sheets loose are.</summary>
    [Test]
    public async Task SheetsInAMachineAreNotCargo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid made = default, lazy = default, sheets = default;

        await server.WaitAssertion(() =>
        {
            (made, lazy) = SpawnBoth(pair, Lathe, map.GridCoords);
            sheets = Parts(entMan, made).FirstOrDefault(part => entMan.GetComponent<MetaDataComponent>(part).EntityPrototype?.ID == "SheetGlass1");
            Assert.That(sheets.IsValid(), Is.True, "precondition: the lathe has glass in it");

            // Enough that it would show: the value is a whole number.
            server.System<SharedStackSystem>().SetCount(sheets, 30);
            Assert.That(CargoValue(), Is.Zero, "a machine's own parts count as cargo");
            entMan.DeleteEntity(made);
        });

        // The value is worked out once a tick.
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(CargoValue(), Is.Zero, "a machine with its parts left as data counts as cargo");
            sheets = entMan.SpawnAttachedTo("SheetGlass1", map.GridCoords);
            server.System<SharedStackSystem>().SetCount(sheets, 30);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() => Assert.That(CargoValue(), Is.GreaterThan(0), "loose glass doesn't count as cargo"));

        await pair.CleanReturnAsync();
        return;

        int CargoValue()
        {
            var ev = new WGCargoValueQueryEvent(map.Grid);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            return ev.Value;
        }
    }

    /// <summary>Kinds compared between ticks.</summary>
    private const int Slice = 20;

    /// <summary>Drops everything a thing holds, whether its own thresholds do that or not.</summary>
    private static void Break(DestructibleSystem destructible, EntityUid uid)
    {
        new EmptyAllContainersBehaviour().Execute(uid, destructible);
    }

    /// <summary>
    /// Runs what one of a thing's own damage thresholds does with what is in it, in its order. What it spawns besides is
    /// rolled at random and comes from no part, so that is left out, as are sounds and explosions.
    /// </summary>
    private static void RunThreshold(DestructibleSystem destructible, EntityUid uid, DamageThreshold threshold)
    {
        foreach (var behavior in threshold.Behaviors)
        {
            if (destructible.EntityManager.EntityExists(uid) && ReachesParts(behavior))
                behavior.Execute(uid, destructible);
        }
    }

    private static bool ReachesParts(IThresholdBehavior behavior)
    {
        return behavior is EmptyAllContainersBehaviour or EmptyContainersBehaviour or ChangeConstructionNodeBehavior or DoActsBehavior;
    }

    /// <summary>
    /// What an entity's parts and whatever an act makes of it come to, as sorted prototypes and stack sizes, each with the
    /// container it ends up in or "loose". Things that were there before, contents other than parts among them, and what has no prototype, such as a solution, don't count.
    /// </summary>
    private static List<string> Yield(IEntityManager entMan, EntityUid map, EntityUid uid, Action<EntityUid> act)
    {
        var parts = Parts(entMan, uid).SelectMany(part => Inside(entMan, part).Append(part));
        var before = Inside(entMan, map).Except(parts).ToHashSet();
        act(uid);

        // Parts an act left alone are still worth as much in there.
        foreach (var left in Inside(entMan, map))
        {
            if (left == uid || !before.Contains(left))
                entMan.System<WGLazyPartsSystem>().Make(left);
        }

        var containers = entMan.System<SharedContainerSystem>();
        return Inside(entMan, map)
            .Where(found => !before.Contains(found) && !entMan.HasComponent<AudioComponent>(found))
            .Select(found => (Id: entMan.GetComponent<MetaDataComponent>(found).EntityPrototype?.ID,
                Count: entMan.TryGetComponent(found, out StackComponent? stack) ? stack.Count : 1,
                Place: containers.TryGetContainingContainer((found, null, null), out var container) ? $"in {container.ID}" : "loose"))
            .Where(found => found.Id != null)
            .Select(found => $"{found.Id} {found.Count} {found.Place}")
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Everything under an entity, containers included, but for what is on its way out.</summary>
    private static List<EntityUid> Inside(IEntityManager entMan, EntityUid root)
    {
        var found = new List<EntityUid>();
        var pending = new Stack<EntityUid>();
        pending.Push(root);
        while (pending.TryPop(out var parent))
        {
            var children = entMan.GetComponent<TransformComponent>(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.IsQueuedForDeletion(child))
                    continue;

                found.Add(child);
                pending.Push(child);
            }
        }

        return found;
    }

    /// <summary>A door whose electronics were never made lets the same people in, on the client too.</summary>
    [Test]
    public async Task ADoorKeepsItsAccess()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var readers = server.System<AccessReaderSystem>();
        var map = await pair.CreateTestMap();
        EntityUid lazy = default;
        var nobody = Array.Empty<ProtoId<AccessLevelPrototype>>();
        var staff = nobody;

        await server.WaitAssertion(() =>
        {
            (var made, lazy) = SpawnBoth(pair, Door, map.GridCoords);
            Assert.That(readers.GetMainAccessReader(made, out var electronics), Is.True);
            Assert.That(electronics!.Value.Owner, Is.Not.EqualTo(made), "precondition: the door has electronics");
            Assert.That(electronics.Value.Comp.AccessLists, Is.Not.Empty, "precondition: the door asks for access");
            staff = electronics.Value.Comp.AccessLists[0].ToArray();
            entMan.DeleteEntity(made);
            server.System<PvsOverrideSystem>().AddGlobalOverride(lazy);

            Assert.That(Opens(readers, entMan, lazy, nobody), Is.False, "anyone can open the door");
            Assert.That(Opens(readers, entMan, lazy, staff), Is.True, "nobody can open the door");
            Assert.That(Contents(entMan, lazy), Is.Empty, "trying the door made its electronics");
        });

        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var seen = pair.ToClientUid(lazy);
            var clientReaders = client.System<AccessReaderSystem>();
            Assert.That(client.EntMan.HasComponent<WGUnmadeBoardComponent>(seen), Is.True, "the client doesn't know the electronics wait");
            Assert.That(Opens(clientReaders, client.EntMan, seen, nobody), Is.False, "the client predicts an open door");
            Assert.That(Opens(clientReaders, client.EntMan, seen, staff), Is.True, "the client predicts a denial");
        });

        await server.WaitAssertion(() =>
        {
            // Whoever wants to change the access gets the electronics to change it on.
            Assert.That(readers.GetMainAccessReader(lazy, out var electronics), Is.True);
            Assert.That(electronics!.Value.Owner, Is.Not.EqualTo(lazy), "the door has no electronics to write to");
            Assert.That(entMan.HasComponent<WGUnmadeBoardComponent>(lazy), Is.False);
            Assert.That(Opens(readers, entMan, lazy, nobody), Is.False);
            Assert.That(Opens(readers, entMan, lazy, staff), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Parts made after a company ship launched belong to the company too, and sell for nothing.</summary>
    [TestCase(Lathe)]
    [TestCase(Door)]
    [TestCase(Computer)]
    public async Task CompanyPropertyPassesToItsParts(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var pricing = server.System<PricingSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (made, lazy) = SpawnBoth(pair, id, map.GridCoords);
            entMan.DeleteEntity(made);
            server.System<WGCompanySystem>().MarkCompanyProperty(map.Grid.Owner, 7);
            Assert.That(Contents(entMan, lazy), Is.Empty, $"marking {id} made its parts");
            Assert.That(pricing.GetPrice(lazy), Is.Zero, $"the company's {id} sells for something");

            server.System<WGLazyPartsSystem>().Make(lazy);
            var parts = Parts(entMan, lazy);
            Assert.That(parts, Is.Not.Empty);
            foreach (var part in parts)
            {
                Assert.That(entMan.TryGetComponent(part, out WGCompanyPropertyComponent? property), Is.True, $"{entMan.ToPrettyString(part)} is nobody's");
                Assert.That(property!.CompanyId, Is.EqualTo(7));
                Assert.That(pricing.GetPrice(part), Is.Zero, $"{entMan.ToPrettyString(part)} sells for something");
            }

            // One the company never marked passes nothing on.
            var (_, own) = SpawnBoth(pair, id, map.GridCoords);
            server.System<WGLazyPartsSystem>().Make(own);
            Assert.That(Parts(entMan, own).Any(entMan.HasComponent<WGCompanyPropertyComponent>), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Parts taken out of an NPC crew's machine are the crew's, so taking them is theft.</summary>
    [Test]
    public async Task CrewPropertyPassesToItsParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (made, lazy) = SpawnBoth(pair, Lathe, map.GridCoords);
            entMan.DeleteEntity(made);
            server.System<WGCrewConductSystem>().MarkProperty(map.Grid.Owner, "test-crew");
            Assert.That(Contents(entMan, lazy), Is.Empty, "marking the lathe made its parts");

            server.System<WGLazyPartsSystem>().Make(lazy);
            var parts = Parts(entMan, lazy);
            Assert.That(parts, Is.Not.Empty);
            foreach (var part in parts)
            {
                Assert.That(entMan.TryGetComponent(part, out WGCrewPropertyComponent? property), Is.True, $"{entMan.ToPrettyString(part)} is free to take");
                Assert.That(property!.Grid, Is.EqualTo(map.Grid.Owner));
                Assert.That(property.Group, Is.EqualTo("test-crew"));
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A lent machine records every part it is lent with, so they go back with it.</summary>
    [Test]
    public async Task ALentMachineCountsItsParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (made, lazy) = SpawnBoth(pair, Lathe, map.GridCoords);
            var expected = Contents(entMan, made);
            entMan.DeleteEntity(made);

            // A lent flatpack hands its loan on to what comes out of it.
            var pack = entMan.SpawnAttachedTo("SheetSteel1", map.GridCoords);
            entMan.AddComponent<WGContractLoanComponent>(pack).Until = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(5);
            var unpacked = new WGFlatpackUnpackedEvent(lazy);
            entMan.EventBus.RaiseLocalEvent(pack, ref unpacked);

            Assert.That(entMan.TryGetComponent(lazy, out WGContractLoanComponent? loan), Is.True, "the lathe wasn't lent");
            var parts = Parts(entMan, lazy);
            Assert.That(parts, Has.Count.EqualTo(expected.Count));
            Assert.That(parts.All(loan!.Parts.Contains), Is.True, "a part was lent without being written down");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A saved ship comes back with the same parts and worth, whether the switches are still on or not.</summary>
    [Test]
    public async Task ASavedShipKeepsItsParts([Values] bool stillOn)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var pricing = server.System<PricingSystem>();
        var construction = server.System<ConstructionSystem>();
        var map = await pair.CreateTestMap();
        var ids = new[] { Lathe, Door, Computer };
        var expected = new Dictionary<string, List<string>>();
        var prices = new Dictionary<string, double>();
        var ratings = new List<string>();
        var yaml = string.Empty;

        await server.WaitAssertion(() =>
        {
            foreach (var id in ids)
            {
                var (made, _) = SpawnBoth(pair, id, map.GridCoords);
                expected[id] = Contents(entMan, made);
                prices[id] = pricing.GetPrice(made);
                if (id == Lathe)
                    ratings = Ratings(construction, made);

                entMan.DeleteEntity(made);
            }

            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(map.Grid.Owner, writer), Is.True);
            yaml = writer.ToString();
        });

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazyPartsCVars.Machines, stillOn);
            server.CfgMan.SetCVar(WGLazyPartsCVars.Boards, stillOn);
            server.System<SharedMapSystem>().CreateMap(out var loadedMap);
            using var reader = new StringReader(yaml);
            Assert.That(loader.TryLoadGrid(loadedMap, reader, "lazy-parts-test", out var loaded), Is.True);

            var found = new Dictionary<string, EntityUid>();
            var children = entMan.GetComponent<TransformComponent>(loaded!.Value.Owner).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID is { } id && ids.Contains(id))
                    found.Add(id, child);
            }

            Assert.That(found.Keys, Is.EquivalentTo(ids));
            Assert.That(Ratings(construction, found[Lathe]), Is.EqualTo(ratings), "the lathe came back with other parts");
            foreach (var id in ids)
            {
                Assert.That(pricing.GetPrice(found[id]), Is.EqualTo(prices[id]), $"loading changed what {id} is worth");
                server.System<WGLazyPartsSystem>().Make(found[id]);
                Assert.That(Contents(entMan, found[id]), Is.EqualTo(expected[id]), $"{id} came back without its parts");
            }

            server.System<SharedMapSystem>().DeleteMap(loadedMap);
            server.CfgMan.SetCVar(WGLazyPartsCVars.Machines, true);
            server.CfgMan.SetCVar(WGLazyPartsCVars.Boards, true);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns one with its parts made at once and one that leaves them, which is how the switches are left.</summary>
    private static (EntityUid Made, EntityUid Lazy) SpawnBoth(Pair.TestPair pair, string id, EntityCoordinates coords)
    {
        var server = pair.Server;
        server.CfgMan.SetCVar(WGLazyPartsCVars.Machines, false);
        server.CfgMan.SetCVar(WGLazyPartsCVars.Boards, false);
        var made = server.EntMan.SpawnAttachedTo(id, coords);
        server.CfgMan.SetCVar(WGLazyPartsCVars.Machines, true);
        server.CfgMan.SetCVar(WGLazyPartsCVars.Boards, true);
        return (made, server.EntMan.SpawnAttachedTo(id, coords));
    }

    private static bool Opens(AccessReaderSystem readers, IEntityManager entMan, EntityUid door, ProtoId<AccessLevelPrototype>[] access)
    {
        return readers.IsAllowed(access, Array.Empty<StationRecordKey>(), door, entMan.GetComponent<AccessReaderComponent>(door));
    }

    /// <summary>A machine's upgradeable parts, as their kind, rating and count.</summary>
    private static List<string> Ratings(ConstructionSystem construction, EntityUid uid)
    {
        return construction.GetAllParts(uid).Select(part => $"{part.Part.PartType.Id} {part.Part.Rating} {part.Quantity()}").ToList();
    }

    /// <summary>What is in the containers that hold parts, in order, with the size of each stack.</summary>
    private static List<string> Contents(IEntityManager entMan, EntityUid uid)
    {
        return Parts(entMan, uid).Select(part =>
        {
            var count = entMan.TryGetComponent(part, out StackComponent? stack) ? stack.Count : 1;
            entMan.System<SharedContainerSystem>().TryGetContainingContainer((part, null, null), out var container);
            return $"{container?.ID}: {entMan.GetComponent<MetaDataComponent>(part).EntityPrototype?.ID} {count}";
        }).ToList();
    }

    /// <summary>The entities in the containers that hold parts, in order.</summary>
    private static List<EntityUid> Parts(IEntityManager entMan, EntityUid uid)
    {
        var parts = new List<EntityUid>();
        var containers = entMan.System<SharedContainerSystem>();
        foreach (var name in new[] { MachineFrameComponent.BoardContainerName, MachineFrameComponent.PartContainerName, SharedWGLazyPartsSystem.BoardContainer })
        {
            if (containers.TryGetContainer(uid, name, out var container))
                parts.AddRange(container.ContainedEntities);
        }

        return parts;
    }
}
