using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Cooking;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Cooking;
using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Power.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>Chops and stirs through the real windows, as a player's client sends them.</summary>
public sealed class KitchenUiTest : InteractionTest
{
    private List<string> BoardIds(EntityUid board)
    {
        return SEntMan.System<SharedContainerSystem>().GetContainer(board, WGPrepBoardComponent.Contents).ContainedEntities
            .Select(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID ?? "").ToList();
    }

    [Test]
    public async Task ChopPotatoThroughTheWindow()
    {
        await SpawnTarget("WGPrepBoard");
        var board = SEntMan.GetEntity(Target!.Value);
        await InteractUsing("FoodPotato");
        Assert.That(BoardIds(board), Does.Contain("FoodPotato"), "The potato didn't go on the board.");

        await PlaceInHands("KitchenKnife");
        await Interact();
        var potato = SEntMan.System<SharedContainerSystem>().GetContainer(board, WGPrepBoardComponent.Contents).ContainedEntities[0];
        await SendBui(WGPrepBoardUiKey.Key, new WGPrepBoardChopMessage(SEntMan.GetNetEntity(potato), 1f));

        Assert.That(BoardIds(board), Does.Not.Contain("FoodPotato"), "The potato wasn't chopped.");
        Assert.That(BoardIds(board).Count(i => i == "WGFoodPotatoSliced"), Is.EqualTo(2));
    }

    [Test]
    public async Task StirThroughTheWindow()
    {
        await SpawnTarget("KitchenElectricRange");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var pot = SEntMan.GetEntity(await PlaceInHands("WGCookPot"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
            Assert.That(SEntMan.GetComponent<TransformComponent>(hearth).Anchored, Is.True);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(pot, "pot", out var soln), Is.True);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(200));
        });

        await Interact();
        await RunSeconds(25);
        await InteractUsing("WGFoodPotatoSliced");
        var comp = SEntMan.GetComponent<WGPotComponent>(pot);
        Assert.That(comp.Jobs, Has.Count.EqualTo(1), "The potato didn't go in the boiling pot.");
        var before = comp.Jobs[0].Left;

        // Dropping it in opened the hearth's window, which shows the pot and what is stewing, and holds the stirring game.
        await RunTicks(40);
        Assert.That(TryGetBui(WGHearthUiKey.Key, out _), Is.True, "The hearth window didn't open over the pot.");
        var ui = SEntMan.System<UserInterfaceSystem>();
        Assert.That(ui.TryGetUiState<WGHearthState>(hearth, WGHearthUiKey.Key, out var state), Is.True);
        Assert.That(state!.Pot, Is.True);
        Assert.That(state.Kettle, Is.False);
        Assert.That(state.Stewing, Has.Count.EqualTo(1));
        Assert.That(state.Stir, Is.EqualTo(WGHearthMind.Ready));
        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGHearthWindow>().Single();
            window.StartStirring();
            Assert.That(window.Playing, Is.InstanceOf<WGStirMinigame>(), "The stirring minigame didn't open in the hearth window.");
        });

        // A potato soup is a long enough stew to take the most a stir gives; one stir is all the pot takes for now.
        await SendBui(WGHearthUiKey.Key, new WGStirMessage(1f));
        Assert.That(comp.Stirred, Is.EqualTo(1f), "The stir didn't count.");
        Assert.That(comp.Jobs[0].Left, Is.LessThan(before - 10f));
        Assert.That(SEntMan.System<WGCookingSystem>().StirState((hearth, SEntMan.GetComponent<WGHearthComponent>(hearth))),
            Is.EqualTo(WGHearthMind.TooSoon));
    }

    /// <summary>A round of minding takes a share of the job's own time off, so a quick job gains little and a long one the most.</summary>
    [Test]
    public async Task QuickJobsGainALittleLongOnesTheMost()
    {
        await SpawnTarget("WGCampStove");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var containers = SEntMan.System<SharedContainerSystem>();
        var cooking = SEntMan.System<WGCookingSystem>();
        await InteractUsing("WGCookPan");
        var pan = containers.GetContainer(hearth, WGHearthComponent.Hob).ContainedEntities[0];

        // Sliced onion fries in a moment; raw meat takes three times as long. One perfect round of flipping over both.
        await InteractUsing("WGFoodOnionSliced");
        await InteractUsing("FoodMeat");
        await RunSeconds(1);
        var frying = containers.GetContainer(pan, WGPanComponent.Contents).ContainedEntities.ToList();
        var onion = frying.Single(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "WGFoodOnionSliced");
        var meat = frying.Single(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "FoodMeat");
        var onionBefore = SEntMan.GetComponent<WGHeatingComponent>(onion).Heat;
        var meatBefore = SEntMan.GetComponent<WGHeatingComponent>(meat).Heat;
        await Server.WaitAssertion(() => Assert.That(cooking.Flip((hearth, SEntMan.GetComponent<WGHearthComponent>(hearth)), SPlayer, 1f), Is.True));

        Assert.That(SEntMan.EntityExists(onion), Is.True, "One round of flipping finished the onion outright.");
        Assert.That(SEntMan.GetComponent<WGHeatingComponent>(onion).Heat - onionBefore, Is.EqualTo(2f).Within(0.01f), "A ten-second fry didn't gain a fifth of itself.");
        Assert.That(SEntMan.GetComponent<WGHeatingComponent>(meat).Heat - meatBefore, Is.EqualTo(6f).Within(0.01f), "A thirty-second fry didn't gain a fifth of itself.");
    }
}
