using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Cooking;
using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Kitchen;
using Content.Shared.Nutrition.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>
/// What the hearth and the finishing touches refuse, through the real windows: a stir over a cold hearth, a score that
/// is no number, and a second cook at a platter already in use.
/// </summary>
public sealed class MinigameGuardsTest : InteractionTest
{
    [Test]
    public async Task AStirCountsOnlyOverALitHearth()
    {
        await SpawnTarget("KitchenElectricRange");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var hearthEnt = (hearth, SEntMan.GetComponent<WGHearthComponent>(hearth));
        var cooking = SEntMan.System<WGCookingSystem>();
        var ui = SEntMan.System<UserInterfaceSystem>();
        var power = SEntMan.System<SharedPowerReceiverSystem>();
        var pot = SEntMan.GetEntity(await PlaceInHands("WGCookPot"));
        await Server.WaitPost(() =>
        {
            power.SetNeedsPower(hearth, false);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(pot, "pot", out var soln), Is.True);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(200));
        });

        await Interact();
        await RunSeconds(25);

        // A bisque is two of the same: the first waits, and the second joins it into one stew. Each opens the window.
        var comp = SEntMan.GetComponent<WGPotComponent>(pot);
        await InteractUsing("WGFoodShellfishMeat");
        Assert.That(comp.Jobs, Has.Count.EqualTo(1), "The shellfish didn't go in the boiling pot.");
        await RunTicks(15);
        Assert.That(ui.IsUiOpen(hearth, WGHearthUiKey.Key, SPlayer), Is.True, "The hearth window didn't open over the pot.");
        await Server.WaitPost(() => ui.CloseUi(hearth, WGHearthUiKey.Key, SPlayer));
        await RunTicks(15);
        await InteractUsing("WGFoodShellfishMeat");
        Assert.That(comp.Jobs.Select(j => j.Recipe), Is.EqualTo(new[] { "WGStewSeafoodBisque" }), "The two didn't join into a bisque.");
        await RunTicks(15);
        Assert.That(ui.IsUiOpen(hearth, WGHearthUiKey.Key, SPlayer), Is.True, "The ingredient that made the stew didn't open the hearth window.");

        // The fire dies while the stirring game is on screen: the stir that comes in does nothing, and isn't used up.
        await Server.WaitPost(() => power.SetNeedsPower(hearth, true));
        await RunSeconds(1);
        Assert.That(cooking.StirState(hearthEnt), Is.EqualTo(WGHearthMind.Cold));
        var before = comp.Jobs[0].Left;
        await SendBui(WGHearthUiKey.Key, new WGStirMessage(1f));
        Assert.That(comp.Jobs[0].Left, Is.EqualTo(before), "A stir over a cold hearth sped the stew.");
        Assert.That(comp.Stirred, Is.Zero, "A stir over a cold hearth counted toward a bigger pot.");

        // Lit again, a score that is no number counts as the worst stir there is, not as a finished stew.
        await Server.WaitPost(() => power.SetNeedsPower(hearth, false));
        await RunSeconds(1);
        Assert.That(cooking.StirState(hearthEnt), Is.EqualTo(WGHearthMind.Ready), "The cold stir used the pot's stir up.");
        before = comp.Jobs[0].Left;
        await SendBui(WGHearthUiKey.Key, new WGStirMessage(float.NaN));
        Assert.That(comp.Jobs, Has.Count.EqualTo(1), "A stir with no score finished the stew.");
        // The stew goes on simmering by itself while the message is on its way: a second or two, and no more.
        Assert.That(comp.Jobs[0].Left, Is.InRange(before - 2f, before), "A stir with no score changed the stew.");
        Assert.That(comp.Stirred, Is.Zero);
    }

    [Test]
    public async Task APlatterServesOneCookAtATime()
    {
        // The player starts plating an omelette on a platter.
        await SpawnTarget("WGFoodOmelette");
        var first = SEntMan.GetEntity(Target!.Value);
        var platter = await PlaceInHands("WGCookPlatter");
        var platterUid = SEntMan.GetEntity(platter);
        await Interact();
        await RunTicks(15);
        var comp = SEntMan.GetComponent<WGPlatterComponent>(platterUid);
        Assert.That(comp.Dish, Is.EqualTo(first));

        // Someone else brings their own dish to the same platter: they are told to wait, and the platter keeps the first.
        EntityUid second = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var other = SEntMan.SpawnAttachedTo("MobHuman", coords);
            second = SEntMan.SpawnAttachedTo("WGFoodOmelette", coords);
            SEntMan.EventBus.RaiseLocalEvent(platterUid, new InteractUsingEvent(other, second, platterUid, coords));
        });
        Assert.That(comp.Dish, Is.EqualTo(first), "A second cook took the platter over.");

        // The player's round lands on the player's dish.
        Target = platter;
        await SendBui(WGPlatterUiKey.Key, new WGPlatterPlateMessage(0.9f));
        Assert.That(SEntMan.GetComponent<WGMealComponent>(first).Plated, Is.EqualTo(0.9f).Within(0.001f), "The first dish wasn't plated.");
        Assert.That(SEntMan.GetComponent<WGMealComponent>(second).Plated, Is.Zero, "The score landed on the second cook's dish.");
    }
}

/// <summary>The same kind of guard where no window is needed: bad scores, trash from a board in the hand, and an oven shared with the crew's chef.</summary>
[TestFixture]
public sealed class CookingGuardsTest
{
    [Test]
    public async Task AScoreThatIsNoNumberCountsForNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(WGCookingSystem.Score(float.NaN), Is.Zero);
            Assert.That(WGCookingSystem.Score(float.PositiveInfinity), Is.EqualTo(1f));
            Assert.That(WGCookingSystem.Score(float.NegativeInfinity), Is.Zero);
            Assert.That(WGCookingSystem.Score(0.5f), Is.EqualTo(0.5f));

            var cooking = entMan.System<WGCookingSystem>();
            var cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            // Kneading with no score is kneading badly: the dough is worked, with no care added.
            var board = entMan.SpawnAttachedTo("WGPrepBoard", map.GridCoords);
            var dough = entMan.SpawnAttachedTo("FoodDough", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(board, new InteractUsingEvent(cook, dough, board, map.GridCoords));
            Assert.That(cooking.WorkItem((board, entMan.GetComponent<WGPrepBoardComponent>(board)), dough, cook, WGBoardWork.Knead, float.NaN), Is.True);
            Assert.That(cooking.CareOf(dough), Is.Zero);

            // Plating with no score is the clumsiest plate there is.
            var dish = entMan.SpawnAttachedTo("WGFoodOmelette", map.GridCoords);
            var meal = entMan.GetComponent<WGMealComponent>(dish);
            entMan.System<WGMealSystem>().Plate((dish, meal), cook, float.NaN);
            Assert.That(meal.Plated, Is.EqualTo(0.1f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Hearty meal fed to something with no hunger of its own does nothing for it, and logs nothing; an error log fails the test.</summary>
    [Test]
    public async Task AHeartyMealOnWhatNeverHungersIsQuiet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ticks = server.ResolveDependency<IGameTiming>().TickRate;

        await server.WaitPost(() =>
        {
            var pet = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.RemoveComponent<HungerComponent>(pet);
            entMan.System<WGMealSystem>().Give(pet, new List<WGMealTrait> { WGMealTrait.Hearty }, 1f, 1f, false);
        });
        await pair.RunTicksSync(12 * ticks);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrashFromABoardInTheHandFallsBesideTheCook()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var cooking = entMan.System<WGCookingSystem>();
            var cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var board = entMan.SpawnAttachedTo("WGCuttingBoard", map.GridCoords);
            foreach (var id in new[] { "ReagentContainerFlour", "DrinkMilkCarton", "FoodEgg" })
            {
                var item = entMan.SpawnAttachedTo(id, map.GridCoords);
                entMan.EventBus.RaiseLocalEvent(board, new InteractUsingEvent(cook, item, board, map.GridCoords));
            }

            // The folding board is put together on while it is held.
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(cook, board), Is.True, "The cook couldn't pick the folding board up.");
            var batter = cooking.Assemble((board, entMan.GetComponent<WGPrepBoardComponent>(board)), cook, "RecipePancake", true);
            Assert.That(batter, Is.Not.Null, "The batter didn't come together on a held board.");

            // The egg's shell lies on the floor: not stuck to the cook, and in no container.
            var shells = new List<EntityUid>();
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "Eggshells")
                    shells.Add(uid);
            }

            Assert.That(shells, Has.Count.EqualTo(1), "The egg left no shell.");
            Assert.That(entMan.GetComponent<TransformComponent>(shells[0]).ParentUid, Is.Not.EqualTo(cook), "The eggshell is stuck to the cook.");
            Assert.That(containers.IsEntityInContainer(shells[0]), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheChefTakesOnlyHisOwnDishOutOfTheOven()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var containers = entMan.System<SharedContainerSystem>();
        var cooking = entMan.System<WGCookingSystem>();
        var recipe = server.ProtoMan.Index<FoodRecipePrototype>("RecipeBread");
        var ticks = server.ResolveDependency<IGameTiming>().TickRate;
        EntityUid range = default, chef = default, other = default;

        string Proto(EntityUid uid) => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";
        EntityUid[] Oven() => containers.GetContainer(range, WGHearthComponent.Oven).ContainedEntities.ToArray();

        // Someone else slides their own dough into the oven beside the chef's dish.
        EntityUid SlideIn()
        {
            var dough = entMan.SpawnAttachedTo("FoodDough", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(range, new InteractUsingEvent(other, dough, range, map.GridCoords));
            Assert.That(Oven(), Does.Contain(dough), "The oven didn't take a second cook's dough.");
            return dough;
        }

        await server.WaitPost(() =>
        {
            range = entMan.SpawnAttachedTo("KitchenElectricRange", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(range, false);
            chef = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(ticks);

        // Given up before it has baked: his unbaked dish comes out, the other cook's dough stays in.
        await server.WaitAssertion(() =>
        {
            var unbaked = cooking.BakeFrom(range, recipe, new[] { entMan.SpawnAttachedTo("FoodDough", map.GridCoords) }, chef);
            Assert.That(unbaked, Is.Not.Null, "The lit, empty oven didn't take the chef's dish.");
            var theirs = SlideIn();
            cooking.TakeFromOven(range, chef, bakedOnly: true);
            Assert.That(Oven(), Does.Contain(unbaked!.Value), "Asked for what has baked, the chef took his unbaked dish out.");
            cooking.TakeFromOven(range, chef);
            Assert.That(Oven(), Is.EqualTo(new[] { theirs }), "The chef emptied the whole oven.");
            Assert.That(containers.IsEntityInContainer(unbaked!.Value), Is.False, "The chef's dish is still in the oven.");
            Assert.That(entMan.HasComponent<WGBakedForComponent>(unbaked.Value), Is.False);
            entMan.DeleteEntity(unbaked.Value);
            entMan.DeleteEntity(theirs);
        });

        // Baked through: tending with a score that is no number doesn't finish it, and what it bakes into is still his.
        float seconds = 0;
        await server.WaitAssertion(() =>
        {
            var unbaked = cooking.BakeFrom(range, recipe, new[] { entMan.SpawnAttachedTo("FoodDough", map.GridCoords) }, chef);
            Assert.That(unbaked, Is.Not.Null);
            Assert.That(cooking.Tend((range, entMan.GetComponent<WGHearthComponent>(range)), chef, float.NaN), Is.True);
            seconds = cooking.BakeSeconds(range, recipe);
            var heat = entMan.GetComponent<WGHeatingComponent>(unbaked!.Value).Heat;
            Assert.That(float.IsFinite(heat) && heat < seconds, Is.True, $"A tending with no score left the dish at {heat} of {seconds}.");
        });
        await pair.RunTicksSync((int) ((seconds + 3f) * ticks));
        await server.WaitAssertion(() => Assert.That(Oven().Select(Proto), Is.EqualTo(new[] { "FoodBreadPlain" }), "The chef's dish didn't bake."));

        // He may be asleep or called away: his loaf keeps in the oven well past where anyone else's would have burned.
        await pair.RunTicksSync(75 * ticks);

        await server.WaitAssertion(() =>
        {
            Assert.That(Oven().Select(Proto), Is.EqualTo(new[] { "FoodBreadPlain" }), "The chef's loaf burned waiting for him.");
            var bread = Oven()[0];
            var theirs = SlideIn();
            cooking.TakeFromOven(range, chef, bakedOnly: true);
            Assert.That(Oven(), Is.EqualTo(new[] { theirs }), "The chef took the other cook's dough out with his loaf.");
            Assert.That(containers.IsEntityInContainer(bread), Is.False, "The chef's loaf is still in the oven.");
        });

        await pair.CleanReturnAsync();
    }
}
