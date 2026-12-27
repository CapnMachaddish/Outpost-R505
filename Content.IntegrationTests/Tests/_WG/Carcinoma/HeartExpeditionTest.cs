#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Carcinoma;
using Content.Server._WG.Contracts;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Shared._WG.Contracts;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Kitchen;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Exercise the heart's public orders, field specimens and sale alternatives.</summary>
[TestFixture]
public sealed class HeartExpeditionTest
{
    private const string Lab = "WGContractHeartSpecimens";
    private const string Hunt = "WGContractAvatarCrest";

    /// <summary>One expedition posts one pair of station orders, even if a different vessel finishes the draw.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task OrderAndTurnIn(bool science)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var board = server.System<WGContractSystem>();
        var hearts = server.System<WGProgenitorHeartSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var prices = server.System<PricingSystem>();
        EntityUid parcel = default, proof = default;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var central = ContractFlowTest.Station(server, map, new Vector2(1500, 0), "Frontier");
            EntityUid SpawnLab() => ContractFlowTest.Station(server, map, new Vector2(0, 3000), "AnomalousLab");
            var lab = science ? EntityUid.Invalid : SpawnLab();
            var terminal = em.SpawnAttachedTo("WGContractBoard",
                new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            var center = NumobTestKit.Tile(map, 13, 13);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", center);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var crew = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 14, 13));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Collector").Owner, crew);
            // The pooled server can already have offers from another expedition.
            var existing = board.All.Select(job => job.Id).ToHashSet();
            WGContract[] Orders() => board.All
                .Where(job => job.Prototype.Id is Lab or Hunt && !existing.Contains(job.Id))
                .ToArray();

            hearts.Pump((uid, heart));
            Assert.That(Orders(), Is.Empty);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            hearts.Pump((uid, heart));
            Assert.That(Orders(), Has.Length.EqualTo(science ? 1 : 2));
            for (var tick = 1; tick < 12; tick++)
                hearts.Pump((uid, heart));
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Spent);
            if (science)
            {
                Assert.That(Orders().Single().Prototype.Id, Is.EqualTo(Hunt));
                lab = SpawnLab();
                heart.RetryOrdersAt = default;
                hearts.Pump((uid, heart));
            }
            Assert.That(heart.PendingOrders, Is.Empty);
            heart.RetryOrdersAt = default;
            hearts.Pump((uid, heart));
            Assert.That(Orders(), Has.Length.EqualTo(2));

            var order = Orders().Single(job => job.Prototype.Id == (science ? Lab : Hunt));
            var station = science ? lab : central;
            Assert.That(order.Destination, Is.EqualTo(station));
            Assert.That(order.PlanetGround, Is.Null);
            Assert.That(order.Reward, Is.EqualTo(science ? 100000 : 180000));
            Assert.That(server.ProtoMan.Index(order.Prototype).Weight, Is.Zero);
            Assert.That(board.ForceAccept(crew, order.Id, terminal));
            parcel = order.Items.Single();
            var point = new EntityCoordinates(ContractFlowTest.Largest(server, station), 2.5f, 2.5f);
            server.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
            server.System<SharedTransformSystem>().SetCoordinates(parcel, point);
            var bladder = em.SpawnAttachedTo("WGIchorBladder", point);
            board.FillParcel(parcel, bladder, crew);
            Assert.That(board.Packed(order, parcel).Sum(), Is.Zero);

            if (science)
            {
                var drained = em.SpawnAttachedTo("WGConductorGanglion", point);
                Assert.That(solutions.TryGetSolution(drained, "specimen", out var source, out _));
                solutions.RemoveReagent(source!.Value, "Puncturase", 1);
                board.FillParcel(parcel, drained, crew);
                Assert.That(board.Packed(order, parcel).Sum(), Is.Zero);
                var sac = em.SpawnAttachedTo("WGBroodmotherSac", point);
                Assert.That(prices.GetPrice(sac), Is.GreaterThanOrEqualTo(9000));
                board.FillParcel(parcel, sac, crew);
                Assert.That(board.Packed(order, parcel).Sum(), Is.EqualTo(1));
            }

            Assert.That(order.Status, Is.EqualTo(WGContractStatus.Active));
            proof = em.SpawnAttachedTo(science ? "WGConductorGanglion" : "WGAvatarCrest", point);
            Assert.That(prices.GetPrice(proof), Is.GreaterThanOrEqualTo(science ? 6000 : 30000));
            Assert.That(board.FillParcel(parcel, proof, crew));
            Assert.That(order.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(board.Withdraw(Orders().Single().Id));
            Assert.That(em.GetComponent<TransformComponent>(bladder).ParentUid, Is.Not.EqualTo(parcel));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(parcel));
            Assert.That(em.Deleted(proof));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Follow an actual wave specialist from death through the reagent grinder.</summary>
    [TestCase(2, "WGHeartConductor", "WGConductorGanglion", "Puncturase")]
    [TestCase(5, "WGHeartBroodmother", "WGBroodmotherSac", "Omnizine")]
    public async Task FieldMedicine(int index, string guard, string specimen, string drug)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var previous = pair.Player!.AttachedEntity;
        var containers = server.System<SharedContainerSystem>();
        EntityUid drop = default, vial = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var point = NumobTestKit.Tile(map, 13, 13);
            var crew = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 14, 13));
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", point);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            heart.Seconds = index * 30;
            heart.NextWave = index;
            heart.Delivered = heart.Waves[index - 1].Yield;
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            server.System<WGProgenitorHeartSystem>().Pump((uid, heart));
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));

            var target = heart.Defenders.Single(mob => em.GetComponent<MetaDataComponent>(mob).EntityPrototype?.ID == guard);
            server.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
            Assert.That(em.GetComponent<WGHeartDefenderComponent>(target).Specimen, Is.Null);
            var query = em.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var item, out var meta))
            {
                if (meta.EntityPrototype?.ID != specimen)
                    continue;
                Assert.That(drop, Is.EqualTo(EntityUid.Invalid));
                drop = item;
            }
            Assert.That(drop, Is.Not.EqualTo(EntityUid.Invalid));
            var grinder = em.SpawnAttachedTo("KitchenReagentGrinder", point);
            vial = em.SpawnAttachedTo("BaseChemistryEmptyVial", point);
            Assert.That(containers.Insert(vial, containers.GetContainer(grinder, SharedReagentGrinder.BeakerSlotId)));
            var insert = new InteractUsingEvent(crew, drop, grinder, point);
            em.EventBus.RaiseLocalEvent(grinder, insert);
            Assert.That(insert.Handled);
            em.GetComponent<ApcPowerReceiverComponent>(grinder).Powered = true;
            em.EventBus.RaiseLocalEvent(grinder, new ReagentGrinderStartMessage(GrinderProgram.Grind));
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.RunTicksSync(320);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(drop));
            Assert.That(server.System<SharedSolutionContainerSystem>().TryGetDrainableSolution(vial, out _, out var liquid));
            Assert.That(liquid!.GetTotalPrototypeQuantity(drug), Is.EqualTo(FixedPoint2.New(10)));
        });
        await pair.CleanReturnAsync();
    }
}
