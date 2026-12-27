using Content.Server._WG.WolfChem.Narcotics;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server._WG.Synthetics;
using Content.Server.Body.Components;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.WolfChem.Neuroware;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Drunk;
using Content.Shared.FixedPoint;
using Content.Shared.Tag;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Neuroware;

/// <summary>
/// A stick loads only into a host and feeds its profile at the stick's integrity with the drug's rush, copies lose
/// integrity and wear their source, a blank reads a drug in at its grade, and a panel reboot clears what is running.
/// </summary>
[TestFixture]
[TestOf(typeof(WGNeurowareSystem))]
public sealed class NeurowareTest
{
    private const string Profile = "WGCocaine";

    [Test]
    public async Task LoadCopyRebootTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid host = default;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var intox = server.System<WGIntoxicationSystem>();
            var body = server.System<SharedBodySystem>();
            var appearance = server.System<SharedAppearanceSystem>();

            Entity<WGNeurowareStickComponent> Stick(string proto)
            {
                var uid = entMan.SpawnAttachedTo(proto, map.GridCoords);
                return (uid, entMan.GetComponent<WGNeurowareStickComponent>(uid));
            }

            var organic = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            host = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.AddComponent<WGNeurowareHostComponent>(body.GetBodyOrganEntityComps<BrainComponent>(host)[0].Owner);

            var stick = Stick("WGNeurowareStickWhiteline");
            Assert.That(neuro.Load(stick, organic, organic), Is.False, "An organic brain has no port.");
            Assert.That(neuro.Load(stick, host, host), Is.True);
            Assert.That(stick.Comp.Loads, Is.EqualTo(2));

            neuro.Tick(1f);
            Assert.That(intox.GetLevel(host, Profile), Is.EqualTo(stick.Comp.Rate * stick.Comp.Integrity).Within(0.001f),
                "A program feeds its rate each second.");
            intox.Tick(1f);
            Assert.That(intox.GetLevel(host, Profile), Is.GreaterThan(stick.Comp.Rate * 2f),
                "A program's dose gives the drug's rush.");

            var copy = Stick("WGNeurowareStick");
            var copyOfCopy = Stick("WGNeurowareStick");
            Assert.That(neuro.TryCopy(stick, copy, null), Is.True);
            Assert.That(neuro.TryCopy(copy, copyOfCopy, null), Is.True);
            Assert.That(neuro.TryCopy(stick, copy, null), Is.False, "Only a blank takes a copy.");
            Assert.That(stick.Comp.Loads, Is.EqualTo(1), "A copy spends a load of its source.");
            Assert.That(copyOfCopy.Comp.Loads, Is.EqualTo(1));
            Assert.That(copy.Comp.Loads, Is.EqualTo(0), "A copy's one load goes into its own copy.");
            Assert.That(neuro.TryCopy(copy, Stick("WGNeurowareStick"), null), Is.False, "A spent stick has nothing to copy.");
            Assert.Multiple(() =>
            {
                Assert.That(stick.Comp.Integrity, Is.EqualTo(0.9f).Within(0.001f), "A copy wears its source.");
                Assert.That(copy.Comp.Integrity, Is.EqualTo(0.85f * 0.9f).Within(0.001f));
                Assert.That(copyOfCopy.Comp.Integrity, Is.EqualTo(0.7225f).Within(0.001f), "Each generation loses 15%.");
                Assert.That(appearance.TryGetData<bool>(copy, WGNeurowareStickVisuals.Copied, out var taped) && taped,
                    Is.True, "A written blank shows its tape.");
            });

            server.System<WGChassisPanelSystem>().FinishReboot(host);
            Assert.That(intox.GetLevel(host, Profile), Is.EqualTo(0f), "A reboot clears the levels.");
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGNeurowareComponent>(host), Is.False, "A reboot stops running programs.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An organic body with a jack runs a stick, gets drunk on a bar program and stays open to chemical doses.</summary>
    [Test]
    public async Task NeuralJackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var intox = server.System<WGIntoxicationSystem>();
            var organic = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.AddComponents(organic, server.ProtoMan.Index<TraitPrototype>("WGNeuralJack").Components, false);

            foreach (var proto in new[] { "WGNeurowareStickWhiteline", "WGNeurowareStickBooze" })
            {
                var stick = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Assert.That(neuro.Load((stick, entMan.GetComponent<WGNeurowareStickComponent>(stick)), organic, organic), Is.True);
            }

            neuro.Tick(5f);
            Assert.Multiple(() =>
            {
                Assert.That(intox.GetLevel(organic, Profile), Is.GreaterThan(0f), "the program gave no level.");
                Assert.That(entMan.HasComponent<DrunkComponent>(organic), Is.True, "a bar program left the body sober.");
                Assert.That(intox.IsNeurowareHost(organic), Is.False, "a jack must not turn chemical doses off.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EncodeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var neuro = server.System<WGNeurowareSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            var tags = server.System<TagSystem>();

            Entity<WGNeurowareStickComponent> Blank()
            {
                var uid = entMan.SpawnAttachedTo("WGNeurowareStick", map.GridCoords);
                return (uid, entMan.GetComponent<WGNeurowareStickComponent>(uid));
            }

            // Ten units of cocaine at 60%: more than one full load of 8, so two loads of 5.
            var baggie = entMan.SpawnAttachedTo("WGBaggieCocaine", map.GridCoords);
            Assert.That(solutions.TryGetSolution(baggie, "baggie", out var bag, out var bagSolution), Is.True);
            bagSolution!.SetPurity("WGCocaine", 0.6f);
            var stick = Blank();
            Assert.That(neuro.Encode(stick, baggie, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(stick.Comp.Profile?.Id, Is.EqualTo("WGCocaine"));
                Assert.That(stick.Comp.Integrity, Is.EqualTo(0.6f).Within(0.001f), "Integrity is the drug's grade.");
                Assert.That(stick.Comp.Loads, Is.EqualTo(2));
                Assert.That(stick.Comp.Amount, Is.EqualTo(5f).Within(0.001f), "No load is larger than a full one.");
                Assert.That(bag!.Value.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero), "The drug is used up.");
                Assert.That(entMan.IsQueuedForDeletion(baggie), Is.False, "A vessel is left empty.");
                Assert.That(tags.HasTag(stick, WGNarcoticGoodsSystem.Tag), Is.True, "A written blank is a narcotic.");
            });
            Assert.That(neuro.Encode(stick, entMan.SpawnAttachedTo("WGBaggieCocaine", map.GridCoords), null), Is.False,
                "Only a blank reads a drug in.");

            // A rock is one small load, and goes with its drug.
            var rock = entMan.SpawnAttachedTo("WGCrackRock", map.GridCoords);
            var small = Blank();
            Assert.That(neuro.Encode(small, rock, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(small.Comp.Loads, Is.EqualTo(1));
                Assert.That(small.Comp.Amount, Is.EqualTo(5f).Within(0.001f));
                Assert.That(entMan.IsQueuedForDeletion(rock), Is.True, "A solid is used up with its drug.");
            });

            // A beaker of meth fills three full loads of Burst and keeps the rest.
            var beaker = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var glass, out _), Is.True);
            solutions.TryAddReagent(glass!.Value, "Desoxyephedrine", FixedPoint2.New(50));
            var full = Blank();
            Assert.That(neuro.Encode(full, beaker, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(full.Comp.Profile?.Id, Is.EqualTo("WGCrystal"));
                Assert.That(full.Comp.Loads, Is.EqualTo(WGNeurowareSystem.EncodeLoads));
                Assert.That(full.Comp.Amount, Is.EqualTo(10f).Within(0.001f));
                Assert.That(full.Comp.Integrity, Is.EqualTo(1f).Within(0.001f), "Standard grade reads in whole.");
                Assert.That(glass.Value.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(20)));
            });

            // Hash reads in as Idle, which is legal like hash, and so are its copies.
            var hash = Blank();
            Assert.That(neuro.Encode(hash, entMan.SpawnAttachedTo("WGHashBrick", map.GridCoords), null), Is.True);
            var hashCopy = Blank();
            Assert.That(neuro.TryCopy(hash, hashCopy, null), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(hash.Comp.Profile?.Id, Is.EqualTo("WGCannabis"));
                Assert.That(tags.HasTag(hash, WGNarcoticGoodsSystem.Tag), Is.False, "An Idle stick is legal.");
                Assert.That(tags.HasTag(hashCopy, WGNarcoticGoodsSystem.Tag), Is.False, "So is a copy of one.");
            });

            var water = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
            solutions.TryGetSolution(water, "beaker", out var wet, out _);
            solutions.TryAddReagent(wet!.Value, "Water", FixedPoint2.New(30));
            solutions.TryAddReagent(wet.Value, "Desoxyephedrine", FixedPoint2.New(0.5));
            Assert.That(neuro.Encode(Blank(), water, null), Is.False, "A trace is too little to read.");
        });

        await pair.CleanReturnAsync();
    }
}
