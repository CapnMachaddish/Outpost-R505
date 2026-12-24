#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Cooking;
using Content.Shared._WG.Cooking;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceMoth;

/// <summary>The hearth window shows a coat that stopped cooking as paused, and as cooking again once it is empty.</summary>
public sealed class ClothPausesTest : InteractionTest
{
    [Test]
    public async Task WindowShowsAFullCoatPaused()
    {
        await SpawnTarget("KitchenElectricRange");
        var hearth = SEntMan.GetEntity(Target!.Value);
        var containers = SEntMan.System<SharedContainerSystem>();
        await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false));
        await InteractUsing("ClothingOuterWinterCoat");
        await RunSeconds(4);

        WGHeatItemView Coat()
        {
            Assert.That(SEntMan.System<UserInterfaceSystem>().TryGetUiState<WGHearthState>(hearth, WGHearthUiKey.Key, out var state), Is.True);
            Assert.That(state!.Baking, Has.Count.EqualTo(1), "The coat isn't in the oven.");
            return state.Baking[0];
        }

        Assert.That(Coat().Stage, Is.EqualTo(WGHeatStage.Cooking));

        EntityUid egg = default;
        BaseContainer pocket = default!;
        await Server.WaitAssertion(() =>
        {
            var coat = containers.GetContainer(hearth, WGHearthComponent.Oven).ContainedEntities[0];
            pocket = containers.GetContainer(coat, "storagebase");
            egg = SEntMan.SpawnAtPosition("FoodEgg", SEntMan.GetComponent<TransformComponent>(hearth).Coordinates);
            Assert.That(containers.Insert(egg, pocket, force: true), Is.True, "Precondition: nothing in the pocket.");
        });
        await RunSeconds(2);

        var paused = Coat();
        Assert.That(paused.Stage, Is.EqualTo(WGHeatStage.Paused));
        Assert.That(paused.Rate, Is.Zero, "The bar runs on.");
        Assert.That(paused.Cook, Is.GreaterThan(0f), "The pause threw away what was cooked.");
        await RunSeconds(3);
        Assert.That(Coat().Cook, Is.EqualTo(paused.Cook).Within(0.001f), "A paused coat cooked on.");

        // Taken out of the pocket, it would land in the oven beside the coat.
        await Server.WaitPost(() => SEntMan.DeleteEntity(egg));
        await RunSeconds(2);
        Assert.That(Coat().Stage, Is.EqualTo(WGHeatStage.Cooking));
        Assert.That(Coat().Cook, Is.GreaterThan(paused.Cook));
    }
}
