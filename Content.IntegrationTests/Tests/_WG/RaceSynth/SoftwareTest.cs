#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.RaceSynth.Software;
using Content.Server._WG.Synthetics;
using Content.Server.Construction.Components;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>The programs on a Synth's core: memory, draw, and that Batch and Two hands only do what a click could.</summary>
[TestFixture]
[TestOf(typeof(WGSynthSoftwareSystem))]
public sealed class SoftwareTest : SynthGameTest
{
    private const string Batch = "WGProgramBatch";
    private const string TwoHands = "WGProgramTwoHands";
    private const string HeatRouting = "WGProgramHeatRouting";
    private const string Brownout = "WGProgramBrownout";

    private WGSynthSoftwareSystem Software => SEntMan.System<WGSynthSoftwareSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private Entity<WGSynthMemoryComponent> Memory => (Synth, SEntMan.GetComponent<WGSynthMemoryComponent>(Synth));
    private float DrawShare => SEntMan.GetComponent<SynthBatteryComponent>(Synth).WgDrawShare;

    private List<Content.Shared.DoAfter.DoAfter> Jobs => SEntMan.GetComponent<DoAfterComponent>(Synth).DoAfters.Values
        .Where(job => !job.Cancelled && !job.Completed).ToList();

    private WGSynthCoreComponent Core
    {
        get
        {
            Assert.That(Software.TryGetCore(Memory, out var core), Is.True, "the Synth has no core.");
            return core.Comp;
        }
    }

    private void Run(string program)
    {
        Software.Learn(Memory, program);
        Assert.That(Software.Run(Memory, program), Is.True, $"{program} didn't load.");
    }

    /// <summary>Puts something in a hand and makes that hand the active one.</summary>
    private EntityUid Hold(string prototype)
    {
        var item = Here(prototype);
        Assert.That(Hands.TryPickupAnyHand(Synth, item), Is.True);
        Swap(item);
        return item;
    }

    private void Swap(EntityUid item)
    {
        Hands.SetActiveHand(Synth, Hands.EnumerateHands(Synth).First(hand => hand.HeldEntity == item));
        Assert.That(Hands.GetActiveItem(Synth), Is.EqualTo(item));
    }

    private void Click(EntityUid target)
    {
        SEntMan.System<SharedInteractionSystem>()
            .UserInteraction(Synth, SEntMan.GetComponent<TransformComponent>(target).Coordinates, target);
    }

    /// <summary>Three girders around the Synth, all in reach.</summary>
    private EntityUid[] Girders()
    {
        return new[] { new Vector2(1.5f, 0.5f), new Vector2(-0.5f, 0.5f), new Vector2(0.5f, 1.5f) }
            .Select(at => SEntMan.SpawnAttachedTo("Girder", Map.GridCoords.Offset(at)))
            .ToArray();
    }

    /// <summary>Every name on the job list is an event that exists, so a rename doesn't quietly drop a job.</summary>
    [Test]
    public async Task JobNamesTest()
    {
        await Server.WaitAssertion(() =>
        {
            var events = Server.ResolveDependency<IReflectionManager>().GetAllChildren<DoAfterEvent>().Select(type => type.Name).ToHashSet();
            foreach (var jobs in Server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGSynthJobsPrototype>())
                Assert.That(jobs.Events.Where(name => !events.Contains(name)), Is.Empty);
        });
    }

    /// <summary>Brownout comes with the core. Loading takes five seconds, memory runs out, and a reboot closes everything.</summary>
    [Test]
    public async Task MemoryTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Core.Library.Select(id => id.Id), Is.EqualTo(new[] { Brownout }));
            Software.Learn(Memory, Batch);
            Assert.That(Software.TryStartLoad(Memory, Batch), Is.True);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(Core.Active, Is.Empty, "it loaded in under 5 seconds."));
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(Synth), Is.True);
            Assert.That(DrawShare, Is.EqualTo(1.25f).Within(0.001f));

            Run(TwoHands);
            Assert.That(DrawShare, Is.EqualTo(1.5f).Within(0.001f));
            Assert.That(Software.Run(Memory, Brownout), Is.False, "five blocks went into four.");

            SEntMan.System<WGChassisPanelSystem>().FinishReboot(Synth);
            Assert.That(Core.Active, Is.Empty);
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(Synth), Is.False);
            Assert.That(SEntMan.HasComponent<WGTwoHandsComponent>(Synth), Is.False);
            Assert.That(DrawShare, Is.EqualTo(1f).Within(0.001f));
            Assert.That(Core.Library, Has.Count.EqualTo(3), "the reboot cost the library.");
        });
    }

    /// <summary>Standing still cuts the draw to a quarter, and a step brings it back.</summary>
    [Test]
    public async Task BrownoutTest()
    {
        await Arrive();
        await Server.WaitPost(() => Run(Brownout));
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(DrawShare, Is.EqualTo(0.25f).Within(0.001f));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(Synth, Map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
        });

        // It looks once a second, and cuts the draw again at the look after that. So each tick is watched for the step.
        var back = false;
        for (var i = 0; i < 40 && !back; i++)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() => back = MathF.Abs(DrawShare - 1f) < 0.001f);
        }

        Assert.That(back, Is.True, "a step didn't bring the draw back.");
    }

    /// <summary>One click builds every wall in reach, each for its own two sheets.</summary>
    [Test]
    public async Task BatchBuildsARowTest()
    {
        await Arrive();
        var girders = new EntityUid[0];
        EntityUid steel = default;
        await Server.WaitAssertion(() =>
        {
            Run(Batch);
            girders = Girders();
            steel = Hold("SheetSteel10");
            Click(girders[0]);
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(girders.Count(girder => SEntMan.EntityExists(girder)), Is.Zero, "a girder in reach was left.");
            Assert.That(SEntMan.GetComponent<StackComponent>(steel).Count, Is.EqualTo(4), "the walls weren't paid for one by one.");
            Assert.That(SEntMan.HasComponent<WGBatchRunComponent>(Synth), Is.False, "it still looks for more.");
        });
    }

    /// <summary>A step ends the run: the job at hand stops and nothing follows it.</summary>
    [Test]
    public async Task BatchStopsWhenMovedTest()
    {
        await Arrive();
        var girders = new EntityUid[0];
        await Server.WaitAssertion(() =>
        {
            Run(Batch);
            girders = Girders();
            Hold("SheetSteel10");
            Click(girders[0]);
        });

        // Past the first wall and into the second, whatever the Synth's own speed at it.
        for (var i = 0; i < 100 && girders.Count(girder => SEntMan.EntityExists(girder)) == 3; i++)
            await RunTicksSync(5);

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>()
            .SetCoordinates(Synth, Map.GridCoords.Offset(new Vector2(0.5f, -0.5f))));
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(girders.Count(girder => SEntMan.EntityExists(girder)), Is.EqualTo(2));
            Assert.That(SEntMan.HasComponent<WGBatchRunComponent>(Synth), Is.False);
        });
    }

    /// <summary>Taking a wall down is breaking in: it is no job for either program. Building one is.</summary>
    [Test]
    public async Task TakingApartIsNoJobTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var build = SEntMan.System<WGSynthBuildJobSystem>();
            var wall = Beside("WallSolid");
            var girder = Beside("Girder", -1f);
            Assert.That(build.TakesApart((wall, SEntMan.GetComponent<ConstructionComponent>(wall)), Here("Welder")), Is.True);
            Assert.That(build.TakesApart((girder, SEntMan.GetComponent<ConstructionComponent>(girder)), Here("SheetSteel1")), Is.False);
        });
    }

    /// <summary>With Two hands a job goes on when the hands swap, and both are slowed. Without it the first stops.</summary>
    [Test]
    public async Task TwoHandsTest([Values] bool loaded)
    {
        await Arrive();
        var girders = new EntityUid[0];
        EntityUid steel = default;
        await Server.WaitAssertion(() =>
        {
            if (loaded)
                Run(TwoHands);

            girders = Girders();
            steel = Hold("SheetSteel10");
            Hold("SheetPlasteel10");
            Click(girders[0]);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Jobs, Has.Count.EqualTo(1), "Precondition: the first job runs.");
            Swap(steel);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Jobs, Has.Count.EqualTo(loaded ? 1 : 0));
            if (loaded)
                Click(girders[1]);
        });
        if (!loaded)
            return;

        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Jobs, Has.Count.EqualTo(2));
            Assert.That(SEntMan.GetComponent<WGTwoHandsComponent>(Synth).Slowed, Has.Count.EqualTo(2));
        });
    }

    /// <summary>Overclock heat goes into the picked limb until it burns out, then back into the chest.</summary>
    [Test]
    public async Task HeatRoutingTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Run(HeatRouting);
            var routing = SEntMan.GetComponent<WGHeatRoutingComponent>(Synth);
            var programs = SEntMan.System<WGSynthProgramsSystem>();
            for (var i = 0; i < 4 && SEntMan.GetComponent<BodyPartComponent>(routing.Limb!.Value).PartType != BodyPartType.Arm; i++)
                programs.NextLimb((Synth, routing));

            var wounds = SEntMan.System<WoundSystem>();
            var torso = Torso(Synth);
            var limb = routing.Limb!.Value;
            var ticks = 0;
            while (ticks < 40)
            {
                var heat = new WGChassisHeatEvent(torso, WGChassisPanelSystem.OverclockHeat);
                SEntMan.EventBus.RaiseLocalEvent(Synth, ref heat);
                if (heat.Part != limb)
                    break;

                wounds.CreateOrMergeWound(limb, WGChassisPanelSystem.OverheatingWound, WGChassisPanelSystem.OverclockHeat);
                ticks++;
            }

            Assert.That(ticks, Is.InRange(11, 13), "the limb took more or less than the chest would.");

            // Another limb gets none now, by the button or by loading the program again.
            programs.NextLimb((Synth, routing));
            Assert.That(routing.Limb, Is.EqualTo(limb));
            Software.Close(Memory, HeatRouting);
            Run(HeatRouting);
            routing = SEntMan.GetComponent<WGHeatRoutingComponent>(Synth);
            routing.Limb = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(Synth, BodyPartType.Leg).First().Id;
            var next = new WGChassisHeatEvent(torso, WGChassisPanelSystem.OverclockHeat);
            SEntMan.EventBus.RaiseLocalEvent(Synth, ref next);
            Assert.That(next.Part, Is.EqualTo(torso), "a second limb took heat at once.");
        });
    }

    /// <summary>A stick is read in once and leaves a blank.</summary>
    [Test]
    public async Task StickTest()
    {
        await Arrive();
        EntityUid stick = default;
        await Server.WaitPost(() =>
        {
            stick = Hold("WGProgramStickBatch");
            SEntMan.EventBus.RaiseLocalEvent(stick, new UseInHandEvent(Synth));
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Core.Library.Any(id => id.Id == Batch), Is.True);
            Assert.That(SEntMan.EntityExists(stick), Is.False);
            Assert.That(Hands.EnumerateHeld(Synth).Any(held => SEntMan.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID == "WGNeurowareStick"), Is.True);
        });
    }
}
