#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._NF.Radio;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._Mono.Radio;
using Content.Shared.Chat;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Players;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Speech.Muting;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>
/// An IPC puts someone who agreed on the radio: their spoken words go out marked, replies are played, and keys, jammers
/// and standing still all count.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPatchThroughSystem))]
public sealed class PatchThroughTest : PatchThroughTestBase
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task RelaysWordsAndReplies()
    {
        await SpawnThree();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.True);
            Say("nobody agreed to this");
            Assert.That(Probe.Heard, Is.Empty, "relayed without a yes.");

            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(_guest, Alert), Is.True);
            Assert.That(_ipc.Comp.Line, Is.Not.Null);
            Assert.That(Probe.Heard, Has.Count.EqualTo(1), "the channel wasn't told.");

            Probe.Heard.Clear();
            Say("we need a tow");
            Assert.That(Probe.Heard, Has.Count.EqualTo(1));
            Assert.That(Probe.Heard[0], Does.Contain("need a tow").And.Contain("(through "));

            Probe.Heard.Clear();
            Say("keep this between us", InGameICChatType.Whisper);
            Assert.That(Probe.Heard, Is.Empty, "a whisper went out.");

            Probe.Spoken.Clear();
            SEntMan.System<RadioSystem>().SendRadioMessage(_other, "on our way", Shortband, _other);
            Assert.That(Probe.Spoken, Is.Empty, "a played reply counts as speech, so a microphone would send it on.");
        });

        // The line is up.
        Entity<WGPatchThroughComponent> second = default;
        await Server.WaitPost(() => second = SpawnIpc(new Vector2(0f, 1f)));
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ipc.Comp.Line, Is.Null, "the line never closes.");
            Probe.Heard.Clear();
            Say("is anyone there");
            Assert.That(Probe.Heard, Is.Empty, "relayed after the line closed.");
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.False, "no wait between lines.");

            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(second, _guest, Shortband), Is.False, "another IPC takes the wait off the guest.");
            SEntMan.GetComponent<WGPatchWaitComponent>(_guest).Until = TimeSpan.Zero;
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(second, _guest, Shortband), Is.True);
        });
    }

    [Test]
    public async Task TwoOnEachOthersLines()
    {
        await SpawnThree();
        Entity<WGPatchThroughComponent> second = default;
        await Server.WaitPost(() => second = SpawnIpc(new Vector2(0f, 1f)));
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var patches = SEntMan.System<WGPatchThroughSystem>();
            var asks = SEntMan.System<WGPlayerAskSystem>();
            Assert.That(patches.TryOffer(_ipc, second.Owner, Shortband), Is.True);
            Assert.That(asks.TryAccept(second.Owner, Alert), Is.True);
            Assert.That(patches.TryOffer(second, _ipc.Owner, Shortband), Is.True);
            Assert.That(asks.TryAccept(_ipc.Owner, Alert), Is.True);
            Assert.That(second.Comp!.Line, Is.Not.Null);
            SpawnMicrophone();

            foreach (var speaker in new EntityUid[] { _ipc, second })
            {
                Probe.Heard.Clear();
                Say("testing the line", speaker: speaker);
                Assert.That(Probe.Heard.Count(line => line.Contains("(through ")), Is.EqualTo(1), "words went round between the two.");
                Assert.That(Probe.Heard, Has.Count.LessThanOrEqualTo(2), "the microphone sent a line on.");
            }

            Probe.Heard.Clear();
            SEntMan.System<RadioSystem>().SendRadioMessage(_other, "loud and clear", Shortband, _other);
            Assert.That(Probe.Heard, Has.Count.EqualTo(1), "a reply went round between the two.");
        });
    }

    [Test]
    public async Task BannedWordsAreDropped()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            var word = SProtoMan.Index<HeadsetPunishmentPrototype>("Default").Words[0];
            Say($"listen, {word}, over");
            Assert.That(Probe.Heard, Is.Empty, "a guest got past the headset's word check.");
            Assert.That(_ipc.Comp.Line, Is.Not.Null, "the IPC pays for its guest's words.");

            Say("sorry about that");
            Assert.That(Probe.Heard, Has.Count.EqualTo(1));
        });
    }

    /// <summary>A crew or company channel is named after the radio that sends, not the guest.</summary>
    [Test]
    public async Task ChannelIsNamedForTheHost()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            var guest = new RadioTransformMessageEvent(SProtoMan.Index(Shortband), _ipc, "Bob", "hello", _guest);
            SEntMan.EventBus.RaiseLocalEvent(_ipc.Owner, ref guest);
            Assert.That(guest.WgChannelSource, Is.EqualTo(_ipc.Owner));
            Assert.That(guest.Name, Does.StartWith("Bob (through "));

            var own = new RadioTransformMessageEvent(SProtoMan.Index(Shortband), _ipc, "IPC", "hello", _ipc);
            SEntMan.EventBus.RaiseLocalEvent(_ipc.Owner, ref own);
            Assert.That(own.WgChannelSource, Is.Null);
            Assert.That(own.Name, Is.EqualTo("IPC"));
        });
    }

    [Test]
    public async Task WalkingOffDropsIt()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(_guest, SEntMan.GetComponent<TransformComponent>(_ipc).Coordinates.Offset(new Vector2(-1f, 0f))));
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(_ipc.Comp.Line, Is.Null, "the line held while the guest walked about."));
    }

    [Test]
    public async Task LosingTheKeyDropsIt()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<IntrinsicRadioTransmitterComponent>(_ipc).Channels.Clear();
            Say("still here");
            Assert.That(Probe.Heard, Is.Empty, "sent on a channel the IPC no longer has.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ipc.Comp.Line, Is.Null);
            _ipc.Comp.NextLine = TimeSpan.Zero;
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.False, "offered a channel without its key.");
        });
    }

    [Test]
    public async Task JammersAndMutesCount()
    {
        await SpawnThree();
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            var jammer = SEntMan.SpawnAttachedTo("RadioJammer", SEntMan.GetComponent<TransformComponent>(_ipc).Coordinates);
            SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
            Say("can you hear me");
            Assert.That(Probe.Heard, Is.Empty, "the line got past a jammer.");
            SEntMan.DeleteEntity(jammer);

            SEntMan.EnsureComponent<MutedComponent>(_guest);
            Say("can you hear me now");
            Assert.That(Probe.Heard, Is.Empty, "a muted guest spoke on the radio.");

            SEntMan.RemoveComponent<MutedComponent>(_guest);
            SEntMan.EnsureComponent<MutedComponent>(_ipc);
            Say("and now");
            Assert.That(Probe.Heard, Is.Empty, "a muted IPC sent someone else's words.");
        });
    }

}

/// <summary>What the two at the line hear, with a microphone on beside them.</summary>
[TestFixture]
[TestOf(typeof(WGPatchThroughSystem))]
public sealed class PatchThroughPlaybackTest : PatchThroughTestBase
{
    [Test]
    public async Task ReplyIsPlayedAsSaidAndStaysThere()
    {
        await SpawnThree(30);
        await Server.WaitPost(() =>
        {
            var minds = SEntMan.System<SharedMindSystem>();
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, _guest);
            SpawnMicrophone();
        });
        await Pair.RunTicksSync(10);
        await OpenLine();
        await Pair.RunTicksSync(10);

        var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var before = chat.History.Count;
        List<string> Played() => chat.History.Skip(before).Select(line => line.Msg).Where(msg => msg.Channel == ChatChannel.Whisper).Select(msg => msg.Message).ToList();

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<RadioSystem>().SendRadioMessage(_other, "We are on our way.", Shortband, _other);
            Assert.That(Probe.Heard, Has.Count.EqualTo(1), "the microphone sent the played reply again.");
        });
        await Pair.RunTicksSync(10);
        Assert.That(Played(), Is.EqualTo(new[] { "We are on our way." }), "the guest doesn't hear the reply as it was said.");

        // The microphone sends what the two say themselves, which is no reply to play.
        await Server.WaitAssertion(() =>
        {
            Probe.Heard.Clear();
            Say("one moment please", speaker: _ipc);
            Assert.That(Probe.Heard, Has.Count.EqualTo(1), "the microphone doesn't work, so this tests nothing.");

            Probe.Heard.Clear();
            Say("we will wait here");
            Assert.That(Probe.Heard.Count(line => line.Contains("(through ")), Is.EqualTo(1));
            Assert.That(Probe.Heard, Has.Count.LessThanOrEqualTo(2));
        });
        await Pair.RunTicksSync(10);
        Assert.That(Played(), Has.Count.EqualTo(1), "the speaker plays the two their own words.");
    }
}

/// <summary>
/// A Synth and a Protogen of flesh do the same by the headset they wear, and keep Trinary to the machines.
/// </summary>
[TestFixture("MobSynth")]
[TestFixture("MobProtogen")]
[TestOf(typeof(WGPatchThroughSystem))]
public sealed class PatchThroughHeadsetTest(string host) : PatchThroughTestBase
{
    protected override string Host => host;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task RelaysByTheHeadset()
    {
        await SpawnThree();
        var before = 0f;
        await Server.WaitPost(() =>
        {
            // A Synth's own draw would hide a line that costs nothing.
            if (SEntMan.TryGetComponent(_ipc, out SynthBatteryComponent? own))
                own.DrawRate = 0f;

            before = Power();
        });
        await OpenLine();
        await Server.WaitAssertion(() =>
        {
            Say("we need a tow");
            Assert.That(Probe.Heard, Has.Count.EqualTo(1));
            Assert.That(Probe.Heard[0], Does.Contain("need a tow").And.Contain("(through "));

            Probe.Spoken.Clear();
            SEntMan.System<RadioSystem>().SendRadioMessage(_other, "on our way", Shortband, _other);
            Assert.That(Probe.Spoken, Is.Empty, "a played reply counts as speech.");
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ipc.Comp!.Line, Is.Not.Null, "the line closed early.");
            Assert.That(Power(), Is.LessThan(before - 0.15f), "the line is free.");

            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(_ipc, "ears", silent: true, force: true), Is.True);
            Probe.Heard.Clear();
            Say("still here");
            Assert.That(Probe.Heard, Is.Empty, "sent by a headset nobody wears.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ipc.Comp!.Line, Is.Null);
            _ipc.Comp!.NextLine = TimeSpan.Zero;
            SEntMan.GetComponent<WGPatchWaitComponent>(_guest).Until = TimeSpan.Zero;
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.False, "offered shortband without a radio that has it.");
        });
    }

    private float Power()
    {
        if (SEntMan.TryGetComponent(_ipc, out HungerComponent? hunger))
            return SEntMan.System<HungerSystem>().GetHunger(hunger);

        Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(_ipc, out var cell), Is.True);
        return cell!.Value.Comp.CurrentCharge;
    }
}

/// <summary>Nobody lets an outsider listen in on the machines' own channel.</summary>
[TestFixture("MobIPC")]
[TestFixture("MobSynth")]
[TestFixture("MobProtogen")]
[TestOf(typeof(WGPatchThroughSystem))]
public sealed class PatchThroughPrivacyTest(string host) : PatchThroughTestBase
{
    protected override string Host => host;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task TrinaryIsNeverOffered()
    {
        await SpawnThree();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<IntrinsicRadioTransmitterComponent>(_ipc).Channels.Any(channel => channel.Id == "Trinary"), Is.True,
                "it isn't on Trinary, so there is nothing to test.");

            var patches = SEntMan.System<WGPatchThroughSystem>();
            Assert.That(patches.TryOffer(_ipc, _guest, "Trinary"), Is.False);
            var offered = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(_guest, _ipc, typeof(InnateVerb), force: true);
            var trinary = SProtoMan.Index<RadioChannelPrototype>("Trinary").LocalizedName;
            Assert.That(offered.Any(verb => verb.Text == SProtoMan.Index(Shortband).LocalizedName), Is.True, "no lines are offered at all.");
            Assert.That(offered.Any(verb => verb.Text == trinary), Is.False);
            Assert.That(patches.TryOffer(_ipc, _guest, Shortband), Is.True);
        });
    }
}

/// <summary>A machine, someone beside it and a third with a radio far off.</summary>
public abstract class PatchThroughTestBase : WolfmedGameTest
{
    /// <summary>Who offers the line. Anyone but an IPC gets a headset.</summary>
    protected virtual string Host => "MobIPC";

    protected const string Alert = "WGIpcPatchOffer";
    protected static readonly ProtoId<RadioChannelPrototype> Shortband = "Traffic";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGPatchTestMicrophone
  parent: RadioHandheld
  components:
  - type: RadioMicrophone
    broadcastChannel: Traffic
    frequency: 1022
";

    protected Entity<WGPatchThroughComponent> _ipc;
    protected EntityUid _guest;
    protected EntityUid _other;
    private TestMapData _map = default!;

    protected WGPatchProbeSystem Probe => SEntMan.System<WGPatchProbeSystem>();

    protected async Task SpawnThree(int seconds = 3)
    {
        _map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            _ipc = SpawnIpc(Vector2.Zero);
            _ipc.Comp.Length = TimeSpan.FromSeconds(seconds);
            _guest = SEntMan.SpawnAttachedTo("MobHuman", _map.GridCoords.Offset(new Vector2(1f, 0f)));

            // Far enough away to hear nothing but the radio.
            _other = SEntMan.SpawnAttachedTo("MobHuman", _map.GridCoords.Offset(new Vector2(40f, 0f)));
            SEntMan.EnsureComponent<ActiveRadioComponent>(_other).Channels.Add(Shortband);
            SEntMan.EnsureComponent<WGPatchProbeComponent>(_other);
            Probe.Heard.Clear();
            Probe.Spoken.Clear();
        });
        await RunTicksSync(2);

        // A Synth's first cell is seated on its once-a-second update.
        if (Host != "MobIPC")
            await RunSeconds(1.5f);
    }

    protected Entity<WGPatchThroughComponent> SpawnIpc(Vector2 offset)
    {
        var ipc = SEntMan.SpawnAttachedTo(Host, _map.GridCoords.Offset(offset));
        if (Host != "MobIPC")
        {
            var headset = SEntMan.SpawnAttachedTo("ClothingHeadsetGrey", _map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(ipc, headset, "ears", silent: true, force: true), Is.True);
        }

        return (ipc, SEntMan.GetComponent<WGPatchThroughComponent>(ipc));
    }

    /// <summary>A handheld radio beside them, on the same channel, that listens and doesn't talk.</summary>
    protected void SpawnMicrophone()
    {
        var radio = SEntMan.SpawnAttachedTo("WGPatchTestMicrophone", _map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
        var devices = SEntMan.System<RadioDeviceSystem>();
        devices.SetSpeakerEnabled(radio, null, false, quiet: true);
        devices.SetMicrophoneEnabled(radio, null, true, quiet: true);
    }

    protected async Task OpenLine()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGPatchThroughSystem>().TryOffer(_ipc, _guest, Shortband), Is.True);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(_guest, Alert), Is.True);
            Assert.That(_ipc.Comp.Line, Is.Not.Null);
            Probe.Heard.Clear();
        });
    }

    protected void Say(string words, InGameICChatType type = InGameICChatType.Speak, EntityUid? speaker = null)
    {
        SEntMan.System<ChatSystem>().TrySendInGameICMessage(speaker ?? _guest, words, type, ChatTransmitRange.Normal);
    }
}

/// <summary>Marks a test radio whose lines are recorded as others see them.</summary>
[RegisterComponent]
public sealed partial class WGPatchProbeComponent : Component;

/// <summary>Test-only: what probed radios receive, and what anyone says out loud.</summary>
public sealed partial class WGPatchProbeSystem : EntitySystem
{
    public readonly List<string> Heard = new();
    public readonly List<(EntityUid Source, string Message)> Spoken = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPatchProbeComponent, RadioReceiveEvent>(OnReceive);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    private void OnReceive(Entity<WGPatchProbeComponent> ent, ref RadioReceiveEvent args)
    {
        Heard.Add(args.OriginalChatMsg.WrappedMessage);
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        Spoken.Add((args.Source, args.Message));
    }
}
