#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Server.Power.EntitySystems;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>Synths and Protogens give readings and fit maker kits as an IPC does, each with the body it has.</summary>
[TestFixture]
[TestOf(typeof(WGIpcMakerSystem))]
public sealed class MachineBodiesTest : WolfmedGameTest
{
    private static readonly string[] FleshKits = { "WGIpcMakerBishop", "WGIpcMakerHephaestus", "WGIpcMakerZengHu" };

    public override PoolSettings PoolSettings => PsDisconnected;

    private WGIpcMakerSystem Makers => SEntMan.System<WGIpcMakerSystem>();

    [Test]
    public async Task ReadsWhatTheBodyHas()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var readings = SEntMan.System<WGMachineReadingSystem>();
            var synth = Spawn(map, "MobSynth", "Synth");
            var flesh = Spawn(map, "MobProtogen", "Protogen");
            var chassis = Spawn(map, "MobProtogen", "Protogen", WGBiotype.Synthetic);
            foreach (var gauge in Enum.GetValues<WGReadingGauge>())
            {
                Assert.That(readings.HasGauge(synth, gauge), Is.True, $"a Synth can't read {gauge}.");
                Assert.That(readings.HasGauge(chassis, gauge), Is.True, $"a Protogen with a chassis can't read {gauge}.");
                Assert.That(readings.HasGauge(flesh, gauge), Is.EqualTo(gauge is WGReadingGauge.Air or WGReadingGauge.Radiation), $"{gauge}");
            }

            var comp = SEntMan.GetComponent<WGMachineReadingComponent>(flesh);
            Assert.That(readings.TryStart((flesh, comp), WGReadingGauge.Charge), Is.False, "flesh read out a charge.");
            Assert.That(readings.TryStart((flesh, comp), WGReadingGauge.Air), Is.True);
        });
    }

    /// <summary>The Synthetic biotype alone gives none of it, and a machine that picks flesh loses it.</summary>
    [Test]
    public async Task NobodyElseHasThem()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            foreach (var body in new[]
                     {
                         Spawn(map, "MobHuman", "Human", WGBiotype.Synthetic),
                         Spawn(map, "MobSynth", "Synth", WGBiotype.Organic),
                         Spawn(map, "MobIPC", "IPC", WGBiotype.Organic),
                     })
            {
                Assert.That(SEntMan.HasComponent<WGMachineReadingComponent>(body), Is.False);
                Assert.That(SEntMan.HasComponent<WGPatchThroughComponent>(body), Is.False);
                Assert.That(SEntMan.HasComponent<WGServiceRecordComponent>(body), Is.False);
                Assert.That(SEntMan.HasComponent<WGIpcHabitComponent>(body), Is.False);
            }

            // A Protogen keeps them whichever way it goes.
            var protogen = Spawn(map, "MobProtogen", "Protogen", WGBiotype.Synthetic);
            Load(protogen, "Protogen", WGBiotype.Organic);
            Assert.That(SEntMan.HasComponent<WGMachineReadingComponent>(protogen), Is.True);
            Assert.That(SEntMan.HasComponent<WGIpcHabitComponent>(protogen), Is.True);
        });
    }

    [TestCase("MobSynth", "Synth")]
    [TestCase("MobProtogen", "Protogen")]
    public async Task EveryKitFitsAChassis(string mob, string species)
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        await Server.WaitPost(() => body = Spawn(map, mob, species, WGBiotype.Synthetic));
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            var habit = SEntMan.GetComponent<WGIpcHabitComponent>(body);
            var makers = SProtoMan.EnumeratePrototypes<WGIpcMakerPrototype>().ToList();
            Assert.That(makers, Has.Count.EqualTo(7));
            foreach (var maker in makers)
            {
                Assert.That(Makers.TryFit(body, maker.ID), Is.True, maker.ID);
                Assert.That(habit.Active, Is.EqualTo(maker.Habit), maker.ID);
                AssertDrawn(body, maker);
            }
        });
    }

    [Test]
    public async Task SynthThriftAndLooks()
    {
        var map = await CreateTestMap();
        EntityUid synth = default;
        await Server.WaitPost(() => synth = Spawn(map, "MobSynth", "Synth"));
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            var battery = SEntMan.GetComponent<SynthBatteryComponent>(synth);
            var draw = battery.DrawRate;
            var panel = SEntMan.System<WGChassisPanelSystem>();
            Assert.That(panel.TryGetCell(synth, out var cell), Is.True);
            var batteries = SEntMan.System<BatterySystem>();
            Assert.That(batteries.WgFillAmount(cell!.Value.Owner, 100f), Is.EqualTo(100f));

            Assert.That(Makers.TryFit(synth, "WGIpcMakerMorpheus"), Is.True);
            Assert.That(battery.DrawRate, Is.EqualTo(draw * 0.8f).Within(0.001f));
            Assert.That(batteries.WgFillAmount(cell.Value.Owner, 100f), Is.EqualTo(50f).Within(0.01f));

            // A foot that comes off takes the look along, and the habit ends.
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(synth);
            Assert.That(humanoid.CustomBaseLayers.ContainsKey(HumanoidVisualLayers.LFoot), Is.True);
            var foot = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(synth, BodyPartType.Foot, symmetry: BodyPartSymmetry.Left).First().Id;
            Assert.That(panel.TryDetach(synth, foot, synth), Is.True);
            Assert.That(battery.DrawRate, Is.EqualTo(draw).Within(0.001f));
            Assert.That(humanoid.CustomBaseLayers.ContainsKey(HumanoidVisualLayers.LFoot), Is.False, "the next foot would be drawn as a Morpheus one.");
        });
    }

    [Test]
    public async Task FleshTakesNoKitAndProstheticsDo()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var flesh = Spawn(map, "MobProtogen", "Protogen");
            var makers = SProtoMan.EnumeratePrototypes<WGIpcMakerPrototype>().ToList();
            Assert.That(makers, Is.Not.Empty);
            foreach (var maker in makers)
            {
                Assert.That(Makers.TryFit(flesh, maker.ID), Is.False, $"{maker.ID} went on flesh.");
            }

            var one = new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [WGAugmentSlot.LeftArm] = new("WGAugmentCyberLeftArm", "WGAugmentStyleCyborg"),
            };
            var both = new Dictionary<WGAugmentPlace, WGAugmentChoice>(one)
            {
                [WGAugmentSlot.RightArm] = new("WGAugmentCyberRightArm", "WGAugmentStyleCyborg"),
            };

            // One cybernetic arm is half a pair.
            var half = Spawn(map, "MobProtogen", "Protogen", augments: one);
            Assert.That(Makers.TryFit(half, "WGIpcMakerBishop"), Is.False, "a kit went on one machine arm and one of flesh.");

            foreach (var kit in FleshKits)
            {
                var armed = Spawn(map, "MobProtogen", "Protogen", augments: both);
                Assert.That(Makers.TryFit(armed, "WGIpcMakerXion"), Is.False, "a leg kit went on legs of flesh.");
                Assert.That(Makers.TryFit(armed, "WGIpcMakerWardTakahashi"), Is.False, "a kit that does nothing here went on.");
                Assert.That(Makers.TryFit(armed, kit), Is.True, kit);
                var maker = SProtoMan.Index<WGIpcMakerPrototype>(kit);
                Assert.That(SEntMan.GetComponent<WGIpcHabitComponent>(armed).Active, Is.EqualTo(maker.Habit));
                AssertDrawn(armed, maker);
            }
        });
    }

    private void AssertDrawn(EntityUid body, WGIpcMakerPrototype maker)
    {
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(body);
        var style = SProtoMan.Index(maker.Style);
        var sprites = style.Sprites.Values.Concat(style.Digitigrade.Values).Concat(style.Fitted.Values).Select(sprite => sprite.Id).ToList();
        Assert.That(maker.Limbs, Is.Not.Empty);
        foreach (var layer in maker.Limbs.Keys)
        {
            Assert.That(humanoid.CustomBaseLayers.TryGetValue(layer, out var drawn), Is.True, $"{maker.ID} doesn't show on {layer}.");
            Assert.That(sprites, Does.Contain(drawn.Id?.Id ?? string.Empty), $"{layer} is drawn as something else.");
        }
    }

    private EntityUid Spawn(
        TestMapData map,
        string mob,
        string species,
        WGBiotype biotype = WGBiotype.Default,
        Dictionary<WGAugmentPlace, WGAugmentChoice>? augments = null)
    {
        var uid = SEntMan.SpawnAttachedTo(mob, map.GridCoords);
        Load(uid, species, biotype, augments);
        return uid;
    }

    private void Load(EntityUid uid, string species, WGBiotype biotype, Dictionary<WGAugmentPlace, WGAugmentChoice>? augments = null)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithBiotype(biotype);
        if (augments != null)
            profile = profile.WithAugments(augments);

        SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(uid, profile);
    }
}
