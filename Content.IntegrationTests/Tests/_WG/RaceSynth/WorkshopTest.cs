#nullable enable
using System.Linq;
using Content.Server._WG.RaceSynth.Workshop;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.RaceSynth.Workshop;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>A Synth's converter: 70% of what goes in, simple things out, and nothing that comes out is worth anything.</summary>
[TestFixture]
[TestOf(typeof(WGConverterSystem))]
public sealed class WorkshopTest : SynthGameTest
{
    private const string Steel = "Steel";
    private const string Wrench = "Wrench";

    private WGConverterSystem Workshop => SEntMan.System<WGConverterSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private Entity<WGConverterBodyComponent> Body => (Synth, SEntMan.GetComponent<WGConverterBodyComponent>(Synth));

    private Entity<WGConverterComponent> Converter
    {
        get
        {
            Assert.That(Workshop.TryGetConverter(Body, out var converter), Is.True, "the Synth has no converter.");
            return converter;
        }
    }

    private EntityUid Hold(string prototype)
    {
        var item = Here(prototype);
        Assert.That(Hands.TryPickupAnyHand(Synth, item), Is.True);
        return item;
    }

    /// <summary>All the steel sheets lying about, in sheets.</summary>
    private int LooseSteel()
    {
        var sheets = 0;
        var query = SEntMan.EntityQueryEnumerator<StackComponent, MaterialComponent>();
        while (query.MoveNext(out _, out var stack, out _))
        {
            if (stack.StackTypeId == Steel)
                sheets += stack.Count;
        }

        return sheets;
    }

    [Test]
    public async Task KeepsSeventyPercentTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Workshop.TryStartFeed(Body, Here("SheetPlasma")), Is.False, "it takes plasma.");
            var sheets = Here("SheetSteel");
            SEntMan.System<SharedStackSystem>().SetCount(sheets, 30);
            Assert.That(Workshop.TryStartFeed(Body, sheets), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Converter.Comp.Stock[Steel], Is.EqualTo(2100));
            Assert.That(Body.Comp.Weight, Is.EqualTo(2), "21 sheets are two steps of weight.");

            // Tipped out, 30 sheets have become 21.
            Assert.That(Workshop.Spill(Body, Converter), Is.EqualTo(21));
            Assert.That(WGConverterSystem.Total(Converter), Is.Zero);
            Assert.That(Body.Comp.Weight, Is.Zero);
        });
    }

    /// <summary>Learn a wrench by holding it, print one, and get nothing back out of it.</summary>
    [Test]
    public async Task LearnAndPrintTest()
    {
        await Arrive();
        EntityUid wrench = default;
        await Server.WaitAssertion(() =>
        {
            wrench = Hold(Wrench);
            Assert.That(Workshop.TryPrint(Body, Wrench), Is.False, "it prints what it never learned.");
            Assert.That(Workshop.TryStartLearn(Body, wrench), Is.True);
        });
        await RunSeconds(8);
        await Server.WaitAssertion(() => Assert.That(Converter.Comp.Patterns, Is.Empty, "it learned in under 10 seconds."));
        await RunSeconds(3);

        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Converter.Comp.Patterns.Select(pattern => pattern.Id), Is.EqualTo(new[] { Wrench }));
            Assert.That(Workshop.TryPrint(Body, Wrench), Is.False, "it prints from an empty store.");
            SEntMan.DeleteEntity(wrench);
            Converter.Comp.Stock[Steel] = 200;
            before = Charge(Cell());
            Assert.That(Workshop.TryPrint(Body, Wrench), Is.True);
            Assert.That(Body.Comp.Printing, Is.True);
            Assert.That(Converter.Comp.Stock[Steel], Is.Zero);
            Assert.That(before - Charge(Cell()), Is.EqualTo(40f).Within(0.5f));
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Body.Comp.Printing, Is.False);
            var printed = Hands.EnumerateHeld(Synth).Single();
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(printed).EntityPrototype?.ID, Is.EqualTo(Wrench));
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(printed), Is.Zero, "a printed tool has a price.");
                Assert.That(SEntMan.HasComponent<CargoSellBlacklistComponent>(printed), Is.True);
                Assert.That(SEntMan.HasComponent<PhysicalCompositionComponent>(printed), Is.False, "it can be recycled.");
                Assert.That(Workshop.FeedRefusal(Converter, printed), Is.Not.Null, "it can be fed back.");
            });
        });
    }

    /// <summary>A print that is stopped puts its material back, and what was fed meanwhile left the room for it.</summary>
    [Test]
    public async Task StoppedPrintFitsBackTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Converter.Comp.Patterns.Add(Wrench);
            Converter.Comp.Stock[Steel] = Converter.Comp.MaxStock;
            Assert.That(Workshop.TryPrint(Body, Wrench), Is.True);
            Assert.That(WGConverterSystem.Total(Converter), Is.LessThan(Converter.Comp.MaxStock));
            Assert.That(Workshop.FeedRefusal(Converter, Here("SheetSteel1"))?.Id, Is.EqualTo("wg-converter-refuse-no-room"));

            // Knocked out before it is done.
            SEntMan.System<SharedStunSystem>().TryStun(Synth, TimeSpan.FromSeconds(30), true);
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Body.Comp.Printing, Is.False);
            Assert.That(WGConverterSystem.Total(Converter), Is.EqualTo(Converter.Comp.MaxStock));
        });
    }

    /// <summary>A printed extinguisher sprays its water and doesn't pour it out. A printed bucket still pours.</summary>
    [Test]
    public async Task PrintedExtinguisherDoesntPourTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var extinguisher = Here("FireExtinguisher");
            Workshop.MarkPrinted(extinguisher);
            Assert.That(solutions.TryGetDrainableSolution(extinguisher, out _, out _), Is.False, "its water can be poured out.");
            Assert.That(solutions.TryGetSolution(extinguisher, "spray", out _, out var spray), Is.True);
            Assert.That(spray!.Volume.Float(), Is.EqualTo(100f));

            var bucket = Here("Bucket");
            Workshop.MarkPrinted(bucket);
            Assert.That(solutions.TryGetDrainableSolution(bucket, out _, out _), Is.True, "a printed bucket can't be emptied.");
        });
    }

    /// <summary>While it prints a Synth runs no faster than it walks, whatever slows the walk alone.</summary>
    [Test]
    public async Task PrintingNeverRunsTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Body.Comp.Printing = true;
            var speed = new WolfmedSpeedFloorEvent(2.5f, 4.5f, 0.8f, 1f);
            SEntMan.EventBus.RaiseLocalEvent(Synth, ref speed);
            Assert.That(speed.Sprint * 4.5f, Is.EqualTo(2f).Within(0.01f));
        });
    }

    /// <summary>What isn't on the list can't be learned, whatever it is.</summary>
    [TestCase("WeaponPistolMk58")]
    [TestCase("SheetSteel")]
    [TestCase("APCElectronics")]
    [TestCase("Scalpel")]
    public async Task RefusesTheRestTest(string prototype)
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var item = Hold(prototype);
            Assert.That(Workshop.FindPattern(Converter.Comp, item), Is.Null);
            Assert.That(Workshop.TryStartLearn(Body, item), Is.False);
        });
    }

    /// <summary>Every recipe on the list is simple, small and no weapon, and gives back no more than it cost.</summary>
    [Test]
    public async Task ListedRecipesAreSimpleTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var converter = Converter.Comp;
            Assert.That(converter.Recipes, Has.Count.GreaterThan(35));
            Assert.Multiple(() =>
            {
                foreach (var id in converter.Recipes)
                {
                    var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(id.Id);
                    Assert.That(Workshop.IsSimple(converter, recipe), Is.True, $"{id} isn't simple.");

                    var item = Here(recipe.Result!.Value.Id);
                    Assert.That(SEntMan.HasComponent<ItemComponent>(item), Is.True, $"{id} makes no item.");
                    Assert.That(SEntMan.HasComponent<GunComponent>(item), Is.False, $"{id} makes a gun.");
                    Assert.That(Workshop.FindPattern(converter, item)?.ID, Is.EqualTo(id.Id), $"{id} can't be learned from what it makes.");

                    Workshop.MarkPrinted(item);
                    Assert.That(SEntMan.System<PricingSystem>().GetPrice(item), Is.Zero, $"{id} makes something that sells.");
                    Assert.That(Workshop.FeedRefusal(Converter, item), Is.Not.Null, $"{id} makes something that can be fed back.");
                    SEntMan.DeleteEntity(item);
                }

                foreach (var (sample, id) in converter.Samples)
                    Assert.That(converter.Recipes, Does.Contain(id), $"{sample} teaches a recipe that isn't listed.");
            });
        });
    }

    /// <summary>Everything it is meant to break down has a solution in it, which is no reason to refuse it. A drink is.</summary>
    [Test]
    public async Task TakesWhatIsEmptyTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var prototype in new[] { "SheetSteel", "SheetGlass", "SheetPlastic", "SteelOre", "SpaceQuartz", "DrinkMug" })
                    Assert.That(Workshop.FeedRefusal(Converter, Here(prototype)), Is.Null, $"{prototype} is refused.");
            });

            var mug = Here("DrinkMug");
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mug, "drink", out var drink, out _), Is.True);
            Assert.That(solutions.TryAddReagent(drink!.Value, "Water", 5), Is.True);
            Assert.That(Workshop.FeedRefusal(Converter, mug)?.Id, Is.EqualTo("wg-converter-refuse-liquid"));
        });
    }

    /// <summary>A printed light leaves no shard to weld into glass, and a printed cell sells for nothing with charge in it.</summary>
    [Test]
    public async Task PrintedThingsLeaveNothingTest()
    {
        await Arrive();
        EntityUid bought = default, printed = default;
        await Server.WaitAssertion(() =>
        {
            var cell = Here("PowerCellSmall");
            Assert.That(SEntMan.System<PricingSystem>().GetPrice(cell), Is.GreaterThan(10));
            Workshop.MarkPrinted(cell);
            Assert.That(Charge(cell), Is.GreaterThan(0f));
            Assert.That(SEntMan.System<PricingSystem>().GetPrice(cell), Is.Zero, "the charge in a printed cell sells.");

            bought = Here("LightTube");
            printed = Here("LightTube");
            Workshop.MarkPrinted(printed);
            Smash(printed);
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(printed), Is.False, "Precondition: it breaks.");
            Assert.That(Shards(), Is.Zero, "a printed light leaves a shard.");
            Smash(bought);
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Shards(), Is.EqualTo(1), "a bought light leaves none either."));
    }

    private int Shards()
    {
        var count = 0;
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == "ShardGlass")
                count++;
        }

        return count;
    }

    private void Smash(EntityUid item)
    {
        var damage = new Content.Shared.Damage.DamageSpecifier();
        damage.DamageDict["Blunt"] = 20;
        SEntMan.System<Content.Shared.Damage.DamageableSystem>().TryChangeDamage(item, damage, true);
    }

    /// <summary>Printed cable doesn't mix with cable that can be sold, and a length split off it is still printed.</summary>
    [Test]
    public async Task PrintedStacksStayApartTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var stacks = SEntMan.System<Content.Server.Stack.StackSystem>();
            var printed = Here("CableApcStack");
            var bought = Here("CableApcStack1");
            Workshop.MarkPrinted(printed);
            stacks.SetCount(printed, 5);
            Assert.That(stacks.TryAdd(printed, bought), Is.False, "printed cable joins bought cable.");
            Assert.That(stacks.TryAdd(bought, printed), Is.False, "bought cable joins printed cable.");

            var split = stacks.Split(printed, 2, SEntMan.GetComponent<TransformComponent>(printed).Coordinates);
            Assert.That(split, Is.Not.Null);
            Assert.That(SEntMan.HasComponent<WGSynthPrintedComponent>(split!.Value), Is.True, "splitting printed cable launders it.");
            Assert.That(stacks.TryAdd(split.Value, printed), Is.True, "printed cable doesn't join itself.");
        });
    }

    /// <summary>The store comes out when the Synth is gibbed, and when the converter is pulled.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task StoreComesOutTest(bool gib)
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Converter.Comp.Stock[Steel] = 1550;
            var before = LooseSteel();
            if (gib)
                Bodies.GibBody(Synth);
            else
                Assert.That(Bodies.RemoveOrgan(Organ(Synth, "stomach")), Is.True);

            Assert.That(LooseSteel() - before, Is.EqualTo(15));
        });
    }

    /// <summary>A hit on the torso spills the store with the bay open, and not with it shut.</summary>
    [Test]
    public async Task OpenBaySpillsTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Converter.Comp.Stock[Steel] = 1000;
            Hit();
            Assert.That(WGConverterSystem.Total(Converter), Is.EqualTo(1000), "a hit spills a shut bay.");
            SetBay(true);
            Hit();
            Assert.That(WGConverterSystem.Total(Converter), Is.Zero, "a hit on an open bay spills nothing.");
        });
    }

    private void Hit()
    {
        var damage = new Content.Shared.Damage.DamageSpecifier();
        damage.DamageDict["Blunt"] = 5;
        SEntMan.System<Content.Shared._Onyx.Wounds.WoundDamageRoutingSystem>().TryApplyPartDamage(Synth, Torso(Synth), damage);
    }
}
