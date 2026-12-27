#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Access.Components;
using Content.Shared.Chat;
using Content.Shared.Cuffs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.VendingMachines;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>A thirsty Reaver beside a working refreshment machine.</summary>
    private (EntityUid Crew, EntityUid Machine) ThirstyReaver(EntityUid deck, string faction = "WGAshfallReavers")
    {
        FillCrewTestAir(deck);
        var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
            new EntityCoordinates(deck, new Vector2(4.5f)), "reavers", "WGCrewPirateHand",
            "WGMobCrewBodyHuman", profile: "WGCrewProfilePirate")!.Value;
        var factions = Server.System<NpcFactionSystem>();
        factions.ClearFactions(crew);
        factions.AddFaction(crew, faction);
        Server.System<ThirstSystem>().SetThirst(crew, SEntMan.GetComponent<ThirstComponent>(crew), 220f);
        var machine = SEntMan.SpawnAttachedTo("VendingMachineCola", new EntityCoordinates(deck, new Vector2(5.5f, 4.5f)));
        SEntMan.RemoveComponent<ApcPowerReceiverComponent>(machine);
        // The vendor randomly starts with missing stock. These tests require an available drink.
        SEntMan.GetComponent<VendingMachineComponent>(machine).Inventory["DrinkColaCan"].Amount = 4;
        return (crew, machine);
    }

    /// <summary>A captive waits while dragged, protests once and returns to its normal needs after release.</summary>
    [TestCase("WGAshfallReavers")]
    [TestCase("PirateNF")]
    public async Task ReaverCaptiveProtestsAndResumes(string faction)
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(60, 40), 11, gravity: true);
        var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        await StayAwake(async () =>
        {
            EntityUid crew = default, machine = default, cuffs = default, guard = default;
            NetEntity speaker = default;
            var pull = Server.System<PullingSystem>();
            var restraint = Server.System<SharedCuffableSystem>();
            var stock = 0L;
            long Drinks() => SEntMan.GetComponent<VendingMachineComponent>(machine).Inventory.Values.Sum(e => (long)e.Amount);
            await Server.WaitAssertion(() =>
            {
                (crew, machine) = ThirstyReaver(deck, faction);
                speaker = SEntMan.GetNetEntity(crew);
                stock = Drinks();
                var at = new EntityCoordinates(deck, new Vector2(4.5f, 5.5f));
                Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, at);
                cuffs = SEntMan.SpawnAttachedTo("Handcuffs", at);
                Assert.That(restraint.TryAddNewCuffs(crew, crew, cuffs), Is.True);
                guard = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(deck, new Vector2(3.5f, 4.5f)));
                Assert.That(pull.TryStartPull(guard, crew), Is.True);
            });
            await RunTicks(Ticks(2));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<NumobComponent>(crew).NextProtest, Is.EqualTo(TimeSpan.Zero));
                Assert.That(pull.TryStopPull(crew, SEntMan.GetComponent<PullableComponent>(crew), guard), Is.True);
            });
            // Let the client remove the old pull joint before reusing its ID.
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                SEntMan.DeleteEntity(guard);
                Assert.That(pull.TryStartPull(SPlayer, crew), Is.True);
            });
            var before = chat.History.Count;
            await RunTicks(Ticks(3));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<NumobComponent>(crew).NextProtest, Is.GreaterThan(TimeSpan.Zero));
                Assert.That(Drinks(), Is.EqualTo(stock));
                var htn = SEntMan.GetComponent<HTNComponent>(crew);
                Assert.That(Server.System<NumobSystem>().PlanRoot(htn).Task, Is.EqualTo("WGNumobShortWaitCompound"));
                Assert.That(pull.TryStopPull(crew, SEntMan.GetComponent<PullableComponent>(crew), SPlayer), Is.True);
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                Assert.That(pull.TryStartPull(SPlayer, crew), Is.True);
            });
            await RunTicks(Ticks(2));
            var speech = chat.History.Skip(before).Select(h => h.Msg)
                .Where(m => m.Channel == ChatChannel.Local && m.SenderEntity == speaker).ToList();
            Assert.That(speech, Has.Count.EqualTo(1));
            Assert.That(speech[0].Message, Does.Not.Contain("wg-numob-"));
            await Server.WaitAssertion(() =>
            {
                Assert.That(pull.TryStopPull(crew, SEntMan.GetComponent<PullableComponent>(crew), SPlayer), Is.True);
                Server.System<SharedTransformSystem>().PlaceNextTo(cuffs, crew);
                Assert.That(Server.System<NumobSystem>().IsRestrained(crew), Is.False);
                Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, SEntMan.GetCoordinates(PlayerCoords));
            });
            await WaitUntil(() => Drinks() < stock, Ticks(12), () => Describe(crew));
        });
    }

    /// <summary>Cuffing during an order interrupts collection and prevents the thirsty crewman from ordering again.</summary>
    [Test]
    public async Task ReaverCaptiveInterruptsVending()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(70, 40), 11, gravity: true);
        await StayAwake(async () =>
        {
            EntityUid crew = default, machine = default;
            await Server.WaitPost(() => (crew, machine) = ThirstyReaver(deck));
            var htn = SEntMan.GetComponent<HTNComponent>(crew);
            var vendor = SEntMan.GetComponent<VendingMachineComponent>(machine);
            await WaitUntil(() => vendor.Ejecting && htn.Plan?.CurrentOperator is MobVendOperator,
                Ticks(10), () => Describe(crew));
            long Stock() => vendor.Inventory.Values.Sum(e => (long)e.Amount);
            var stock = Stock();
            await Server.WaitAssertion(() =>
            {
                var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", SEntMan.GetComponent<TransformComponent>(crew).Coordinates);
                Assert.That(Server.System<SharedCuffableSystem>().TryAddNewCuffs(crew, crew, cuffs), Is.True);
                Assert.That(htn.Plan, Is.Null);
                Assert.That(htn.PlanningJob, Is.Null);
                Assert.That(Server.System<NumobSystem>().PlanRoot(htn).Task, Is.EqualTo("WGNumobSurrenderCompound"));
            });
            await RunTicks(Ticks(20));
            await Server.WaitAssertion(() => Assert.That(Stock(), Is.EqualTo(stock)));
        });
    }

    /// <summary>Verify the purchase again at the machine, including orders planned before the hands filled.</summary>
    [Test]
    public async Task ReaverCaptiveVendorChecks()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(80, 40), 11, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var (crew, machine) = ThirstyReaver(deck);
            var shop = Server.System<MobVendorSystem>();
            var vendor = SEntMan.GetComponent<VendingMachineComponent>(machine);
            var board = SEntMan.GetComponent<HTNComponent>(crew).Blackboard;
            var buy = new MobVendOperator();
            IoCManager.InjectDependencies(buy);
            buy.Initialize(SEntMan.EntitySysManager);
            board.SetValue(buy.TargetKey, machine);
            board.SetValue(buy.ItemKey, "DrinkColaCan");
            Assert.That(shop.Product(crew, "JerryCanNaniteFuel"), Is.Null);
            Assert.That(shop.Product(crew, "ClothingHandsConcussiveGauntlets"), Is.Null);
            Assert.That(shop.Product(crew, "FoodSnackRaisins"), Is.EqualTo(MobVendKind.Snack));
            Assert.That(shop.Product(crew, "DrinkColaCan"), Is.EqualTo(MobVendKind.Drink));

            vendor.RequiresCash = true;
            Assert.That(buy.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Failed));
            vendor.RequiresCash = false;
            var reader = SEntMan.EnsureComponent<AccessReaderComponent>(machine);
            reader.AccessLists.Add(new() { "Captain" });
            Assert.That(buy.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Failed));
            reader.Enabled = false;

            var hands = Server.System<SharedHandsSystem>();
            var here = SEntMan.GetComponent<TransformComponent>(crew).Coordinates;
            var paper = SEntMan.SpawnAttachedTo("Paper", here);
            Assert.That(hands.TryPickupAnyHand(crew, paper), Is.True);
            Assert.That(hands.TryPickupAnyHand(crew, SEntMan.SpawnAttachedTo("Paper", here)), Is.True);
            Assert.That(buy.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Failed));
            Assert.That(vendor.Ejecting, Is.False);

            Assert.That(hands.TryDrop(crew, paper), Is.True);
            Assert.That(buy.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Continuing));
            Assert.That(vendor.NextItemToEject, Is.EqualTo("DrinkColaCan"));
            buy.TaskShutdown(board, HTNOperatorStatus.Failed);
            Assert.That(shop.CanShop(crew), Is.False, "An interrupted pickup must not order another meal.");
        });
    }
}
