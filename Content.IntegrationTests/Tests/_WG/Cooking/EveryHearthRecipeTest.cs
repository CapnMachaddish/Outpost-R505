using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>
/// Every recipe of the hearth's own (chop, prep, fry and bake, stew and brew) is made the way a player makes it, from
/// every ingredient it lists.
/// </summary>
[TestFixture]
public sealed class EveryHearthRecipeTest
{
    /// <summary>How many things carrying a tag stand for it, when a recipe asks for a tag.</summary>
    private const int TagSamples = 3;

    [Test]
    public async Task EveryHearthRecipeIsMadeByHand()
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
        var mapSys = entMan.System<SharedMapSystem>();

        var failures = new List<string>();
        EntityUid cook = default;

        string Proto(EntityUid uid) => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";

        var laid = 0;
        var spots = 0;
        EntityCoordinates Spot()
        {
            var index = ++spots;
            for (; laid <= index * 4; laid++)
                mapSys.SetTile(map.Grid, new Vector2i(laid, 0), map.Tile.Tile);
            return new EntityCoordinates(map.Grid, index * 4 + 0.5f, 0.5f);
        }

        bool Use(EntityUid used, EntityUid target)
        {
            var ev = new InteractUsingEvent(cook, used, target, entMan.GetComponent<TransformComponent>(target).Coordinates);
            entMan.EventBus.RaiseLocalEvent(target, ev);
            return ev.Handled;
        }

        // Things to eat that carry a tag, for a recipe that asks for the tag and not a prototype.
        var tagged = new Dictionary<string, List<string>>();
        foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>().OrderBy(p => p.ID))
        {
            if (proto.Abstract || proto.HideSpawnMenu || !proto.TryComp<TagComponent>(out var tags, factory)
                || !proto.TryComp<ItemComponent>(out _, factory))
                continue;
            foreach (var tag in tags.Tags)
            {
                if (!tagged.TryGetValue(tag, out var list))
                    tagged[tag] = list = new List<string>();
                if (list.Count < TagSamples)
                    list.Add(proto.ID);
            }
        }

        List<string> Samples(IEnumerable<EntProtoId> inputs, IEnumerable<ProtoId<TagPrototype>> tags)
        {
            var samples = inputs.Select(i => i.Id).ToList();
            foreach (var tag in tags)
                samples.AddRange(tagged.GetValueOrDefault(tag, new List<string>()));
            return samples.Distinct().ToList();
        }

        string One(WGPrepIngredient ingredient)
        {
            if (ingredient.Ids.Count > 0)
                return ingredient.Ids[0];
            return ingredient.Tag is { } tag && tagged.TryGetValue(tag, out var list) ? list[0] : string.Empty;
        }

        EntityUid Range(EntityCoordinates spot, string cookware, int water = 0)
        {
            var hearth = entMan.SpawnAttachedTo("KitchenElectricRange", spot);
            power.SetNeedsPower(hearth, false);
            if (cookware == null)
                return hearth;

            var ware = entMan.SpawnAttachedTo(cookware, spot);
            if (water > 0 && solutions.TryGetSolution(ware, "pot", out var soln))
                solutions.TryAddReagent(soln.Value, "Water", FixedPoint2.New(water));
            Use(ware, hearth);
            return hearth;
        }

        EntityUid Hob(EntityUid hearth) => containers.GetContainer(hearth, WGHearthComponent.Hob).ContainedEntities[0];

        FixedPoint2 InPot(EntityUid hearth, string reagent)
        {
            return solutions.TryGetSolution(Hob(hearth), "pot", out _, out var soln) ? soln.GetTotalPrototypeQuantity(reagent) : FixedPoint2.Zero;
        }

        // What is on the heat: who it is for, the thing cooking, where, and what it should turn into.
        var heating = new List<(string Recipe, EntityUid Item, string Input, EntityUid Holder, string Container, string Result, float Seconds)>();
        // What goes in a pot or kettle once it boils: the hearth, the things to add, and the reagent to expect.
        var pots = new List<(string Recipe, EntityUid Hearth, List<string> Add, string Reagent, float Seconds, string Combo)>();
        // Powders poured into a kettle once it boils: the hearth, the carrier's prototype, the powder and the drink.
        var pours = new List<(string Recipe, EntityUid Hearth, string Carrier, string Powder, string Drink)>();

        await server.WaitPost(() =>
        {
            cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var knife = entMan.SpawnAttachedTo("KitchenKnife", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(cook, knife), Is.True);

            // Chopping: each input comes apart into the recipe's pieces.
            foreach (var recipe in protos.EnumeratePrototypes<WGChopRecipePrototype>().OrderBy(r => r.ID))
            {
                var made = 0;
                foreach (var input in Samples(recipe.Inputs, recipe.Tags))
                {
                    var board = entMan.SpawnAttachedTo("WGPrepBoard", Spot());
                    var item = entMan.SpawnAttachedTo(input, map.GridCoords);
                    if (!Use(item, board))
                    {
                        failures.Add($"{recipe.ID}: the board didn't take {input}.");
                        continue;
                    }

                    // Another recipe that claims the same input first is found below, if nothing reaches this one.
                    if (!cooking.TryGetChop(item, out var result, out _) || result != recipe.Result)
                        continue;

                    made++;
                    cooking.ChopItem((board, entMan.GetComponent<WGPrepBoardComponent>(board)), item, cook, 1f);
                    var pieces = containers.GetContainer(board, WGPrepBoardComponent.Contents).ContainedEntities.Count(e => Proto(e) == recipe.Result);
                    if (pieces != recipe.Count)
                        failures.Add($"{recipe.ID}: {input} chopped into {pieces} of {recipe.Result}, not {recipe.Count}.");
                    entMan.DeleteEntity(board);
                }

                if (made == 0)
                    failures.Add($"{recipe.ID}: none of its inputs chops into {recipe.Result}; another recipe takes them first.");
            }

            // Prep: the ingredients come together into the raw dish.
            foreach (var recipe in protos.EnumeratePrototypes<WGPrepRecipePrototype>().OrderBy(r => r.ID))
            {
                var board = entMan.SpawnAttachedTo("WGPrepBoard", Spot());
                var ok = true;
                foreach (var ingredient in recipe.Ingredients)
                {
                    var id = One(ingredient);
                    for (var i = 0; ok && i < ingredient.Count; i++)
                    {
                        if (id.Length == 0 || !Use(entMan.SpawnAttachedTo(id, map.GridCoords), board))
                        {
                            failures.Add($"{recipe.ID}: the board didn't take its ingredient {(id.Length == 0 ? ingredient.Tag?.Id : id)}.");
                            ok = false;
                        }
                    }
                }

                if (!ok)
                    continue;

                var dish = cooking.Assemble((board, entMan.GetComponent<WGPrepBoardComponent>(board)), cook);
                if (dish == null || Proto(dish.Value) != recipe.Result)
                    failures.Add($"{recipe.ID}: put together, it made {(dish == null ? "nothing" : Proto(dish.Value))}, not {recipe.Result}.");
                entMan.DeleteEntity(board);
            }

            // Frying and baking: each input goes on the heat, and is watched below.
            foreach (var recipe in protos.EnumeratePrototypes<WGCookRecipePrototype>().OrderBy(r => r.ID))
            {
                var claimed = new List<string>();
                var cooked = 0;
                foreach (var input in Samples(recipe.Inputs, recipe.Tags))
                {
                    var item = entMan.SpawnAttachedTo(input, map.GridCoords);
                    if (cooking.CookRecipe(item, recipe.Method) is not { } resolved || resolved.ID != recipe.ID)
                    {
                        claimed.Add($"{input} by {cooking.CookRecipe(item, recipe.Method)?.ID}");
                        entMan.DeleteEntity(item);
                        continue;
                    }

                    cooked++;
                    var hearth = Range(Spot(), recipe.Method == WGCookMethod.Fry ? "WGCookPan" : null);
                    Use(item, hearth);
                    var (holder, container) = recipe.Method == WGCookMethod.Fry
                        ? (Hob(hearth), WGPanComponent.Contents)
                        : (hearth, WGHearthComponent.Oven);
                    if (!containers.GetContainer(holder, container).Contains(item))
                    {
                        failures.Add($"{recipe.ID}: {input} didn't go {(recipe.Method == WGCookMethod.Fry ? "in the pan" : "in the oven")}.");
                        continue;
                    }

                    heating.Add((recipe.ID, item, input, holder, container, recipe.Result, recipe.Seconds));
                }

                if (cooked == 0)
                    failures.Add($"{recipe.ID}: nothing cooks into {recipe.Result}; its inputs are taken first ({string.Join(", ", claimed)}).");
            }

            // Stews: a pot of water on the hob for each ingredient, and for each stew of several.
            foreach (var recipe in protos.EnumeratePrototypes<WGStewRecipePrototype>().OrderBy(r => r.ID))
            {
                if (recipe.Combine.Count > 0)
                {
                    var add = recipe.Combine.SelectMany(i => Enumerable.Repeat(One(i), i.Count)).ToList();
                    if (add.Any(a => a.Length == 0))
                        failures.Add($"{recipe.ID}: nothing carries one of the tags it asks for.");
                    else
                        pots.Add((recipe.ID, Range(Spot(), "WGCookPot", 240), add, recipe.Soup, recipe.Seconds, recipe.ID));
                    continue;
                }

                var stewed = 0;
                foreach (var input in Samples(recipe.Inputs, recipe.Tags))
                {
                    var item = entMan.SpawnAttachedTo(input, map.GridCoords);
                    var mine = cooking.StewRecipe(item)?.ID == recipe.ID;
                    entMan.DeleteEntity(item);
                    if (!mine)
                        continue;
                    stewed++;
                    pots.Add((recipe.ID, Range(Spot(), "WGCookPot", 240), new List<string> { input }, recipe.Soup, recipe.Seconds, null));
                }

                if (stewed == 0)
                    failures.Add($"{recipe.ID}: nothing stews into {recipe.Soup}; another recipe takes its inputs first.");
            }

            // Brews: a kettle for each thing that steeps, and for each container that carries a powder.
            foreach (var recipe in protos.EnumeratePrototypes<WGBrewRecipePrototype>().OrderBy(r => r.ID))
            {
                var brewed = 0;
                foreach (var input in Samples(recipe.Inputs, recipe.Tags))
                {
                    var item = entMan.SpawnAttachedTo(input, map.GridCoords);
                    var mine = cooking.BrewRecipe(item)?.ID == recipe.ID;
                    entMan.DeleteEntity(item);
                    if (!mine)
                        continue;
                    brewed++;
                    pots.Add((recipe.ID, Range(Spot(), "WGCookKettle", 100), new List<string> { input }, recipe.Drink, recipe.Seconds, null));
                }

                if (recipe.Powder is { } powder)
                {
                    // Whatever is sold or found holding the powder and can pour it.
                    var carriers = protos.EnumeratePrototypes<EntityPrototype>()
                        .Where(p => !p.Abstract && p.TryComp<SolutionTransferComponent>(out _, factory)
                                    && p.TryComp<DrainableSolutionComponent>(out _, factory)
                                    && p.TryComp<SolutionContainerManagerComponent>(out var manager, factory)
                                    && manager.Solutions != null
                                    && manager.Solutions.Values.Any(s => s.GetTotalPrototypeQuantity(powder.Id) > FixedPoint2.Zero))
                        .Select(p => p.ID)
                        .OrderBy(id => id)
                        .ToList();
                    foreach (var carrier in carriers)
                    {
                        brewed++;
                        pours.Add((recipe.ID, Range(Spot(), "WGCookKettle", 100), carrier, powder.Id, recipe.Drink));
                    }
                }

                if (brewed == 0)
                    failures.Add($"{recipe.ID}: nothing brews into {recipe.Drink}: no input reaches it and nothing pours its powder.");
            }
        });

        // Watch the pans and ovens each second, and fill the pots once they boil.
        var longest = heating.Select(h => h.Seconds).Concat(pots.Select(p => p.Seconds + 30f)).DefaultIfEmpty(0f).Max() + 30f;
        for (var second = 1; second <= longest; second++)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(1));
            var now = second;
            await server.WaitPost(() =>
            {
                foreach (var dish in heating.ToList())
                {
                    if (entMan.EntityExists(dish.Item) && !entMan.IsQueuedForDeletion(dish.Item))
                    {
                        if (now > dish.Seconds + 10f)
                        {
                            heating.Remove(dish);
                            failures.Add($"{dish.Recipe}: {dish.Input} was still cooking after {now} seconds; it takes {dish.Seconds}.");
                        }

                        continue;
                    }

                    heating.Remove(dish);
                    var held = containers.GetContainer(dish.Holder, dish.Container).ContainedEntities.Select(Proto).ToList();
                    if (!held.Contains(dish.Result))
                        failures.Add($"{dish.Recipe}: {dish.Input} cooked into {string.Join(", ", held)}, not {dish.Result}.");
                }

                // Water boils well inside 25 seconds on a range.
                if (now != 25)
                    return;

                foreach (var pot in pots)
                {
                    foreach (var id in pot.Add)
                    {
                        if (!Use(entMan.SpawnAttachedTo(id, map.GridCoords), pot.Hearth))
                            failures.Add($"{pot.Recipe}: the boiling pot didn't take {id}.");
                    }

                    var jobs = entMan.GetComponent<WGPotComponent>(Hob(pot.Hearth)).Jobs;
                    if (pot.Combo != null && (jobs.Count != 1 || jobs[0].Recipe != pot.Combo))
                        failures.Add($"{pot.Recipe}: its ingredients became {string.Join(", ", jobs.Select(j => j.Recipe))} in the pot, not one {pot.Combo}.");
                }

                foreach (var pour in pours)
                {
                    var carrier = entMan.SpawnAttachedTo(pour.Carrier, map.GridCoords);
                    if (entMan.HasComponent<OpenableComponent>(carrier))
                        entMan.System<OpenableSystem>().SetOpen(carrier);
                    Use(carrier, pour.Hearth);
                    if (InPot(pour.Hearth, pour.Powder) <= FixedPoint2.Zero && InPot(pour.Hearth, pour.Drink) <= FixedPoint2.Zero)
                        failures.Add($"{pour.Recipe}: {pour.Carrier} didn't pour its {pour.Powder} into the kettle.");
                }
            });
        }

        await server.WaitPost(() =>
        {
            failures.AddRange(heating.Select(d => $"{d.Recipe}: {d.Input} never finished cooking."));
            foreach (var pot in pots)
            {
                if (InPot(pot.Hearth, pot.Reagent) <= FixedPoint2.Zero)
                    failures.Add($"{pot.Recipe}: {string.Join(" and ", pot.Add)} made no {pot.Reagent}.");
            }

            foreach (var pour in pours)
            {
                if (InPot(pour.Hearth, pour.Drink) <= FixedPoint2.Zero)
                    failures.Add($"{pour.Recipe}: {pour.Powder} from {pour.Carrier} brewed no {pour.Drink}.");
            }
        });

        Assert.That(failures, Is.Empty, $"{failures.Count} hearth recipes aren't made by hand:\n{string.Join("\n", failures)}");
        await pair.CleanReturnAsync();
    }
}
