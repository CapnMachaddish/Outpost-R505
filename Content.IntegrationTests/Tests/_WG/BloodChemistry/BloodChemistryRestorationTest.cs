#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.BloodChemistry;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// Restoration chemicals rebuild only the blood of the chemistries that name them: iron a human's and not a moth's,
/// copper a human given haemocyanin and not an ordinary one, Amoxla and the weaker ammonia a vox's, manganese a
/// pinnaglobin body's. Saline stays universal, and restored blood is the body's own reagent.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBloodChemistrySystem))]
public sealed class BloodChemistryRestorationTest
{
    /// <summary>Long enough for 10u of a reagent to metabolise and for several bloodstream updates.</summary>
    private const float RunSeconds = 20f;

    /// <summary>Blood a treated body must gain over its control; one tick of any restoration chemical is 0.2u to 3u.</summary>
    private static readonly FixedPoint2 Margin = FixedPoint2.New(2);

    /// <summary>How far an untreated-equivalent body may drift from its control.</summary>
    private static readonly FixedPoint2 Tolerance = FixedPoint2.New(1);

    [Test]
    public async Task IronRestoresHaemoglobinOnlyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid human = default, humanControl = default, moth = default, mothControl = default;
        await server.WaitPost(() =>
        {
            human = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, reagent: "Iron");
            humanControl = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            moth = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Moth, map, reagent: "Iron");
            mothControl = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Moth, map);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(RunSeconds));

        await server.WaitAssertion(() =>
        {
            var treated = BloodChemistryKit.Blood(entMan, human);
            var control = BloodChemistryKit.Blood(entMan, humanControl);
            var treatedMoth = BloodChemistryKit.Blood(entMan, moth);
            var controlMoth = BloodChemistryKit.Blood(entMan, mothControl);
            Assert.Multiple(() =>
            {
                Assert.That(treated, Is.GreaterThan(control + Margin),
                    $"Iron didn't restore a human's blood: {treated} against {control} untreated.");
                Assert.That(treatedMoth, Is.LessThanOrEqualTo(controlMoth + Tolerance),
                    $"Iron restored a moth's insect blood: {treatedMoth} against {controlMoth} untreated.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Saline, and iron in haemoglobin, refill a dead body; nothing else raises its blood.</summary>
    [Test]
    public async Task RestorationWorksOnTheDeadTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid saline = default, iron = default, control = default;
        FixedPoint2 salineBefore = default, ironBefore = default, controlBefore = default;
        await server.WaitAssertion(() =>
        {
            saline = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, reagent: "Saline");
            iron = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, reagent: "Iron");
            control = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            var life = entMan.System<WolfmedLifeSystem>();
            foreach (var body in new[] { saline, iron, control })
            {
                Assert.That(life.StartArrest(body, "blood", atOnce: true), "The fixture could not stop the heart.");
                Assert.That(life.Kill(body), "The fixture could not kill the body.");
            }

            salineBefore = BloodChemistryKit.Blood(entMan, saline);
            ironBefore = BloodChemistryKit.Blood(entMan, iron);
            controlBefore = BloodChemistryKit.Blood(entMan, control);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(RunSeconds));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<MobStateSystem>().IsDead(saline), "The body came back under the test.");
            Assert.Multiple(() =>
            {
                Assert.That(BloodChemistryKit.Blood(entMan, saline), Is.GreaterThan(salineBefore), "Saline did not refill a corpse.");
                Assert.That(BloodChemistryKit.Blood(entMan, iron), Is.GreaterThan(ironBefore), "Iron did not refill a corpse.");
                Assert.That(BloodChemistryKit.Blood(entMan, control), Is.LessThanOrEqualTo(controlBefore));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PickedChemistryRestorationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid haemocyanin = default, haemocyaninControl = default, plain = default, plainControl = default;
        EntityUid pinnaglobin = default, pinnaglobinControl = default, saline = default, salineControl = default;
        await server.WaitPost(() =>
        {
            var human = BloodChemistryKit.Human;
            haemocyanin = BloodChemistryKit.Subject(entMan, human, map, BloodChemistryKit.Haemocyanin, "Copper");
            haemocyaninControl = BloodChemistryKit.Subject(entMan, human, map, BloodChemistryKit.Haemocyanin);
            plain = BloodChemistryKit.Subject(entMan, human, map, reagent: "Copper");
            plainControl = BloodChemistryKit.Subject(entMan, human, map);
            pinnaglobin = BloodChemistryKit.Subject(entMan, human, map, BloodChemistryKit.Pinnaglobin, "WGManganese");
            pinnaglobinControl = BloodChemistryKit.Subject(entMan, human, map, BloodChemistryKit.Pinnaglobin);
            saline = BloodChemistryKit.Subject(entMan, human, map, BloodChemistryKit.Haemerythrin, "Saline");
            salineControl = BloodChemistryKit.Subject(entMan, human, map, BloodChemistryKit.Haemerythrin);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(RunSeconds));

        await server.WaitAssertion(() =>
        {
            FixedPoint2 Blood(EntityUid mob) => BloodChemistryKit.Blood(entMan, mob);
            FixedPoint2 Poison(EntityUid mob) => BloodChemistryKit.Damage(entMan, mob, "Poison");

            Assert.Multiple(() =>
            {
                Assert.That(Blood(haemocyanin), Is.GreaterThan(Blood(haemocyaninControl) + Margin),
                    $"Copper didn't restore a human given haemocyanin: {Blood(haemocyanin)} against {Blood(haemocyaninControl)}.");
                Assert.That(Poison(haemocyanin), Is.LessThanOrEqualTo(Poison(haemocyaninControl)),
                    "Copper poisoned a human whose blood it restores.");
                Assert.That(Blood(plain), Is.LessThanOrEqualTo(Blood(plainControl) + Tolerance),
                    $"Copper restored an ordinary human's blood: {Blood(plain)} against {Blood(plainControl)}.");

                Assert.That(Blood(pinnaglobin), Is.GreaterThan(Blood(pinnaglobinControl) + Margin),
                    $"Manganese didn't restore pinnaglobin: {Blood(pinnaglobin)} against {Blood(pinnaglobinControl)}.");

                Assert.That(Blood(saline), Is.GreaterThan(Blood(salineControl) + Margin),
                    $"Saline didn't restore a human with a picked chemistry: {Blood(saline)} against {Blood(salineControl)}.");

                foreach (var (mob, reagent) in new[]
                         {
                             (haemocyanin, "CopperBlood"),
                             (pinnaglobin, "WGPinnaglobinBlood"),
                             (saline, "WGHaemerythrinBlood"),
                         })
                {
                    Assert.That(entMan.GetComponent<BloodstreamComponent>(mob).BloodReagent.Id, Is.EqualTo(reagent));
                    var held = BloodChemistryKit.BloodSolution(entMan, mob).Contents.Select(r => r.Reagent.Prototype).Distinct();
                    Assert.That(held, Is.EquivalentTo(new[] { reagent }),
                        $"{entMan.ToPrettyString(mob)} holds blood other than its own {reagent}.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Vox breathe nitrogen, and oxygen poisons them, so this map has only nitrogen.</summary>
    [Test]
    public async Task VoxRestorationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        await server.WaitPost(() =>
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedScenario.Nitrogen()));

        EntityUid amoxla = default, ammonia = default, control = default;
        await server.WaitPost(() =>
        {
            amoxla = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Vox, map, reagent: "Amoxla", amount: 15);
            ammonia = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Vox, map, reagent: "Ammonia", amount: 15);
            control = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Vox, map);
        });

        // Ammonia restores 0.2u a liver tick, so this runs longer than the other restoration tests.
        await server.WaitRunTicks(pair.SecondsToTicks(30));

        await server.WaitAssertion(() =>
        {
            FixedPoint2 Blood(EntityUid mob) => BloodChemistryKit.Blood(entMan, mob);
            FixedPoint2 Poison(EntityUid mob) => BloodChemistryKit.Damage(entMan, mob, "Poison");

            Assert.Multiple(() =>
            {
                Assert.That(Blood(amoxla), Is.GreaterThan(Blood(control) + Margin),
                    $"Amoxla didn't restore a vox: {Blood(amoxla)} against {Blood(control)}.");
                Assert.That(Poison(amoxla), Is.LessThanOrEqualTo(Poison(control)), "Amoxla poisoned a vox.");
                Assert.That(Blood(ammonia), Is.GreaterThan(Blood(control) + Tolerance),
                    $"Ammonia didn't restore a vox: {Blood(ammonia)} against {Blood(control)}.");
                Assert.That(Poison(ammonia), Is.LessThanOrEqualTo(Poison(control)), "Ammonia hurt a vox.");
                Assert.That(Blood(amoxla), Is.GreaterThan(Blood(ammonia) + Tolerance),
                    $"Ammonia restored as much as Amoxla: {Blood(ammonia)} against {Blood(amoxla)}.");
            });
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>Spawning, draining and measuring shared by the blood chemistry tests. Server thread only, except <see cref="CreateMap"/>.</summary>
internal static class BloodChemistryKit
{
    public const string Human = "MobHuman";
    public const string Moth = "MobMoth";
    public const string Vox = "MobVox";
    public const string Avali = "MobAvali";
    public const string SlimePerson = "MobSlimePerson";
    public const string Ipc = "MobIPC";

    public static readonly ProtoId<WGBloodChemistryPrototype> Haemocyanin = "WGBloodChemistryHaemocyanin";
    public static readonly ProtoId<WGBloodChemistryPrototype> Haemerythrin = "WGBloodChemistryHaemerythrin";
    public static readonly ProtoId<WGBloodChemistryPrototype> Pinnaglobin = "WGBloodChemistryPinnaglobin";
    public static readonly ProtoId<WGBloodChemistryPrototype> Cryoglobin = "WGBloodChemistryCryoglobin";

    /// <summary>The share of a full bloodstream drained: enough to regenerate all run, little enough to stay conscious.</summary>
    public const float DrainFraction = 0.2f;

    /// <summary>Hunger in the Okay band a mob spawns in, short of the full stomach a fed route needs.</summary>
    public const float FedHunger = 145f;

    /// <summary>Hunger in the Overfed band, where a fed route holds, and far enough above Okay to stay there all run.</summary>
    public const float FullHunger = 190f;

    /// <summary>Thirst in the Okay band, short of the full hydration a hydrated route needs.</summary>
    public const float HydratedThirst = 440f;

    /// <summary>A test map with station air whose grid the cleanup leaves alone.</summary>
    public static async Task<TestMapData> CreateMap(TestPair pair)
    {
        var map = await WolfmedGameTest.CreateTestMap(pair);
        await pair.Server.WaitPost(() => pair.Server.EntMan.EnsureComponent<CleanupImmuneComponent>(map.Grid.Owner));
        return map;
    }

    /// <summary>
    /// Spawns a mob, gives it a picked chemistry, sets its hunger and thirst the same as every other subject's, drains
    /// part of its blood and then injects a reagent. Draining first: spilt blood takes chemicals with it.
    /// </summary>
    public static EntityUid Subject(IEntityManager entMan, string prototype, TestMapData map,
        ProtoId<WGBloodChemistryPrototype>? pick = null, string? reagent = null, int amount = 10, bool drain = true)
    {
        var mob = entMan.SpawnAttachedTo(prototype, map.GridCoords);
        if (pick != null)
        {
            entMan.System<WGBloodChemistrySystem>().Apply(mob, pick);
            Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(mob), $"{pick} was not applied to {entMan.ToPrettyString(mob)}.");
        }

        Nourish(entMan, mob, FedHunger);
        if (drain)
            Drain(entMan, mob);

        if (reagent != null)
            Inject(entMan, mob, reagent, amount);

        return mob;
    }

    public static void Nourish(IEntityManager entMan, EntityUid mob, float hunger)
    {
        if (entMan.TryGetComponent(mob, out HungerComponent? hungerComp))
            entMan.System<HungerSystem>().SetHunger(mob, hunger, hungerComp);

        if (entMan.TryGetComponent(mob, out ThirstComponent? thirst))
            entMan.System<ThirstSystem>().SetThirst(mob, thirst, HydratedThirst);
    }

    public static void Drain(IEntityManager entMan, EntityUid mob)
    {
        var stream = entMan.GetComponent<BloodstreamComponent>(mob);
        Assert.That(entMan.System<BloodstreamSystem>().TryModifyBloodLevel(mob, -(stream.BloodMaxVolume * DrainFraction), stream),
            $"Could not drain {entMan.ToPrettyString(mob)}.");
    }

    public static void Inject(IEntityManager entMan, EntityUid mob, string reagent, int amount)
    {
        Assert.That(entMan.System<BloodstreamSystem>().TryAddToChemicals(mob, new Solution(reagent, FixedPoint2.New(amount))),
            $"Could not inject {reagent} into {entMan.ToPrettyString(mob)}.");
    }

    public static Solution BloodSolution(IEntityManager entMan, EntityUid mob)
    {
        var stream = entMan.GetComponent<BloodstreamComponent>(mob);
        Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(mob, stream.BloodSolutionName, out _, out var blood),
            $"{entMan.ToPrettyString(mob)} has no blood solution.");
        return blood!;
    }

    public static FixedPoint2 Blood(IEntityManager entMan, EntityUid mob) => BloodSolution(entMan, mob).Volume;

    public static FixedPoint2 Damage(IEntityManager entMan, EntityUid mob, string type)
    {
        return entMan.GetComponent<DamageableComponent>(mob).Damage.DamageDict.GetValueOrDefault(type);
    }
}
