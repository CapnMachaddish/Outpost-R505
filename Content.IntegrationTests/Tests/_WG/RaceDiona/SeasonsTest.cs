#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.Cloning;
using Content.Server._WG.Bonfires;
using Content.Server._WG.Farming;
using Content.Server._WG.Fire;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Humanoid;
using Content.Server.Temperature.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Temperature;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Each season gives and takes what it says, and a body's own colours and strength come back exactly.</summary>
[TestFixture]
[TestOf(typeof(WGSeasonSystem))]
public sealed class SeasonsTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaSeasons
  components:
  - type: WGSeasons
    turnTime: 1
    interval: 1
  - type: WGSeasonGift
    leafTime: 2
    tapTime: 0.5

- type: entity
  id: WGTestDionaSeasonLamp
  components:
  - type: PointLight
    radius: 8
    energy: 8
";

    [Test]
    public async Task TurnsAndKeepsItForAWhile()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var seasons = entMan.System<WGSeasonSystem>();

        Entity<WGSeasonsComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            Assert.That(seasons.TryTurn(diona, WGSeason.Winter), Is.True);
            Assert.That(diona.Comp!.Season, Is.EqualTo(WGSeason.None), "turned at once");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Season, Is.EqualTo(WGSeason.Winter));
            Assert.That(seasons.TryTurn(diona, WGSeason.Spring), Is.False, "turned again at once");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// How long turning takes and lasts, and that neither running away into another season nor a new body gets round it: the first leaves of an
    /// autumn fall a full wait after the turn, however often one comes back to it, and a clone keeps the time its body had left.
    /// </summary>
    [Test]
    public async Task HoppingGainsNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var seasons = entMan.System<WGSeasonSystem>();

        Entity<WGSeasonsComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            var plain = entMan.SpawnAttachedTo("MobDiona", map.GridCoords);
            var times = entMan.GetComponent<WGSeasonsComponent>(plain);
            Assert.That(times.TurnTime, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(times.KeepTime, Is.EqualTo(TimeSpan.FromMinutes(10)));
            entMan.DeleteEntity(plain);

            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            seasons.SetSeason(diona, WGSeason.Winter);
            var cloning = entMan.System<GeneticCloningSystem>();
            var record = cloning.Snapshot(diona, EntityUid.Invalid);
            var clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), map.MapCoords);
            Assert.That(entMan.GetComponent<WGSeasonsComponent>(clone).CanTurnAt, Is.EqualTo(diona.Comp!.CanTurnAt), "a new body may turn at once");
            entMan.DeleteEntity(clone);
        });

        for (var i = 0; i < 4; i++)
        {
            await server.WaitPost(() => seasons.SetSeason(diona, WGSeason.Autumn));
            await pair.RunSeconds(1);
            await server.WaitPost(() => seasons.SetSeason(diona, WGSeason.Spring));
            await pair.RunSeconds(0.5f);
        }

        await server.WaitAssertion(() => Assert.That(entMan.EntityQuery<WGLeafHeapComponent>(true), Is.Empty, "short autumns add up to a heap of leaves"));
        await pair.CleanReturnAsync();
    }

    /// <summary>Turning through the year and cloning in the middle of it leaves the body as it was.</summary>
    [Test]
    public async Task NothingDrifts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var seasons = entMan.System<WGSeasonSystem>();
            var cloning = entMan.System<GeneticCloningSystem>();
            var diona = Place(entMan, map.Grid);
            var skin = entMan.GetComponent<HumanoidAppearanceComponent>(diona).SkinColor;

            seasons.SetSeason(diona, WGSeason.Summer);
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(diona).SkinColor, Is.Not.EqualTo(skin));
            seasons.SetSeason(diona, WGSeason.Winter);

            var record = cloning.Snapshot(diona, EntityUid.Invalid);
            var clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), map.MapCoords);
            foreach (var body in new[] { diona.Owner, clone })
            {
                var comp = entMan.GetComponent<WGSeasonsComponent>(body);
                Assert.That(comp.Season, Is.EqualTo(WGSeason.Winter));
                Assert.That(entMan.GetComponent<DamageableComponent>(body).DamageModifierSetId?.Id, Is.EqualTo("WGDionaWinter"));

                seasons.SetSeason((body, comp), WGSeason.None);
                Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(body).SkinColor.ToArgb(), Is.EqualTo(skin.ToArgb()));
                Assert.That(entMan.GetComponent<DamageableComponent>(body).DamageModifierSetId?.Id, Is.EqualTo("Diona"));
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The menu offers the way back to the body as it was made, colours, leaves and armour, at the same price as any turn.</summary>
    [Test]
    public async Task TurnsBackToDefault()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var seasons = entMan.System<WGSeasonSystem>();

        Entity<WGSeasonsComponent> diona = default;
        HumanoidAppearanceComponent look = default!;
        var skin = 0;
        var leaves = new List<int>();
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            look = entMan.GetComponent<HumanoidAppearanceComponent>(diona);
            entMan.System<HumanoidAppearanceSystem>().AddMarking(diona, "DionaThornsHead", Color.Red);
            skin = look.SkinColor.ToArgb();
            leaves = LeafColours();
            Assert.That(leaves, Is.Not.Empty, "the test needs a marking");
            Assert.That(seasons.TryTurn(diona, WGSeason.None), Is.False, "turned to what it already was");

            seasons.SetSeason(diona, WGSeason.Winter);
            Assert.That(look.SkinColor.ToArgb(), Is.Not.EqualTo(skin), "winter left the skin as it was");
            Assert.That(LeafColours(), Is.Not.EqualTo(leaves), "winter left the leaves as they were");
            Assert.That(seasons.TryTurn(diona, WGSeason.None), Is.False, "turned back without keeping the season");

            diona.Comp!.CanTurnAt = TimeSpan.Zero;
            DionaTestKit.Click<Verb>(entMan, diona, diona, "wg-diona-season-verb-none");
            Assert.That(diona.Comp.Season, Is.EqualTo(WGSeason.Winter), "turned at once");
        });

        for (var tick = 0; tick < 300 && diona.Comp!.Season != WGSeason.None; tick++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Season, Is.EqualTo(WGSeason.None), "never turned back");
            Assert.That(look.SkinColor.ToArgb(), Is.EqualTo(skin), "the skin is not its own");
            Assert.That(LeafColours(), Is.EqualTo(leaves), "the leaves are not their own");
            Assert.That(entMan.GetComponent<DamageableComponent>(diona).DamageModifierSetId?.Id, Is.EqualTo("Diona"), "kept winter's armour");
            Assert.That(seasons.TryTurn(diona, WGSeason.Summer), Is.False, "turned again at once");
        });
        await pair.CleanReturnAsync();
        return;

        List<int> LeafColours()
        {
            return look.MarkingSet.Markings.Values.SelectMany(list => list).SelectMany(marking => marking.MarkingColors).Select(colour => colour.ToArgb()).ToList();
        }
    }

    [Test]
    public async Task SummerLivesOnLightAndWinterIsCold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var seasons = entMan.System<WGSeasonSystem>();
        var hunger = entMan.System<HungerSystem>();

        Entity<WGSeasonsComponent> diona = default;
        var pace = 0f;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            pace = entMan.GetComponent<MovementSpeedModifierComponent>(diona).CurrentSprintSpeed;
            hunger.SetHunger(diona, 120f);
            entMan.SpawnAttachedTo("WGTestDionaSeasonLamp", DionaTestKit.At(map.Grid, 3, 3));
            seasons.SetSeason(diona, WGSeason.Summer);
        });
        await pair.RunSeconds(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Sunlit, Is.True);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(diona).CurrentSprintSpeed, Is.EqualTo(pace * 1.1f).Within(0.01f));
            Assert.That(hunger.GetHunger(entMan.GetComponent<HungerComponent>(diona)), Is.EqualTo(120f).Within(0.03f), "went hungry in the sun");

            seasons.SetSeason(diona, WGSeason.Winter);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(diona).CurrentSprintSpeed, Is.EqualTo(pace * 0.8f).Within(0.01f));
            // A living body is always a little warmer than its normal, and that much it may lose.
            var temperature = entMan.System<TemperatureSystem>();
            var normal = entMan.GetComponent<ThermalRegulatorComponent>(diona).NormalBodyTemperature;
            temperature.ForceChangeTemperature(diona, normal);
            var cooling = new ModifyChangedTemperatureEvent(-100f);
            entMan.EventBus.RaiseLocalEvent(diona, cooling);
            Assert.That(cooling.TemperatureDelta, Is.EqualTo(0f));
            temperature.ForceChangeTemperature(diona, normal + 2f);
            cooling = new ModifyChangedTemperatureEvent(-1000000f);
            entMan.EventBus.RaiseLocalEvent(diona, cooling);
            Assert.That(cooling.TemperatureDelta, Is.InRange(-2.01f * temperature.GetHeatCapacity(diona), -1f), "cooled below its normal warmth");
            temperature.ForceChangeTemperature(diona, normal);
            Assert.That(Mends(), Is.False, "mended by itself in winter");

            seasons.SetSeason(diona, WGSeason.Autumn);
            Assert.That(Mends(), Is.True);
            var fire = new WGFireStacksGainedEvent(1f);
            entMan.EventBus.RaiseLocalEvent(diona, ref fire);
            Assert.That(fire.Stacks, Is.EqualTo(2f));
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var heaps = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<WGLeafHeapComponent>();
            while (query.MoveNext(out var heap, out _))
            {
                heaps.Add(heap);
            }

            Assert.That(heaps, Has.Count.EqualTo(1), "heaps pile up on one spot, or none fell");
            Assert.That(entMan.GetComponent<WGFertilizerComponent>(heaps[0]).Quality, Is.EqualTo(1));
            Assert.That(entMan.GetComponent<WGBonfireKindlingComponent>(heaps[0]).Seconds, Is.EqualTo(600f));
        });
        await pair.CleanReturnAsync();
        return;

        bool Mends()
        {
            var mend = new WGNaturalMendAttemptEvent();
            entMan.EventBus.RaiseLocalEvent(diona, ref mend);
            return !mend.Cancelled;
        }
    }

    [Test]
    public async Task SpringSapClosesOneWound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var gifts = entMan.System<WGSeasonGiftSystem>();
        var blood = entMan.System<BloodstreamSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        Entity<WGSeasonsComponent> diona = default;
        EntityUid medic = default;
        var before = 0f;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, map.Grid);
            medic = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(map.Grid, 1, 2));
            DionaTestKit.Protect(entMan, medic);
            var gift = (diona.Owner, entMan.GetComponent<WGSeasonGiftComponent>(diona));
            Assert.That(gifts.TryAsk(gift, medic), Is.False, "tapped out of season");

            entMan.System<WGSeasonSystem>().SetSeason(diona, WGSeason.Spring);
            // A tap takes 20 of 300: at 55% it would leave less than half.
            Assert.That(blood.TryModifyBloodLevel(diona, -135), Is.True);
            Assert.That(gifts.TryAsk(gift, medic), Is.False, "tapped below half");
            Assert.That(blood.TryModifyBloodLevel(diona, 135), Is.True);
            before = blood.GetBloodLevelPercentage(diona);
            Assert.That(gifts.TryAsk(gift, medic), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(diona.Owner, "WGSapAsk"), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(blood.GetBloodLevelPercentage(diona), Is.LessThan(before - 0.03f));
            var sap = hands.EnumerateHeld(medic).Single();
            Assert.That(entMan.HasComponent<WGPressedSapComponent>(sap), Is.True);

            var arm = entMan.System<SharedBodySystem>().GetBodyChildrenOfType(diona, BodyPartType.Arm).First().Id;
            var hurt = new DamageSpecifier();
            hurt.DamageDict["Slash"] = 30;
            Assert.That(entMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(diona, arm, hurt), Is.True);
            Assert.That(entMan.GetComponent<BloodstreamComponent>(diona).BleedAmount, Is.GreaterThan(0f), "the test needs a bleeding wound");
            entMan.EventBus.RaiseLocalEvent(sap, new AfterInteractEvent(medic, sap, diona, DionaTestKit.At(map.Grid, 2, 2), true));
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<BloodstreamComponent>(diona).BleedAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(hands.EnumerateHeld(medic), Is.Empty, "the sap wasn't used up");
        });
        await pair.CleanReturnAsync();
    }

    private static Entity<WGSeasonsComponent> Place(IEntityManager entMan, EntityUid grid)
    {
        var diona = entMan.SpawnAttachedTo("WGTestDionaSeasons", DionaTestKit.At(grid, 2, 2));
        DionaTestKit.Protect(entMan, diona);
        return (diona, entMan.GetComponent<WGSeasonsComponent>(diona));
    }
}
