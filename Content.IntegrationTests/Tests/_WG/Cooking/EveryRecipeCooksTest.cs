using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>Every kitchen recipe the board offers is laid out, put together and cooked the way a player does it.</summary>
[TestFixture]
public sealed class EveryRecipeCooksTest
{
    private const int BoardTypes = (int) (MicrowaveRecipeType.Assembler | MicrowaveRecipeType.Oven | MicrowaveRecipeType.Microwave);

    /// <summary>What each reagent is carried to the board in, one vessel for each.</summary>
    private const string Vessel = "LargeBeaker";

    [Test]
    public async Task EveryKitchenRecipeCooksByHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protos = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var containers = entMan.System<SharedContainerSystem>();
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var power = entMan.System<SharedPowerReceiverSystem>();
        var cooking = entMan.System<WGCookingSystem>();
        var map = await pair.CreateTestMap();

        var failures = new List<string>();
        // A dish on the heat: the recipe, where it cooks, and what it should come out as.
        var onHeat = new List<(FoodRecipePrototype Recipe, EntityUid Holder, string Container, string Where)>();
        EntityUid cook = default;

        string Proto(EntityUid uid) => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";

        // The hearth that bakes a secret recipe is the one that provides it.
        var providers = new Dictionary<string, string>();
        foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<FoodRecipeProviderComponent>(out var provider, factory)
                || !proto.TryComp<WGHearthComponent>(out var hearthComp, factory) || hearthComp.OvenCapacity <= 0)
                continue;
            foreach (var id in provider.ProvidedRecipes)
                providers.TryAdd(id, proto.ID);
        }

        var recipes = protos.EnumeratePrototypes<FoodRecipePrototype>()
            .Where(r => (r.RecipeType & BoardTypes) != 0)
            .OrderBy(r => r.ID)
            .ToList();

        // Each recipe gets a tile of its own along one strip of floor, out of reach of every other recipe's hearth and
        // the secrets it provides. The strip is unbroken: a grid with gaps in it splits apart.
        var mapSys = entMan.System<SharedMapSystem>();
        var laid = 0;
        EntityCoordinates Spot(int index)
        {
            for (; laid <= index * 4; laid++)
                mapSys.SetTile(map.Grid, new Vector2i(laid, 0), map.Tile.Tile);
            return new EntityCoordinates(map.Grid, index * 4 + 0.5f, 0.5f);
        }

        // What of ours stands in for a kitchen ingredient or kitchen ware: the kitchen's prototype, and what does for it.
        var standIns = new Dictionary<string, string>();
        foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<WGStandInComponent>(out var stand, factory))
                continue;
            foreach (var other in stand.For)
                standIns.TryAdd(other, proto.ID);
        }

        // Lays a recipe out on a fresh board beside its hearth and puts it together; null if it didn't come out.
        // With stand-ins, kitchen ware is swapped for the cookware that does for it.
        EntityUid? Prepare(FoodRecipePrototype recipe, EntityCoordinates spot, out EntityUid board, bool withStandIns = false)
        {
            board = entMan.SpawnAttachedTo("WGPrepBoard", spot);
            var contents = containers.GetContainer(board, WGPrepBoardComponent.Contents);
            foreach (var (solid, count) in recipe.IngredientsSolids)
            {
                var id = withStandIns ? standIns.GetValueOrDefault(solid, solid) : solid;
                for (var i = 0; i < count.Int(); i++)
                {
                    var item = entMan.SpawnAttachedTo(id, map.GridCoords);
                    entMan.EventBus.RaiseLocalEvent(board, new InteractUsingEvent(cook, item, board, map.GridCoords));
                    if (contents.Contains(item))
                        continue;
                    failures.Add($"{recipe.ID}: the board didn't take {id} ({contents.ContainedEntities.Count} on it).");
                    return null;
                }
            }

            foreach (var (reagent, amount) in recipe.IngredientsReagents)
            {
                var vessel = entMan.SpawnAttachedTo(Vessel, map.GridCoords);
                if (!solutions.TryGetRefillableSolution(vessel, out var soln, out _) || !solutions.TryAddReagent(soln.Value, reagent, amount))
                {
                    failures.Add($"{recipe.ID}: couldn't fill a vessel with {amount} {reagent}.");
                    return null;
                }

                entMan.EventBus.RaiseLocalEvent(board, new InteractUsingEvent(cook, vessel, board, map.GridCoords));
                if (contents.Contains(vessel))
                    continue;
                failures.Add($"{recipe.ID}: the board didn't take a vessel of {reagent} ({contents.ContainedEntities.Count} on it).");
                return null;
            }

            // Two fish fillets are also the board's own sashimi, so a stand-in's dish is asked for by name, as the window does.
            var made = cooking.Assemble((board, entMan.GetComponent<WGPrepBoardComponent>(board)), cook,
                withStandIns ? recipe.ID : null, withStandIns);
            if (made == null)
                failures.Add($"{recipe.ID}: its ingredients made nothing on the board.");
            return made;
        }

        await server.WaitPost(() =>
        {
            cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var index = 0;
            foreach (var recipe in recipes)
            {
                var spot = Spot(++index);
                var hearthId = recipe.SecretRecipe ? providers.GetValueOrDefault(recipe.ID) : "KitchenElectricRange";
                if (hearthId == null)
                {
                    failures.Add($"{recipe.ID}: secret, and no hearth provides it.");
                    continue;
                }

                var hearth = entMan.SpawnAttachedTo(hearthId, spot);
                power.SetNeedsPower(hearth, false);

                // A wooden bowl, a platter or a cup does for the kitchen's own in the same recipe, and a fish fillet for carp.
                if (recipe.IngredientsSolids.Keys.Any(standIns.ContainsKey) && Prepare(recipe, spot, out var stood, true) is { } same)
                {
                    var right = (recipe.RecipeType & (int) MicrowaveRecipeType.Assembler) != 0
                        ? Proto(same) == recipe.Result
                        : entMan.TryGetComponent<WGRawDishComponent>(same, out var sameRaw) && sameRaw.Recipe == recipe.ID;
                    if (!right)
                        failures.Add($"{recipe.ID}: with stand-in cookware it made {Proto(same)}, not its own dish.");
                    entMan.DeleteEntity(stood);
                }

                if (Prepare(recipe, spot, out var board) is not { } made)
                    continue;

                var assembler = (recipe.RecipeType & (int) MicrowaveRecipeType.Assembler) != 0;
                if (assembler)
                {
                    var got = containers.GetContainer(board, WGPrepBoardComponent.Contents).ContainedEntities.Count(e => Proto(e) == recipe.Result);
                    if (got != recipe.ResultCount)
                        failures.Add($"{recipe.ID}: put together, it made {Proto(made)} and {got} of {recipe.Result}, not {recipe.ResultCount}.");
                    entMan.DeleteEntity(board);
                    entMan.DeleteEntity(hearth);
                    continue;
                }

                if (!entMan.TryGetComponent<WGRawDishComponent>(made, out var raw) || raw.Recipe != recipe.ID)
                {
                    failures.Add($"{recipe.ID}: put together, it made {Proto(made)}"
                                 + (raw != null ? $" for {raw.Recipe}" : string.Empty) + ", not its own unbaked dish.");
                    continue;
                }

                containers.Remove(made, containers.GetContainer(board, WGPrepBoardComponent.Contents));
                entMan.DeleteEntity(board);
                var put = new InteractUsingEvent(cook, made, hearth, map.GridCoords);
                entMan.EventBus.RaiseLocalEvent(hearth, put);
                if (!containers.GetContainer(hearth, WGHearthComponent.Oven).Contains(made))
                {
                    failures.Add($"{recipe.ID}: the oven of {hearthId} didn't take its unbaked dish.");
                    continue;
                }

                onHeat.Add((recipe, hearth, WGHearthComponent.Oven, hearthId));

                // A quick dish also fries in a pan on the mess kit's stove, which has no oven.
                var quick = (recipe.RecipeType & (int) MicrowaveRecipeType.Microwave) != 0 && (recipe.RecipeType & (int) MicrowaveRecipeType.Oven) == 0;
                if (!quick || recipe.SecretRecipe)
                    continue;

                spot = Spot(++index);
                var stove = entMan.SpawnAttachedTo("WGCampStove", spot);
                var pan = entMan.SpawnAttachedTo("WGCookPan", map.GridCoords);
                entMan.EventBus.RaiseLocalEvent(stove, new InteractUsingEvent(cook, pan, stove, map.GridCoords));
                if (Prepare(recipe, spot, out var second) is not { } again)
                    continue;
                containers.Remove(again, containers.GetContainer(second, WGPrepBoardComponent.Contents));
                entMan.DeleteEntity(second);
                entMan.EventBus.RaiseLocalEvent(stove, new InteractUsingEvent(cook, again, stove, map.GridCoords));
                if (!containers.TryGetContainer(pan, WGPanComponent.Contents, out var frying) || !frying.Contains(again))
                {
                    failures.Add($"{recipe.ID}: the pan on the camp stove didn't take its unbaked dish.");
                    continue;
                }

                onHeat.Add((recipe, pan, WGPanComponent.Contents, "a pan on WGCampStove"));
            }
        });

        // Watch every dish each second: it is checked as it comes out, before it can burn.
        var longest = recipes.Max(r => r.CookTime) * 2 + 15 + 10;
        for (var tick = 0; tick < longest * 2 && onHeat.Count > 0; tick++)
        {
            var second = tick + 1;
            await pair.RunTicksSync(pair.SecondsToTicks(1));
            await server.WaitPost(() =>
            {
                foreach (var dish in onHeat.ToList())
                {
                    if (!entMan.EntityExists(dish.Holder) || !containers.TryGetContainer(dish.Holder, dish.Container, out var holding))
                    {
                        onHeat.Remove(dish);
                        failures.Add($"{dish.Recipe.ID}: {dish.Where} was gone at second {second}.");
                        continue;
                    }

                    var held = holding.ContainedEntities;
                    if (held.Any(e => entMan.HasComponent<WGRawDishComponent>(e)))
                        continue;

                    onHeat.Remove(dish);
                    var got = held.Count(e => Proto(e) == dish.Recipe.Result);
                    if (got != dish.Recipe.ResultCount)
                    {
                        failures.Add($"{dish.Recipe.ID}: cooked in {dish.Where}, it came out as "
                                     + $"{string.Join(", ", held.Select(Proto))}, not {dish.Recipe.ResultCount} of {dish.Recipe.Result}.");
                    }
                }
            });
        }

        failures.AddRange(onHeat.Select(d => $"{d.Recipe.ID}: never finished cooking in {d.Where}."));
        Assert.That(failures, Is.Empty, $"{failures.Count} of {recipes.Count} kitchen recipes don't cook by hand:\n{string.Join("\n", failures)}");
        await pair.CleanReturnAsync();
    }
}
