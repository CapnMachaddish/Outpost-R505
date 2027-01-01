using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Cooking;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Cooking;
using Content.Server._WG.Farming;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.Farming;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>
/// The minigames of work by hand, through the real windows: kneading, rolling and whisking on the board, filleting,
/// steeping the kettle, grinding from the mill and plating on the platter. Each adds its bonus and nothing needs it.
/// </summary>
public sealed class HandworkTest : InteractionTest
{
    private WGCookingSystem Cooking => SEntMan.System<WGCookingSystem>();
    private SharedContainerSystem Containers => SEntMan.System<SharedContainerSystem>();

    private string Proto(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";

    private List<EntityUid> OnBoard(EntityUid board)
    {
        return Containers.GetContainer(board, WGPrepBoardComponent.Contents).ContainedEntities.ToList();
    }

    private WGPrepBoardState BoardState(EntityUid board)
    {
        Assert.That(SEntMan.System<UserInterfaceSystem>().TryGetUiState<WGPrepBoardState>(board, WGPrepBoardUiKey.Key, out var state), Is.True);
        return state!;
    }

    /// <summary>Bakes one thing in a range's oven and returns what it became.</summary>
    private async Task<EntityUid> Bake(EntityUid item, int seconds)
    {
        EntityUid hearth = default;
        await Server.WaitPost(() =>
        {
            hearth = SEntMan.SpawnAttachedTo("KitchenElectricRange", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
            Containers.TryRemoveFromContainer(item);
            // Put in by a hand that is no player's, so no hearth window opens the moment the range appears.
            var hand = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(hearth).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(hearth, new InteractUsingEvent(hand, item, hearth, SEntMan.GetComponent<TransformComponent>(hearth).Coordinates));
        });
        Assert.That(Containers.GetContainer(hearth, WGHearthComponent.Oven).ContainedEntities, Does.Contain(item), "It didn't go in the oven.");
        await RunSeconds(seconds);
        return Containers.GetContainer(hearth, WGHearthComponent.Oven).ContainedEntities.Single();
    }

    [Test]
    public async Task KneadingAndRollingOnTheBoard()
    {
        await SpawnTarget("WGPrepBoard");
        var board = SEntMan.GetEntity(Target!.Value);
        await InteractUsing("FoodDough");
        await Interact();
        var dough = OnBoard(board).Single();

        // The window offers dough its kneading and its rolling, and opens the right game for each.
        var view = BoardState(board).Items.Single();
        Assert.That(view.Works, Is.EquivalentTo(new[] { WGBoardWork.Knead, WGBoardWork.Roll }));
        Assert.That(view.Fillet, Is.False);
        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGPrepBoardWindow>().Single();
            window.StartWork(view, WGBoardWork.Knead);
            Assert.That(window.Working, Is.InstanceOf<WGKneadMinigame>());
            window.StartWork(view, WGBoardWork.Roll);
            Assert.That(window.Working, Is.InstanceOf<WGRollMinigame>());
        });

        // Kneaded well, it is cared for, and can't be kneaded again.
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardWorkMessage(SEntMan.GetNetEntity(dough), WGBoardWork.Knead, 1f));
        Assert.That(Cooking.CareOf(dough), Is.EqualTo(1f), "Kneading added no care.");
        Assert.That(BoardState(board).Items.Single().Works, Is.EquivalentTo(new[] { WGBoardWork.Roll }), "Kneaded dough can be kneaded again.");
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardWorkMessage(SEntMan.GetNetEntity(dough), WGBoardWork.Knead, 1f));
        Assert.That(Cooking.CareOf(dough), Is.EqualTo(1f));

        // Rolling needs a pin in hand; with one, the dough becomes flat dough and keeps its care.
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardWorkMessage(SEntMan.GetNetEntity(dough), WGBoardWork.Roll, 0.5f));
        Assert.That(OnBoard(board).Select(Proto), Is.EqualTo(new[] { "FoodDough" }), "It rolled out with no rolling pin.");
        await PlaceInHands("WGCookRollingPin");
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardWorkMessage(SEntMan.GetNetEntity(dough), WGBoardWork.Roll, 0.5f));
        var flat = OnBoard(board).Single();
        Assert.That(Proto(flat), Is.EqualTo("FoodDoughFlat"), "The dough didn't roll out flat.");
        Assert.That(Cooking.CareOf(flat), Is.EqualTo(1.5f), "Rolled dough lost the care that went into it.");
    }

    [Test]
    public async Task KneadedDoughBakesFinerAloneAndInADish()
    {
        await SpawnTarget("WGPrepBoard");
        var board = SEntMan.GetEntity(Target!.Value);
        var boardEnt = (board, SEntMan.GetComponent<WGPrepBoardComponent>(board));

        // Kneaded dough baked as it is: a finer loaf.
        await InteractUsing("FoodDough");
        var dough = OnBoard(board).Single();
        await Server.WaitAssertion(() => Assert.That(Cooking.WorkItem(boardEnt, dough, SPlayer, WGBoardWork.Knead, 0.9f), Is.True));
        var loaf = await Bake(dough, 40);
        Assert.That(Proto(loaf), Is.EqualTo("FoodBreadPlain"));
        Assert.That(SEntMan.GetComponent<WGProduceQualityComponent>(loaf).Quality, Is.EqualTo(WGCropQuality.Silver), "Kneaded dough baked no finer.");

        // Kneaded dough put together into a pie: the care goes on into the dish, and shows when it is baked.
        await InteractUsing("FoodDough");
        var second = OnBoard(board).Single();
        await Server.WaitAssertion(() => Assert.That(Cooking.WorkItem(boardEnt, second, SPlayer, WGBoardWork.Knead, 0.9f), Is.True));
        for (var i = 0; i < 3; i++)
            await InteractUsing("WGFoodStrawberry");
        EntityUid? raw = null;
        await Server.WaitPost(() => raw = Cooking.Assemble(boardEnt, SPlayer));
        Assert.That(raw, Is.Not.Null);
        Assert.That(Proto(raw!.Value), Is.EqualTo("WGRawStrawberryPie"));
        Assert.That(Cooking.CareOf(raw.Value), Is.EqualTo(0.9f).Within(0.001f), "The dish forgot the kneading that went into its dough.");
        var pie = await Bake(raw.Value, 65);
        Assert.That(Proto(pie), Is.EqualTo("WGFoodStrawberryPie"));
        Assert.That(SEntMan.GetComponent<WGProduceQualityComponent>(pie).Quality, Is.EqualTo(WGCropQuality.Silver), "A pie of kneaded dough baked no finer.");

        // Dough nobody worked bakes as it always did.
        await InteractUsing("FoodDough");
        var plain = await Bake(OnBoard(board).Single(), 50);
        Assert.That(Proto(plain), Is.EqualTo("FoodBreadPlain"));
        Assert.That(SEntMan.HasComponent<WGProduceQualityComponent>(plain), Is.False, "Plain dough baked finer on its own.");
    }

    [Test]
    public async Task WhiskingBatterAndFilletingFish()
    {
        await SpawnTarget("WGPrepBoard");
        var board = SEntMan.GetEntity(Target!.Value);
        var boardEnt = (board, SEntMan.GetComponent<WGPrepBoardComponent>(board));

        // Pancake batter is poured ingredients alone: an unbaked dish that can be whisked, once.
        foreach (var id in new[] { "ReagentContainerFlour", "DrinkMilkCarton", "FoodEgg" })
            await InteractUsing(id);
        EntityUid? batter = null;
        await Server.WaitPost(() => batter = Cooking.Assemble(boardEnt, SPlayer, "RecipePancake", true));
        Assert.That(batter, Is.Not.Null, "The batter didn't come together.");
        await Interact();
        var view = BoardState(board).Items.Single(i => i.Entity == SEntMan.GetNetEntity(batter!.Value));
        Assert.That(view.Works, Is.EquivalentTo(new[] { WGBoardWork.Whisk }), "Batter isn't offered whisking.");
        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGPrepBoardWindow>().Single();
            window.StartWork(view, WGBoardWork.Whisk);
            Assert.That(window.Working, Is.InstanceOf<WGWhiskMinigame>());
        });
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardWorkMessage(SEntMan.GetNetEntity(batter!.Value), WGBoardWork.Whisk, 0.8f));
        Assert.That(Cooking.CareOf(batter.Value), Is.EqualTo(0.8f).Within(0.001f), "Whisking added no care.");
        Assert.That(Cooking.WorksFor(batter.Value), Is.Empty, "Whisked batter can be whisked again.");

        // A fish's first cut is a fillet, in its own minigame; a potato's is a plain chop.
        await Server.WaitPost(() =>
        {
            foreach (var item in OnBoard(board))
                SEntMan.DeleteEntity(item);
        });
        await InteractUsing("WGFishCarp");
        await InteractUsing("FoodPotato");
        var items = BoardState(board).Items;
        var fish = items.Single(i => i.Prototype == "WGFishCarp");
        Assert.That(fish.Fillet, Is.True, "A fish isn't filleted.");
        Assert.That(items.Single(i => i.Prototype == "FoodPotato").Fillet, Is.False);
        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGPrepBoardWindow>().Single();
            window.StartChop(fish, CEntMan);
            Assert.That(window.Working, Is.InstanceOf<WGFilletMinigame>(), "The fish opened the chopping game, not the filleting.");
        });

        // The fillet's score goes in as the cut's: a clean one gives both fillets.
        await PlaceInHands("KitchenKnife");
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardChopMessage(fish.Entity, 1f));
        Assert.That(OnBoard(board).Count(e => Proto(e) == "WGFoodFishFillet"), Is.EqualTo(2));
    }

    [Test]
    public async Task SteepingTheKettle()
    {
        await SpawnTarget("KitchenElectricRange");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var hearthEnt = (hearth, SEntMan.GetComponent<WGHearthComponent>(hearth));
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var kettle = SEntMan.GetEntity(await PlaceInHands("WGCookKettle"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
            Assert.That(solutions.TryGetSolution(kettle, "pot", out var soln), Is.True);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(100));
        });

        await Interact();
        // A moment for the range to count as powered.
        await RunSeconds(1);
        Assert.That(Cooking.SteepState(hearthEnt), Is.EqualTo(WGHearthMind.NothingCooking), "An empty kettle can be steeped.");
        await RunSeconds(25);
        await InteractUsing("LeavesTea");
        var pot = SEntMan.GetComponent<WGPotComponent>(kettle);
        Assert.That(pot.Jobs, Has.Count.EqualTo(1), "The leaves didn't go in the boiling kettle.");
        Assert.That(Cooking.SteepState(hearthEnt), Is.EqualTo(WGHearthMind.Ready));

        // The hearth window shows the kettle and what is steeping, and opens the steeping game.
        await Server.WaitPost(() => SEntMan.System<UserInterfaceSystem>().OpenUi(hearth, WGHearthUiKey.Key, SPlayer));
        await RunTicks(40);
        Assert.That(SEntMan.System<UserInterfaceSystem>().TryGetUiState<WGHearthState>(hearth, WGHearthUiKey.Key, out var state), Is.True);
        Assert.That(state!.Kettle, Is.True);
        Assert.That(state.Steeping, Has.Count.EqualTo(1));
        Assert.That(state.Steep, Is.EqualTo(WGHearthMind.Ready));
        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGHearthWindow>().Single();
            window.StartSteeping();
            Assert.That(window.Playing, Is.InstanceOf<WGSteepMinigame>());
        });

        // Dunked in good time: it draws faster by a fifth of its fifteen seconds, one round is all it takes for now,
        // and the brew is a quarter bigger.
        var before = pot.Jobs[0].Left;
        await SendBui(WGHearthUiKey.Key, new WGKettleSteepMessage(1f));
        Assert.That(before - pot.Jobs[0].Left, Is.InRange(3f, 4.5f), "Steeping didn't speed the brew by its share.");
        Assert.That(Cooking.SteepState(hearthEnt), Is.EqualTo(WGHearthMind.TooSoon));
        await RunSeconds(15);
        Assert.That(solutions.TryGetSolution(kettle, "pot", out _, out var brew), Is.True);
        Assert.That(brew!.GetTotalPrototypeQuantity("WGTeaGreen"), Is.EqualTo(FixedPoint2.New(37.5f)), "A well-steeped kettle brewed no more.");
    }

    [Test]
    public async Task GrindingFromTheMillAndPlatingOnThePlatter()
    {
        // An omelette on the table, a pepper mill in the hand.
        await SpawnTarget("WGFoodOmelette");
        var dish = SEntMan.GetEntity(Target!.Value);
        var meal = SEntMan.GetComponent<WGMealComponent>(dish);
        var strength = meal.Strength;
        var traits = meal.Traits.Count;
        var mill = await PlaceInHands("WGCookPeppermill");
        await Interact();

        // The mill doesn't season at a touch: it opens its grinding game over the dish.
        Assert.That(meal.Seasonings, Is.Empty, "The mill seasoned the dish with no grinding.");
        var dishNet = Target;
        Target = mill;
        await RunTicks(15);
        Assert.That(TryGetBui(WGMillUiKey.Key, out var bui), Is.True, "The mill's window didn't open.");
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(((WGGarnishBoundUserInterface) bui!).Playing, Is.InstanceOf<WGGrindMinigame>()));
        await SendBui(WGMillUiKey.Key, new WGMillGrindMessage(1f));
        Target = dishNet;

        // Freshly ground pepper is pepper, and then as much again for the grinding; it takes a unit from the mill.
        Assert.That(meal.Seasonings, Is.EqualTo(new[] { "WGSeasonPepper" }), "The grinding seasoned nothing.");
        var bonus = Server.ProtoMan.Index<WGSeasoningPrototype>("WGSeasonPepper").Bonus;
        var plain = meal.Traits.Count > traits ? bonus : bonus * 2f;
        Assert.That(meal.Strength, Is.EqualTo(strength + plain + bonus).Within(0.001f), "Fresh grinding added nothing to the seasoning.");
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(SEntMan.GetEntity(mill), "mill", out _, out var pepper), Is.True);
        Assert.That(pepper!.GetTotalPrototypeQuantity("Blackpepper"), Is.EqualTo(FixedPoint2.New(19)));

        // A platter in the hand, used on the dish, opens the plating game; plated, the dish says so and can't be plated twice.
        var platter = await PlaceInHands("WGCookPlatter");
        await Interact();
        Target = platter;
        await RunTicks(15);
        Assert.That(TryGetBui(WGPlatterUiKey.Key, out var plating), Is.True, "The platter's window didn't open.");
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(((WGGarnishBoundUserInterface) plating!).Playing, Is.InstanceOf<WGPlateMinigame>()));
        await SendBui(WGPlatterUiKey.Key, new WGPlatterPlateMessage(0.9f));
        Target = dishNet;
        Assert.That(meal.Plated, Is.EqualTo(0.9f).Within(0.001f), "The dish wasn't plated.");
        await Interact();
        Target = platter;
        Assert.That(TryGetBui(WGPlatterUiKey.Key, out _, shouldSucceed: false), Is.False, "A plated dish opened the plating game again.");
        Target = dishNet;
    }
}
