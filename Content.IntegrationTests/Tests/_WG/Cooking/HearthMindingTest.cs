using System.Linq;
using Content.Client._WG.Cooking;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Cooking;
using Content.Server._WG.Farming;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.Farming;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>
/// The hearth window opens over what cooks, follows it, and its minigames (tending the oven, flipping the pan) bring
/// the food along faster and finer through the real window.
/// </summary>
public sealed class HearthMindingTest : InteractionTest
{
    private EntityUid[] Oven(EntityUid hearth)
    {
        return SEntMan.System<SharedContainerSystem>().GetContainer(hearth, WGHearthComponent.Oven).ContainedEntities.ToArray();
    }

    private EntityUid[] Pan(EntityUid hearth)
    {
        var containers = SEntMan.System<SharedContainerSystem>();
        var pan = containers.GetContainer(hearth, WGHearthComponent.Hob).ContainedEntities[0];
        return containers.GetContainer(pan, WGPanComponent.Contents).ContainedEntities.ToArray();
    }

    private string Proto(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";

    private WGHearthState State(EntityUid hearth)
    {
        Assert.That(SEntMan.System<UserInterfaceSystem>().TryGetUiState<WGHearthState>(hearth, WGHearthUiKey.Key, out var state), Is.True);
        return state!;
    }

    private WGHearthWindow Window()
    {
        return Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGHearthWindow>().Single();
    }

    [Test]
    public async Task TendingThroughTheWindowBakesFiner()
    {
        await SpawnTarget("KitchenElectricRange");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var cooking = SEntMan.System<WGCookingSystem>();
        await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false));

        // Sliding dough into the oven opens the hearth's window on the baker's screen.
        await InteractUsing("FoodDough");
        Assert.That(Oven(hearth).Select(Proto), Is.EqualTo(new[] { "FoodDough" }), "The dough didn't go in the oven.");
        await RunTicks(15);
        Assert.That(TryGetBui(WGHearthUiKey.Key, out _), Is.True, "The hearth window didn't open over the bake.");

        // The window follows the bake, and knows what it is becoming.
        await RunSeconds(3);
        var state = State(hearth);
        Assert.That(state.Lit, Is.True);
        Assert.That(state.Oven, Is.True);
        Assert.That(state.Pan, Is.False);
        Assert.That(state.Tend, Is.EqualTo(WGHearthMind.Ready));
        Assert.That(state.Flip, Is.EqualTo(WGHearthMind.NothingCooking));
        Assert.That(state.Baking, Has.Count.EqualTo(1));
        Assert.That(state.Baking[0].Stage, Is.EqualTo(WGHeatStage.Cooking));
        Assert.That(state.Baking[0].Cook, Is.GreaterThan(0f).And.LessThan(1f));
        Assert.That(state.Baking[0].Rate, Is.GreaterThan(0f));
        Assert.That(state.Baking[0].Becomes, Is.EqualTo("FoodBreadPlain"));

        // The real window on the client took the state, and opens the minigame.
        await Client.WaitAssertion(() =>
        {
            var window = Window();
            window.StartTending();
            Assert.That(window.Playing, Is.InstanceOf<WGBakeMinigame>(), "The heat-minding minigame didn't open.");
        });

        // A well-kept heat, as the minigame reports it: the bake jumps on, and one tending is all the oven takes for now.
        var dough = Oven(hearth)[0];
        var before = SEntMan.GetComponent<WGHeatingComponent>(dough).Heat;
        await SendBui(WGHearthUiKey.Key, new WGOvenTendMessage(1f));
        // A loaf bakes in thirty-five seconds, and a perfect tending takes a fifth of that off.
        Assert.That(SEntMan.GetComponent<WGHeatingComponent>(dough).Heat - before, Is.InRange(7f, 8.5f), "Tending didn't speed the bake by its share.");
        Assert.That(cooking.CareOf(dough), Is.EqualTo(1f));
        Assert.That(cooking.TendState((hearth, SEntMan.GetComponent<WGHearthComponent>(hearth))), Is.EqualTo(WGHearthMind.TooSoon));
        await SendBui(WGHearthUiKey.Key, new WGOvenTendMessage(1f));
        Assert.That(cooking.CareOf(dough), Is.EqualTo(1f), "A second tending straight away counted.");

        // The loaf comes out a grade finer, and the window says it is done.
        await RunSeconds(30);
        var bread = Oven(hearth).Single();
        Assert.That(Proto(bread), Is.EqualTo("FoodBreadPlain"), "The dough didn't bake.");
        Assert.That(SEntMan.GetComponent<WGProduceQualityComponent>(bread).Quality, Is.EqualTo(WGCropQuality.Silver), "A well-tended loaf wasn't finer.");
        state = State(hearth);
        Assert.That(state.Baking.Single().Stage, Is.EqualTo(WGHeatStage.Done));
        Assert.That(state.Tend, Is.EqualTo(WGHearthMind.NothingCooking));

        // Its Take out button hands the loaf over.
        await SendBui(WGHearthUiKey.Key, new WGHearthTakeMessage(SEntMan.GetNetEntity(bread)));
        Assert.That(Oven(hearth), Is.Empty, "The loaf is still in the oven.");
        Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(SPlayer, bread), Is.True, "The loaf isn't in the baker's hand.");
    }

    [Test]
    public async Task FlippingThroughTheWindowFriesFiner()
    {
        // The camp stove has a hob and no oven: the window shows the pan alone.
        await SpawnTarget("WGCampStove");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var cooking = SEntMan.System<WGCookingSystem>();
        var hearthEnt = (hearth, SEntMan.GetComponent<WGHearthComponent>(hearth));

        await InteractUsing("WGCookPan");
        Assert.That(cooking.FlipState(hearthEnt), Is.EqualTo(WGHearthMind.NothingCooking), "An empty pan can be flipped.");
        await InteractUsing("FoodMeat");
        Assert.That(Pan(hearth).Select(Proto), Is.EqualTo(new[] { "FoodMeat" }), "The meat didn't go in the pan.");
        await RunTicks(15);
        Assert.That(TryGetBui(WGHearthUiKey.Key, out _), Is.True, "The hearth window didn't open over the pan.");

        await RunSeconds(3);
        var state = State(hearth);
        Assert.That(state.Pan, Is.True);
        Assert.That(state.Oven, Is.False);
        Assert.That(state.Flip, Is.EqualTo(WGHearthMind.Ready));
        Assert.That(state.Frying.Single().Stage, Is.EqualTo(WGHeatStage.Cooking));
        Assert.That(state.Frying.Single().Becomes, Is.EqualTo("FoodMeatCooked"));

        await Client.WaitAssertion(() =>
        {
            var window = Window();
            window.StartFlipping();
            Assert.That(window.Playing, Is.InstanceOf<WGFlipMinigame>(), "The pan-flipping minigame didn't open.");
        });

        // A round of good tosses: the meat fries on, and the pan takes one round for now.
        var meat = Pan(hearth)[0];
        var before = SEntMan.GetComponent<WGHeatingComponent>(meat).Heat;
        await SendBui(WGHearthUiKey.Key, new WGPanFlipMessage(1f));
        // Raw meat fries in thirty seconds, and a perfect round of flipping takes a fifth of that off.
        Assert.That(SEntMan.GetComponent<WGHeatingComponent>(meat).Heat - before, Is.InRange(6f, 7.5f), "Flipping didn't speed the frying by its share.");
        Assert.That(cooking.CareOf(meat), Is.EqualTo(1f));
        Assert.That(cooking.FlipState(hearthEnt), Is.EqualTo(WGHearthMind.TooSoon));
        await SendBui(WGHearthUiKey.Key, new WGPanFlipMessage(1f));
        Assert.That(cooking.CareOf(meat), Is.EqualTo(1f), "A second round straight away counted.");

        // The steak comes out a grade finer; Take out lifts it from the pan.
        await RunSeconds(44);
        var steak = Pan(hearth).Single();
        Assert.That(Proto(steak), Is.EqualTo("FoodMeatCooked"), "The meat didn't fry.");
        Assert.That(SEntMan.GetComponent<WGProduceQualityComponent>(steak).Quality, Is.EqualTo(WGCropQuality.Silver), "A well-flipped steak wasn't finer.");
        await SendBui(WGHearthUiKey.Key, new WGHearthTakeMessage(SEntMan.GetNetEntity(steak)));
        Assert.That(Pan(hearth), Is.Empty, "The steak is still in the pan.");
        Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(SPlayer, steak), Is.True, "The steak isn't in the cook's hand.");
    }

    /// <summary>Every hearth declares the hearth window; one that doesn't would cook with nothing to watch it by.</summary>
    [Test]
    public async Task EveryHearthDeclaresItsWindow()
    {
        var factory = Server.ResolveDependency<IComponentFactory>();
        var ui = SEntMan.System<UserInterfaceSystem>();
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hearths = ProtoMan.EnumeratePrototypes<Robust.Shared.Prototypes.EntityPrototype>()
                .Where(p => !p.Abstract && p.TryGetComponent<WGHearthComponent>(out var hearth, factory) && (hearth.HasHob || hearth.OvenCapacity > 0))
                .Select(p => p.ID)
                .ToList();
            Assert.That(hearths, Does.Contain("WGHearthStove").And.Contain("KitchenMicrowave").And.Contain("KitchenElectricRange").And.Contain("WGCampStove"));

            var without = hearths.Where(id => !ui.HasUi(SEntMan.SpawnEntity(id, map.GridCoords), WGHearthUiKey.Key)).ToList();
            Assert.That(without, Is.Empty, $"Hearths with no hearth window: {string.Join(", ", without)}");
        });
    }

    /// <summary>Every kind of oven gets the window: the wood stove, and the microwave that has no window of its own left.</summary>
    [Test]
    [TestCase("KitchenMicrowave")]
    [TestCase("WGHearthStove")]
    public async Task EveryOvenHasTheWindow(string oven)
    {
        await SpawnTarget(oven);
        var hearth = SEntMan.GetEntity(Target!.Value);
        await Server.WaitPost(() =>
        {
            if (SEntMan.HasComponent<Content.Server._WG.Bonfires.WGBonfireFuelComponent>(hearth))
                WGHearthFire.Light(SEntMan, hearth);
            else
                SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
        });

        await InteractUsing("FoodDough");
        Assert.That(Oven(hearth).Select(Proto), Is.EqualTo(new[] { "FoodDough" }), $"The dough didn't go in the {oven}.");
        await RunTicks(15);
        Assert.That(TryGetBui(WGHearthUiKey.Key, out _), Is.True, $"The hearth window didn't open over the {oven}.");

        await RunSeconds(3);
        await Client.WaitAssertion(() => Assert.That(Window(), Is.Not.Null));
        await SendBui(WGHearthUiKey.Key, new WGOvenTendMessage(0.5f));
        Assert.That(SEntMan.System<WGCookingSystem>().CareOf(Oven(hearth)[0]), Is.EqualTo(0.5f), $"Tending the {oven} didn't count.");
    }

    [Test]
    public async Task LeftInItSmokesThenBurns()
    {
        await SpawnTarget("KitchenElectricRange");
        var hearth = SEntMan.GetEntity(Target!.Value);

        // A cold oven can't be tended, and nothing in it moves.
        await InteractUsing("FoodBreadPlain");
        await RunSeconds(2);
        var state = State(hearth);
        Assert.That(state.Lit, Is.False);
        Assert.That(state.Tend, Is.EqualTo(WGHearthMind.Cold));
        Assert.That(state.Baking.Single().Rate, Is.EqualTo(0f));

        // Lit, a finished loaf sits safe a while, then smokes, then burns, and the window shows each.
        await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false));
        await RunSeconds(5);
        state = State(hearth);
        Assert.That(state.Baking.Single().Stage, Is.EqualTo(WGHeatStage.Done));
        Assert.That(state.Baking.Single().Cook, Is.InRange(1f, 2f));

        await RunSeconds(35);
        state = State(hearth);
        Assert.That(state.Baking.Single().Stage, Is.EqualTo(WGHeatStage.Smoking));
        Assert.That(state.Baking.Single().Cook, Is.InRange(2f, 3f));

        await RunSeconds(30);
        Assert.That(State(hearth).Baking.Single().Stage, Is.EqualTo(WGHeatStage.Burned));
    }
}
