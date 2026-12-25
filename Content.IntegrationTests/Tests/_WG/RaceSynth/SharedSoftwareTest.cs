#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.RaceSlime;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Biotype;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSynth.Software;
using Content.Server._WG.Synthetics;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>Programs outside a Synth: in an IPC, in a Protogen of flesh or with a synthetic body, and in nobody else.</summary>
[TestFixture]
[TestOf(typeof(WGSynthSoftwareSystem))]
public sealed class SharedSoftwareTest : WolfmedGameTest
{
    private const string Batch = "WGProgramBatch";
    private const string TwoHands = "WGProgramTwoHands";
    private const string HeatRouting = "WGProgramHeatRouting";
    private const string Brownout = "WGProgramBrownout";
    private const string Channel = "Trinary";

    public override PoolSettings PoolSettings => PsDisconnected;

    private TestMapData _map = default!;
    private EntityUid _body;

    private WGSynthSoftwareSystem Software => SEntMan.System<WGSynthSoftwareSystem>();
    private WGChassisPanelSystem Panel => SEntMan.System<WGChassisPanelSystem>();
    private HungerSystem Hunger => SEntMan.System<HungerSystem>();
    private WGSynthCoreComponent Core => CoreOf(_body).Comp;

    private Entity<WGSynthMemoryComponent> Memory(EntityUid body) => (body, SEntMan.GetComponent<WGSynthMemoryComponent>(body));

    private Entity<WGSynthCoreComponent> CoreOf(EntityUid body)
    {
        Assert.That(Software.TryGetCore(Memory(body), out var core), Is.True, "the body has no core.");
        return core;
    }

    /// <summary>Places a body and gives its cell and its actions time to settle.</summary>
    private async Task Arrive(string prototype)
    {
        _map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, _map);
            _body = SlimeTestKit.PlaceBody(SEntMan, _map, prototype);
        });
        await RunSeconds(1.5f);
    }

    private void Convert(EntityUid body, WGBiotype biotype, string species)
    {
        SEntMan.System<WGBiotypeSystem>().Apply(body, biotype, Server.ProtoMan.Index<SpeciesPrototype>(species));
    }

    private void SetHunger(float value) => Hunger.SetHunger(_body, value);

    /// <summary>An IPC loads Batch as a Synth does and pays by the same share. The program goes with the brain, closed.</summary>
    [Test]
    public async Task IpcTest()
    {
        await Arrive("MobIPC");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Core.Library.Select(id => id.Id), Is.EqualTo(new[] { Brownout }));
            Assert.That(SEntMan.HasComponent<WGProgramActionComponent>(_body), Is.False, "it has the panel and a window besides.");
            Software.Learn(Memory(_body), Batch);
            Assert.That(Software.TryStartLoad(Memory(_body), Batch), Is.True);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(_body), Is.True);
            Assert.That(SEntMan.GetComponent<SiliconComponent>(_body).WgDrawShare, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(SEntMan.HasComponent<WGProgramAppetiteComponent>(_body), Is.False);
            Assert.That(Panel.BuildState(_body).Synth?.Software?.Programs.Single(program => program.Id == Batch).Running, Is.True);

            var core = CoreOf(_body);
            var bodies = SEntMan.System<SharedBodySystem>();
            var torso = SEntMan.GetComponent<TransformComponent>(core).ParentUid;
            Assert.That(bodies.RemoveOrgan(core), Is.True);
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(_body), Is.False, "it runs without a brain.");
            Assert.That(SEntMan.HasComponent<WGSynthMemoryComponent>(_body), Is.False);
            Assert.That(SEntMan.GetComponent<SiliconComponent>(_body).WgDrawShare, Is.EqualTo(1f).Within(0.001f));

            Assert.That(bodies.InsertOrgan(torso, core, "posbrain"), Is.True);
            Assert.That(Core.Active, Is.Empty);
            Assert.That(Core.Library.Any(id => id.Id == Batch), Is.True, "the brain forgot it.");
        });
    }

    /// <summary>A Protogen of flesh runs Batch from a window of its own, and grows hungry twice as fast.</summary>
    [Test]
    public async Task FleshProtogenTest()
    {
        await Arrive("MobProtogen");
        var before = 0f;
        var usual = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Core.Library, Is.Empty);
            Assert.That(SEntMan.HasComponent<WGChassisComponent>(_body), Is.False);
            Assert.That(SEntMan.GetComponent<WGProgramActionComponent>(_body).Action, Is.Not.Null, "nothing opens its programs.");
            SetHunger(120f);
            Software.Learn(Memory(_body), Batch);
            Assert.That(Software.TryStartLoad(Memory(_body), Batch), Is.True);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(_body), Is.True);
            Assert.That(SEntMan.GetComponent<WGProgramAppetiteComponent>(_body).Share, Is.EqualTo(1f).Within(0.001f));
            var hunger = SEntMan.GetComponent<HungerComponent>(_body);
            before = Hunger.GetHunger(hunger);
            usual = hunger.ActualDecayRate * 30f;
        });
        await RunSeconds(30);
        await Server.WaitAssertion(() =>
        {
            var lost = before - Hunger.GetHunger(SEntMan.GetComponent<HungerComponent>(_body));
            Assert.That(lost, Is.EqualTo(usual * 2f).Within(usual * 0.5f));

            // A second one takes the rest of the memory and costs the same again.
            Software.Learn(Memory(_body), TwoHands);
            Assert.That(Software.Run(Memory(_body), TwoHands), Is.True);
            Assert.That(SEntMan.GetComponent<WGProgramAppetiteComponent>(_body).Share, Is.EqualTo(2f).Within(0.001f));

            Software.Close(Memory(_body), Batch);
            Software.Close(Memory(_body), TwoHands);
            Assert.That(SEntMan.HasComponent<WGProgramAppetiteComponent>(_body), Is.False, "it pays for nothing.");
        });
    }

    /// <summary>What needs a chassis is refused on flesh, with the reason on its row. A starving Protogen runs nothing.</summary>
    [Test]
    public async Task FleshRefusesTest()
    {
        await Arrive("MobProtogen");
        await Server.WaitAssertion(() =>
        {
            SetHunger(120f);
            foreach (var program in new[] { HeatRouting, Brownout })
            {
                Software.Learn(Memory(_body), program);
                Assert.That(Software.TryStartLoad(Memory(_body), program), Is.False, $"{program} loads.");
                Assert.That(Software.Run(Memory(_body), program), Is.False, $"{program} runs.");
            }

            var entry = Software.BuildEntry(Memory(_body), CoreOf(_body));
            Assert.That(entry.Flesh, Is.True);
            Assert.That(entry.Programs.Count(program => program.Refusal.Length > 0 && program.RefusalTip.Length > 0), Is.EqualTo(2));

            Software.Learn(Memory(_body), Batch);
            Assert.That(Software.Run(Memory(_body), Batch), Is.True);
            SetHunger(20f);
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Core.Active, Is.Empty, "it runs on an empty stomach.");
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(_body), Is.False);
            Assert.That(Software.TryStartLoad(Memory(_body), Batch), Is.False);
        });
    }

    /// <summary>A Protogen with a synthetic body has programs on its panel and no fittings, and what the old brain ran is gone.</summary>
    [Test]
    public async Task ConvertedProtogenTest()
    {
        await Arrive("MobProtogen");
        await Server.WaitAssertion(() =>
        {
            SetHunger(120f);
            Software.Learn(Memory(_body), Batch);
            Assert.That(Software.Run(Memory(_body), Batch), Is.True);

            Convert(_body, WGBiotype.Synthetic, "Protogen");
            Assert.That(SEntMan.HasComponent<WGBatchComponent>(_body), Is.False, "the old brain's program runs on.");
            Assert.That(SEntMan.HasComponent<WGProgramAppetiteComponent>(_body), Is.False);
            Assert.That(SEntMan.HasComponent<WGProgramActionComponent>(_body), Is.False);

            var panel = Panel.BuildState(_body).Synth;
            Assert.That(panel?.Software, Is.Not.Null, "its panel has no programs.");
            Assert.That(panel!.Spare, Is.Null);
            Assert.That(panel.Coil, Is.Null);
            Assert.That(panel.Converter, Is.Null);
            Assert.That(Software.Run(Memory(_body), Brownout), Is.True);

            Convert(_body, WGBiotype.Organic, "Protogen");
            Assert.That(SEntMan.HasComponent<WGBrownoutComponent>(_body), Is.False);
            Assert.That(SEntMan.HasComponent<WGProgramActionComponent>(_body), Is.True);
            Assert.That(Core.Library, Is.Empty);
        });
    }

    /// <summary>A Human with a synthetic body has a positronic brain and no programs, and a stick does nothing for them. Nor has an IPC of flesh any.</summary>
    [Test]
    public async Task NobodyElseTest()
    {
        await Arrive("MobHuman");
        EntityUid stick = default;
        await Server.WaitAssertion(() =>
        {
            Convert(_body, WGBiotype.Synthetic, "Human");
            Assert.That(SEntMan.HasComponent<WGSynthMemoryComponent>(_body), Is.False);
            Assert.That(SEntMan.HasComponent<WGProgramActionComponent>(_body), Is.False);
            Assert.That(Panel.BuildState(_body).Synth, Is.Null);

            stick = SEntMan.SpawnAttachedTo("WGProgramStickBatch", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_body, stick), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(stick, new UseInHandEvent(_body));

            var ipc = SlimeTestKit.PlaceBody(SEntMan, _map, "MobIPC", 1f);
            Convert(ipc, WGBiotype.Organic, "IPC");
            Assert.That(SEntMan.HasComponent<WGSynthMemoryComponent>(ipc), Is.False);
            Assert.That(SEntMan.HasComponent<WGProgramActionComponent>(ipc), Is.False);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(stick), Is.True, "a Human read it in."));
    }

    /// <summary>Whether the Trinary module is here, which builds the channel into IPCs and Protogens. By name, as it may not be.</summary>
    private bool TrinaryBuiltIn => Server.ResolveDependency<IComponentFactory>().TryGetRegistration("WGTrinary", out _);

    private bool HasChannel(EntityUid body) =>
        SEntMan.TryGetComponent(body, out ActiveRadioComponent? radio) && radio.Channels.Contains(Channel);

    /// <summary>IPCs and Protogens can share programs as they come, once something builds the channel into them.</summary>
    [Test]
    public async Task ChannelTest([Values("MobIPC", "MobProtogen")] string prototype)
    {
        await Arrive(prototype);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HasChannel(_body), Is.EqualTo(TrinaryBuiltIn));
            Assert.That(Software.BuildEntry(Memory(_body), CoreOf(_body)).Linked, Is.EqualTo(TrinaryBuiltIn));
        });
    }

    /// <summary>A Synth's program is copied to a Protogen over Trinary. Without the channel the Protogen can neither offer nor ask.</summary>
    [Test]
    public async Task CopyTest()
    {
        await Arrive("MobProtogen");
        EntityUid synth = default;
        await Server.WaitPost(() => synth = SlimeTestKit.PlaceBody(SEntMan, _map, "MobSynth", 1f));
        await RunSeconds(1.5f);

        var players = await Server.AddDummySessions(2);
        await Server.WaitAssertion(() =>
        {
            Server.PlayerMan.SetAttachedEntity(players[0], _body);
            Server.PlayerMan.SetAttachedEntity(players[1], synth);
            SetHunger(120f);
            if (!TrinaryBuiltIn)
                SEntMan.EnsureComponent<ActiveRadioComponent>(_body).Channels.Add(Channel);

            Software.Learn(Memory(synth), Batch);
            Assert.That(Software.SetOffer(Memory(synth), Batch), Is.True);
            Assert.That(Software.BuildEntry(Memory(_body), CoreOf(_body)).Offers, Has.Count.EqualTo(1));
            Assert.That(Software.TryRequest(Memory(_body), synth), Is.True);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept((synth, null), "WGProgramAsk"), Is.True, "the Synth wasn't asked.");
            Assert.That(SEntMan.HasComponent<WGProgramCopyComponent>(_body), Is.True);
        });
        await RunSeconds(63);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Core.Library.Any(id => id.Id == Batch), Is.True, "the copy didn't arrive.");
            Assert.That(CoreOf(synth).Comp.Library.Any(id => id.Id == Batch), Is.True);

            SEntMan.GetComponent<ActiveRadioComponent>(_body).Channels.Remove(Channel);
            Software.Learn(Memory(synth), HeatRouting);
            Assert.That(Software.SetOffer(Memory(synth), HeatRouting), Is.True);
            var entry = Software.BuildEntry(Memory(_body), CoreOf(_body));
            Assert.That(entry.Linked, Is.False);
            Assert.That(entry.Offers, Is.Empty);
            Assert.That(Software.TryRequest(Memory(_body), synth), Is.False, "it asks without the channel.");
            Assert.That(Software.SetOffer(Memory(_body), Batch), Is.False, "it offers without the channel.");
        });
    }
}
