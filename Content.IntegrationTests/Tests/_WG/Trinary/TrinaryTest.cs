#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Trinary;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.Biotype;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Trinary;

/// <summary>Every machine person, cyborg and ship AI is on Trinary, nobody else is, and no line comes twice.</summary>
[TestFixture]
[TestOf(typeof(WGTrinarySystem))]
public sealed class TrinaryTest : WolfmedGameTest
{
    private const string Channel = "Trinary";

    [Test]
    public async Task MachinesHearEachOther()
    {
        var map = await CreateTestMap();
        var people = new Dictionary<string, EntityUid>();
        var machines = new Dictionary<string, EntityUid>();
        EntityUid headset = default;

        await Server.WaitPost(() =>
        {
            people["IPC"] = Spawn(map, "MobIPC", "IPC");
            people["Synth"] = Spawn(map, "MobSynth", "Synth");
            people["Protogen"] = Spawn(map, "MobProtogen", "Protogen");
            people["Protogen with a chassis"] = Spawn(map, "MobProtogen", "Protogen", WGBiotype.Synthetic);
            people["Human with a chassis"] = Spawn(map, "MobHuman", "Human", WGBiotype.Synthetic);
            foreach (var (name, uid) in people)
            {
                machines[name] = uid;
            }

            machines["cyborg"] = SEntMan.SpawnAttachedTo("BorgChassisGeneric", map.GridCoords);
            foreach (var uid in machines.Values)
            {
                SEntMan.EnsureComponent<WGTrinaryProbeComponent>(uid);
            }

            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            headset = SEntMan.SpawnAttachedTo("ClothingHeadsetGrey", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(human, headset, "ears", silent: true, force: true), Is.True);
            SEntMan.EnsureComponent<WGTrinaryProbeComponent>(headset);
        });
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            foreach (var (speaker, uid) in people)
            {
                foreach (var listener in machines.Values)
                {
                    SEntMan.GetComponent<WGTrinaryProbeComponent>(listener).Heard = 0;
                }

                SEntMan.System<ChatSystem>().TrySendInGameICMessage(uid, $":] this is {speaker}", InGameICChatType.Speak, ChatTransmitRange.Normal);
                foreach (var (name, listener) in machines)
                {
                    Assert.That(SEntMan.GetComponent<WGTrinaryProbeComponent>(listener).Heard, Is.EqualTo(1), $"{speaker} to {name}.");
                }
            }

            Assert.That(SEntMan.GetComponent<WGTrinaryProbeComponent>(headset).Heard, Is.Zero, "a plain headset picks up Trinary.");
        });
    }

    /// <summary>It goes with the biotype, except where the species has it, and leaves the other channels alone.</summary>
    [Test]
    public async Task FollowsTheBody()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = Spawn(map, "MobHuman", "Human");
            Assert.That(IsOn(human), Is.False);
            Load(human, "Human", WGBiotype.Synthetic);
            Assert.That(IsOn(human), Is.True);
            Assert.That(Has(human, "Traffic"), Is.True, "it took the place of shortband.");
            Assert.That(Has(human, SharedChatSystem.CommonChannel), Is.True, "it took the place of the common channel.");
            Load(human, "Human", WGBiotype.Organic);
            Assert.That(IsOn(human), Is.False, "a body of flesh kept it.");

            var protogen = Spawn(map, "MobProtogen", "Protogen");
            Assert.That(Has(protogen, SharedChatSystem.CommonChannel), Is.False, "a Protogen got the common channel too.");
            Load(protogen, "Protogen", WGBiotype.Synthetic);
            Assert.That(IsOn(protogen), Is.True);
            Load(protogen, "Protogen", WGBiotype.Organic);
            Assert.That(IsOn(protogen), Is.True);
            Load(protogen, "Human", WGBiotype.Organic);
            Assert.That(IsOn(protogen), Is.False, "it stayed after a change of species.");
        });
    }

    /// <summary>Cyborgs and AI cores of every side are on it, next to the channels they had.</summary>
    [Test]
    public async Task CyborgsAndAisOfEverySide()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            foreach (var (borg, own) in new[]
                     {
                         ("BorgChassisGeneric", "Science"),
                         ("TSFBorgChassisEngineer", "Traffic"),
                         ("PDVBorgChassisEngineer", "Traffic"),
                         ("BorgChassisSyndicateAssault", "Syndicate"),
                         ("BorgChassisRedacted", "Remnants"),
                         ("XenoborgChassisEngineer", "Xenoborg"),
                     })
            {
                var uid = SEntMan.SpawnAttachedTo(borg, map.GridCoords);
                Assert.That(IsOn(uid), Is.True, borg);
                Assert.That(Has(uid, own), Is.True, $"{borg} lost {own}.");
            }

            foreach (var (ai, own) in new[]
                     {
                         ("AiHeld", "Command"),
                         ("AiHeldVessel", "Traffic"),
                         ("AiHeldTSFMC", "Nfsd"),
                         ("AiHeldPDV", "Freelance"),
                         ("AiHeldSec", "Security"),
                         ("AiHeldXenoborg", "Mothership"),
                         ("AiHeldRedacted", "Remnants"),
                     })
            {
                var proto = SProtoMan.Index<EntityPrototype>(ai);
                Assert.That(proto.TryComp<ActiveRadioComponent>(out var receiver, SEntMan.ComponentFactory), Is.True);
                Assert.That(receiver!.Channels.Select(channel => channel.Id), Is.SupersetOf(new[] { Channel, own }), ai);
                Assert.That(proto.TryComp<IntrinsicRadioTransmitterComponent>(out var transmitter, SEntMan.ComponentFactory), Is.True);
                Assert.That(transmitter!.Channels.Select(channel => channel.Id), Is.SupersetOf(new[] { Channel, own }), ai);
            }

            // An AI on an intellicard only listens to the common channel, as before.
            Assert.That(SProtoMan.Index<EntityPrototype>("AiHeldIntellicard").TryComp<ActiveRadioComponent>(out var card, SEntMan.ComponentFactory), Is.True);
            Assert.That(card!.Channels.Any(channel => channel.Id == Channel), Is.False);
        });
    }

    /// <summary>Someone with shortband in the headset and in the body gets each line once, and the chat box lists Trinary.</summary>
    [Test]
    public async Task ALineComesOnce()
    {
        var map = await CreateTestMap();
        EntityUid other = default;

        await Server.WaitPost(() =>
        {
            var player = Spawn(map, "MobHuman", "Human", WGBiotype.Synthetic);
            var headset = SEntMan.SpawnAttachedTo("ClothingHeadsetGrey", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(player, headset, "ears", silent: true, force: true), Is.True);
            other = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            var minds = SEntMan.System<SharedMindSystem>();
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, player);
        });
        await Pair.RunTicksSync(10);

        var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var before = chat.History.Count;
        await Server.WaitPost(() =>
        {
            var radio = SEntMan.System<RadioSystem>();
            radio.SendRadioMessage(other, "first line", "Traffic", other);
            radio.SendRadioMessage(other, "second line", "Traffic", other);
            radio.SendRadioMessage(other, "third line", Channel, other);
        });
        await Pair.RunTicksSync(10);

        var heard = chat.History.Skip(before).Select(line => line.Msg).Where(msg => msg.Channel == ChatChannel.Radio).Select(msg => msg.Message).ToList();
        foreach (var line in new[] { "first line", "second line", "third line" })
        {
            Assert.That(heard.Count(message => message.Contains(line)), Is.EqualTo(1), $"the {line}.");
        }

        await Client.WaitAssertion(() => Assert.That(chat.WgRadioChannels().Any(channel => channel.ID == Channel), Is.True, "the chat box doesn't list it."));
    }

    private bool IsOn(EntityUid body)
    {
        var hears = SEntMan.TryGetComponent(body, out ActiveRadioComponent? receiver) && receiver.Channels.Any(channel => channel.Id == Channel);
        Assert.That(Has(body, Channel), Is.EqualTo(hears), "it talks and doesn't listen, or the other way round.");
        return hears;
    }

    private bool Has(EntityUid body, string id)
    {
        return SEntMan.TryGetComponent(body, out IntrinsicRadioTransmitterComponent? transmitter) && transmitter.Channels.Any(channel => channel.Id == id);
    }

    private EntityUid Spawn(TestMapData map, string mob, string species, WGBiotype biotype = WGBiotype.Default)
    {
        var uid = SEntMan.SpawnAttachedTo(mob, map.GridCoords);
        Load(uid, species, biotype);
        return uid;
    }

    private void Load(EntityUid uid, string species, WGBiotype biotype)
    {
        SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(uid, HumanoidCharacterProfile.DefaultWithSpecies(species).WithBiotype(biotype));
    }
}

/// <summary>Counts the radio lines a test body or headset receives.</summary>
[RegisterComponent]
public sealed partial class WGTrinaryProbeComponent : Component
{
    public int Heard;
}

/// <summary>Test-only: adds up what the probes hear.</summary>
public sealed partial class WGTrinaryProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTrinaryProbeComponent, RadioReceiveEvent>(OnReceive);
    }

    private void OnReceive(Entity<WGTrinaryProbeComponent> ent, ref RadioReceiveEvent args)
    {
        ent.Comp.Heard++;
    }
}
