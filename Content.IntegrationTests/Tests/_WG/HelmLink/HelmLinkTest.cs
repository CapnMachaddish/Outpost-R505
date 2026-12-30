#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.RaceSlime;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.HelmLink;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Synthetics;
using Content.Server.Chat.Systems;
using Content.Server.Forensics;
using Content.Server.Power.EntitySystems;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.HelmLink;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;
using Content.Shared.APC;
using Content.Shared.Buckle;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Holopad;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Content.Shared.Stunnable;
using Content.Shared.Telephone;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.HelmLink;

/// <summary>A machine body plugged into a helm: only with leave, only what its card opens, and off again however it ends.</summary>
[TestFixture]
[TestOf(typeof(WGHelmLinkSystem))]
public sealed class HelmLinkTest : WolfmedGameTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<AccessLevelPrototype> Captain = "Captain";

    private const string Synth = "MobSynth";

    public override PoolSettings PoolSettings => PsDisconnected;

    /// <summary>With the pilot's own client, for what that predicts.</summary>
    private static PoolSettings PsWithClient => new() { Connected = true, Dirty = true };

    private TestMapData Map = default!;
    private EntityUid Pilot;
    private EntityUid _helm;
    private EntityUid _owner;
    private ICommonSession _player = default!;

    private WGHelmLinkSystem Links => SEntMan.System<WGHelmLinkSystem>();
    private Entity<WGHelmPortComponent> Port => (Pilot, SEntMan.GetComponent<WGHelmPortComponent>(Pilot));
    private Entity<WGHelmLinkComponent> Link => (Pilot, SEntMan.GetComponent<WGHelmLinkComponent>(Pilot));
    private bool Linked => SEntMan.HasComponent<WGHelmLinkComponent>(Pilot);
    private EntityUid Ship => Map.Grid.Owner;

    private EntityUid Here(string prototype) => Beside(prototype, 0f);

    private EntityUid Beside(string prototype, float x = 1f) =>
        SEntMan.SpawnAttachedTo(prototype, Map.GridCoords.Offset(new Vector2(0.5f + x, 0.5f)));

    /// <summary>An airlock with no access of its own, in line with the body. Power is handed out once a second, so it waits for that.</summary>
    private async Task<EntityUid> Door(float y)
    {
        EntityUid door = default;
        await Server.WaitPost(() =>
        {
            door = SEntMan.SpawnAttachedTo("Airlock", Map.GridCoords.Offset(new Vector2(0.5f, 0.5f + y)));
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
        });
        var powered = false;
        for (var waited = 0; waited < 90 && !powered; waited += 5)
        {
            await RunTicksSync(5);
            await Server.WaitPost(() => powered = SEntMan.System<PowerReceiverSystem>().IsPowered(door));
        }

        await Server.WaitAssertion(() =>
            Assert.That(powered, Is.True, "Precondition: the door has power."));
        return door;
    }

    private float Charge()
    {
        Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(Pilot, out var cell), Is.True, "it has no cell.");
        return cell!.Value.Comp.CurrentCharge;
    }

    /// <summary>A body in a chair at the helm of someone else's ship, both with players.</summary>
    /// <param name="organic">The species of the body, for one that is made flesh first.</param>
    private async Task StartAtHelm(string prototype, string? organic = null)
    {
        Map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, Map);
            Pilot = SlimeTestKit.PlaceBody(SEntMan, Map, prototype);
            _owner = SlimeTestKit.PlaceBody(SEntMan, Map, "MobHuman", -1f);
            if (organic != null)
                Convert(Pilot, organic, WGBiotype.Organic);
        });
        await RunSeconds(1.5f);

        var players = await Server.AddDummySessions(2);
        await Server.WaitAssertion(() =>
        {
            _player = ServerSession ?? players[0];
            Server.PlayerMan.SetAttachedEntity(_player, Pilot);
            Server.PlayerMan.SetAttachedEntity(players[1], _owner);
            SEntMan.EnsureComponent<WGShipAccessComponent>(Ship).OwnerUsers.Add(players[1].UserId);

            _helm = Beside("ComputerShuttle");
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(_helm, false);
            var chair = Here("Chair");
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(Pilot, Pilot, chair), Is.True, "Precondition: the pilot sits down.");
        });
        await RunSeconds(1);
    }

    private void Convert(EntityUid body, string species, WGBiotype biotype)
    {
        SEntMan.System<SharedWGBiotypeSystem>().Apply(body, biotype, SProtoMan.Index<SpeciesPrototype>(species));
    }

    private async Task StartLinked(string prototype = Synth, string? organic = null)
    {
        await StartAtHelm(prototype, organic);
        await Server.WaitAssertion(() =>
        {
            Assert.That(OffersPlug(), Is.True, "the helm offers no plug.");
            Assert.That(Links.TryStartPlug(Port, _helm), Is.False, "it plugged in without leave.");
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept((_owner, null), "WGHelmLeaveAsk"), Is.True, "the owner wasn't asked.");
            Assert.That(Links.TryStartPlug(Port, _helm), Is.True);
        });
        await RunSeconds(9);
        await Server.WaitAssertion(() => Assert.That(Linked, Is.True, "it didn't plug in."));
    }

    /// <summary>Whether a right-click on the helm offers to plug in.</summary>
    private bool OffersPlug()
    {
        var text = Server.ResolveDependency<ILocalizationManager>().GetString("wg-helm-verb-plug");
        return SEntMan.System<SharedVerbSystem>().GetLocalVerbs(_helm, Pilot, typeof(InnateVerb)).Any(verb => verb.Text == text);
    }

    /// <summary>An IPC pays for the link out of its cell, and comes off when that can't pay.</summary>
    [Test]
    public async Task IpcPaysInChargeTest()
    {
        await StartLinked("MobIPC");
        var before = 0f;
        await Server.WaitPost(() =>
        {
            // Its own draw is left out, so only the link's is measured.
            SEntMan.GetComponent<SiliconComponent>(Pilot).DrainPerSecond = 0f;
            before = Charge();
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(before - Charge(), Is.EqualTo(3.5f).Within(0.8f), "the link takes 0.35 a second.");
            Links.Unplug(Link, WGHelmEnd.Returned);
            AssertBack();
            Assert.That(SEntMan.HasComponent<SlowedDownComponent>(Pilot), Is.False, "a machine paid as flesh does.");
        });
    }

    /// <summary>A body of flesh has no cell to pay from. It comes back slow and winded, and on its feet.</summary>
    [TestCase("MobProtogen", null)]
    [TestCase("MobSynth", "Synth")]
    [TestCase("MobIPC", "IPC")]
    public async Task FleshComesBackDazedTest(string prototype, string? organic)
    {
        await StartLinked(prototype, organic);
        await Server.WaitAssertion(() =>
        {
            Links.Unplug(Link, WGHelmEnd.Returned);
            AssertBack();
            Assert.That(SEntMan.HasComponent<SlowedDownComponent>(Pilot), Is.True);
            var stamina = SEntMan.GetComponent<StaminaComponent>(Pilot);
            Assert.That(stamina.StaminaDamage, Is.GreaterThan(0f));
            Assert.That(stamina.Critical, Is.False);
        });
    }

    /// <summary>A Human has nothing to plug in with.</summary>
    [Test]
    public async Task HumanIsRefusedTest()
    {
        await StartAtHelm("MobHuman");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGHelmPortComponent>(Pilot), Is.False);
            Assert.That(OffersPlug(), Is.False);
        });
    }

    /// <summary>The mobs that have the port, and what an organic one turned synthetic gets.</summary>
    [Test]
    public async Task WhoHasThePortTest()
    {
        Map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var species = Server.ResolveDependency<IPrototypeManager>();
            var body = Here("MobHuman");
            SEntMan.System<SharedWGBiotypeSystem>().Apply(body, WGBiotype.Synthetic, species.Index<SpeciesPrototype>("Human"));
            Assert.That(SEntMan.GetComponent<WGHelmPortComponent>(body).Draw, Is.GreaterThan(0f));

            foreach (var kind in species.EnumeratePrototypes<SpeciesPrototype>().Where(kind => kind.Biotype == WGBiotype.Synthetic))
                Assert.That(SEntMan.HasComponent<WGHelmPortComponent>(Here(kind.Prototype)), Is.True, $"{kind.ID} is a machine without a port.");
        });
    }

    /// <summary>The port and its price follow the body each time that changes.</summary>
    [Test]
    public async Task ConversionChangesThePriceTest()
    {
        Map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var species in new[] { "IPC", "Synth", "Protogen", "Human" })
            {
                var body = Here(SProtoMan.Index<SpeciesPrototype>(species).Prototype);
                foreach (var biotype in new[] { WGBiotype.Synthetic, WGBiotype.Organic, WGBiotype.Synthetic, WGBiotype.Organic })
                {
                    Convert(body, species, biotype);
                    var what = $"{species}, {biotype}";
                    if (!SEntMan.TryGetComponent(body, out WGHelmPortComponent? port))
                    {
                        Assert.That((species, biotype), Is.EqualTo(("Human", WGBiotype.Organic)), $"no port: {what}");
                        continue;
                    }

                    Assert.That(species != "Human" || biotype == WGBiotype.Synthetic, Is.True, "a Human of flesh kept the port.");
                    var flesh = biotype == WGBiotype.Organic;
                    Assert.That(port.Daze, Is.EqualTo(TimeSpan.FromSeconds(flesh ? 10 : 0)), what);
                    Assert.That(port.DazeStamina, Is.EqualTo(flesh ? 50f : 0f), what);
                    if (flesh)
                        Assert.That(port.Draw, Is.Zero, $"flesh pays in charge: {what}");
                }
            }
        });
    }

    private void AssertBack()
    {
        Assert.That(Linked, Is.False, "it is still the ship.");
        Assert.That(SEntMan.HasComponent<StationAiOverlayComponent>(Pilot), Is.False);
        Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(Pilot), Is.False);
        Assert.That(SEntMan.GetComponent<EyeComponent>(Pilot).Target, Is.Null);
        Assert.That(SEntMan.HasComponent<WGLinkedHelmComponent>(_helm), Is.False);
        Assert.That(SEntMan.HasComponent<StationAiVisionComponent>(_helm), Is.False, "the helm still sees.");
    }

    /// <summary>The mind stays in the body, which can do nothing. Pulling the cable always works, and stuns.</summary>
    [Test]
    public async Task PulledCableTest()
    {
        await StartLinked();
        EntityUid eye = default;
        await Server.WaitAssertion(() =>
        {
            eye = Link.Comp.Eye;
            Assert.That(_player.AttachedEntity, Is.EqualTo(Pilot), "the mind left the body.");
            Assert.That(SEntMan.GetComponent<EyeComponent>(Pilot).Target, Is.EqualTo(eye));
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanAttack(Pilot), Is.False);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanInteract(Pilot, _helm), Is.False, "it can work the helm itself.");

            Links.Pull(Link, _owner);
            AssertBack();
            Assert.That(SEntMan.HasComponent<StunnedComponent>(Pilot), Is.True);
            Assert.That(Links.HasLeave(Pilot, Ship), Is.False, "the owner pulled the cable and their leave stands.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(eye), Is.False));
    }

    /// <summary>The movement keys move the view and not the body, which its seat holds.</summary>
    [Test]
    public async Task ViewMovesTest()
    {
        await StartLinked();
        var seat = Vector2.Zero;
        await Server.WaitPost(() => seat = SEntMan.GetComponent<TransformComponent>(Pilot).LocalPosition);
        Assert.That(await PushView(), Is.GreaterThan(0.5f), "the view doesn't move.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(Pilot), Is.False, "the body can walk.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(Pilot).LocalPosition, Is.EqualTo(seat), "the body left its seat.");
        });
    }

    /// <summary>What stops the mind, and not only the legs, stops the view too.</summary>
    [Test]
    public async Task ViewStopsTest([Values("stunned", "asleep", "frozen")] string how)
    {
        await StartLinked();
        await Server.WaitPost(() =>
        {
            switch (how)
            {
                case "stunned":
                    SEntMan.System<SharedStunSystem>().TryStun(Pilot, TimeSpan.FromSeconds(10), true);
                    break;
                case "asleep":
                    SEntMan.EnsureComponent<SleepingComponent>(Pilot);
                    break;
                case "frozen":
                    SEntMan.EnsureComponent<AdminFrozenComponent>(Pilot);
                    break;
            }
        });
        Assert.That(await PushView(), Is.LessThan(0.1f), "the view moves.");
    }

    /// <summary>Holds a movement key on the view for half a second, and says how far that took it.</summary>
    private async Task<float> PushView()
    {
        EntityUid eye = default;
        var start = Vector2.Zero;
        await Server.WaitPost(() =>
        {
            eye = Link.Comp.Eye;
            start = SEntMan.GetComponent<TransformComponent>(eye).LocalPosition;
        });

        // The first tick hands the body's state to the view, as in play.
        await RunTicksSync(2);
        await Server.WaitPost(() => Hold(true));
        await RunSeconds(0.5f);
        var moved = 0f;
        await Server.WaitPost(() =>
        {
            if (!SEntMan.EntityExists(eye))
                return; // the link ended, as it does within a second of falling asleep

            Hold(false);
            moved = (SEntMan.GetComponent<TransformComponent>(eye).LocalPosition - start).Length();
        });
        return moved;

        void Hold(bool held)
        {
            // Falling asleep ends the link, and its view with it, possibly before the key goes down.
            if (SEntMan.TryGetComponent(eye, out InputMoverComponent? mover))
                SEntMan.System<SharedMoverController>().SetVelocityDirection((eye, mover), Direction.North, 0, held);
        }
    }

    /// <summary>It bolts a door its own card opens, and no other. One the owner sealed stays shut.</summary>
    [Test]
    public async Task DoorsReadTheCardTest()
    {
        await StartLinked();
        var open = await Door(2f);
        var closed = await Door(-2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Links.TryBolt(Link, open, true), Is.True);
            Assert.That(SEntMan.GetComponent<DoorBoltComponent>(open).BoltsDown, Is.True);

            var readers = SEntMan.System<AccessReaderSystem>();
            Assert.That(readers.GetMainAccessReader(closed, out var reader), Is.True);
            readers.SetAccesses(reader!.Value, reader.Value.Comp, new List<ProtoId<AccessLevelPrototype>> { Captain });
            Assert.That(Links.TryBolt(Link, closed, true), Is.False, "it worked a door its card doesn't open.");

            SEntMan.EnsureComponent<WGDoorAccessRuleComponent>(open).Rule = WGDoorAccessRule.Sealed;
            Assert.That(Links.TryBolt(Link, open, false), Is.False, "it opened a door the owner sealed.");
        });
    }

    /// <summary>A click opens a door across the ship, and leaves no print on it.</summary>
    [Test]
    public async Task ClickOpensADoorTest()
    {
        await StartLinked("MobProtogen");
        var door = await Door(2f);
        await Server.WaitPost(() => SEntMan.System<SharedInteractionSystem>()
            .UserInteraction(Pilot, SEntMan.GetComponent<TransformComponent>(door).Coordinates, door));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.Not.EqualTo(DoorState.Closed), "the door stayed shut.");
            if (SEntMan.TryGetComponent(door, out ForensicsComponent? traces))
                Assert.That(traces.Fingerprints.Concat(traces.Fibers), Is.Empty, "it left prints on a door it never touched.");
        });
    }

    /// <summary>A click opens an APC's window to read. Its breaker, its wires and anything else sent to it are refused.</summary>
    [Test]
    public async Task ApcIsReadOnlyTest()
    {
        await StartLinked();
        await Server.WaitAssertion(() =>
        {
            var apc = Beside("APCBasic", 2f);
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            SEntMan.System<SharedInteractionSystem>().UserInteraction(Pilot, SEntMan.GetComponent<TransformComponent>(apc).Coordinates, apc);
            Assert.That(ui.IsUiOpen(apc, ApcUiKey.Key, Pilot), Is.True, "the window stays shut.");

            Assert.That(Refused(apc, ApcUiKey.Key, new OpenBoundInterfaceMessage()), Is.False);
            Assert.That(Refused(apc, ApcUiKey.Key, new ApcToggleMainBreakerMessage()), Is.True, "it works the breaker.");
            Assert.That(Refused(apc, WiresUiKey.Key, new OpenBoundInterfaceMessage()), Is.True, "it looks at the wires.");

            ui.CloseUi(apc, ApcUiKey.Key, Pilot);
            Assert.That(ui.IsUiOpen(apc, ApcUiKey.Key, Pilot), Is.False);
        });
    }

    /// <summary>The client allows the same clicks as the server. One that allows more opens a window that the server shuts at once (report 2902).</summary>
    [Test]
    [PairConfig(nameof(PsWithClient))]
    public async Task ClientKnowsWhatAnswersTest()
    {
        await StartLinked();
        var things = new Dictionary<string, (EntityUid Uid, bool Answers)>();
        await Server.WaitAssertion(() =>
        {
            things["helm"] = (_helm, false);
            things["records console"] = (Beside("ComputerCriminalRecords", 2f), false);
            things["door"] = (Beside("Airlock", 2f), true);
            things["air alarm"] = (Beside("AirAlarm", 2f), true);
            things["APC"] = (Beside("APCBasic", 2f), true);
            things["holopad"] = (Beside("Holopad", 2f), true);
            Assert.That(SEntMan.HasComponent<StationAiWhitelistComponent>(things["records console"].Uid), Is.True, "Precondition: an AI could click the console.");
        });
        await RunTicksSync(15);

        var wrong = new List<string>();
        await Server.WaitPost(() => wrong.AddRange(things
            .Where(thing => SEntMan.System<ActionBlockerSystem>().CanInteract(Pilot, thing.Value.Uid) != thing.Value.Answers)
            .Select(thing => $"{thing.Key} on the server")));
        await Client.WaitAssertion(() =>
        {
            var pilot = ToClientUid(Pilot);
            Assert.That(CEntMan.HasComponent<WGHelmLinkComponent>(pilot), Is.True, "Precondition: the client knows of the link.");
            wrong.AddRange(things
                .Where(thing => CEntMan.System<ActionBlockerSystem>().CanInteract(pilot, ToClientUid(thing.Value.Uid)) != thing.Value.Answers)
                .Select(thing => $"{thing.Key} on the client"));
        });
        Assert.That(wrong, Is.Empty, "these answer when they shouldn't, or don't when they should.");
    }

    /// <summary>On a holopad out of the body's earshot, a plugged-in pilot can call, is heard, hears the other end and stays on the line.</summary>
    [Test]
    public async Task HolopadCallTest()
    {
        await StartLinked();
        EntityUid pad = default, other = default;
        await Server.WaitPost(() =>
        {
            pad = SEntMan.SpawnAttachedTo("Holopad", Map.GridCoords.Offset(new Vector2(-1.5f, -1.5f)));
            other = SEntMan.SpawnAttachedTo("Holopad", Map.GridCoords.Offset(new Vector2(2.5f, -1.5f)));
            SEntMan.EnsureComponent<WGHelmCallProbeComponent>(other);
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(pad, false);
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(other, false);
        });
        var powered = false;
        for (var waited = 0; waited < 90 && !powered; waited += 5)
        {
            await RunTicksSync(5);
            await Server.WaitPost(() => powered = SEntMan.System<PowerReceiverSystem>().IsPowered(pad) && SEntMan.System<PowerReceiverSystem>().IsPowered(other));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(powered, Is.True, "Precondition: the holopads have power.");
            var phone = SEntMan.GetComponent<TelephoneComponent>(pad);
            var transforms = SEntMan.System<SharedTransformSystem>();
            Assert.That(transforms.InRange(Pilot, pad, phone.ListeningRange), Is.False, "Precondition: the holopad doesn't hear the body.");

            SEntMan.System<SharedInteractionSystem>().UserInteraction(Pilot, SEntMan.GetComponent<TransformComponent>(pad).Coordinates, pad);
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().IsUiOpen(pad, HolopadUiKey.InteractionWindow, Pilot), Is.True, "the window stays shut.");
            Assert.That(Refused(pad, HolopadUiKey.InteractionWindow, new HolopadEndCallMessage()), Is.False, "it can't press the buttons.");
            Assert.That(Refused(pad, WiresUiKey.Key, new OpenBoundInterfaceMessage()), Is.True, "it looks at the wires.");

            SEntMan.EventBus.RaiseLocalEvent(pad, new HolopadStartNewCallMessage(SEntMan.GetNetEntity(other)) { Actor = Pilot });
            SEntMan.EventBus.RaiseLocalEvent(other, new HolopadAnswerCallMessage { Actor = _owner });
            Assert.That(phone.CurrentState, Is.EqualTo(TelephoneState.InCall), "Precondition: the call is on.");
        });

        // The holopad looks for its user once a second.
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            var holopad = SEntMan.GetComponent<HolopadComponent>(pad);
            Assert.That(holopad.User?.Owner, Is.EqualTo(Pilot), "the holopad let go of the pilot.");
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().IsUiOpen(pad, HolopadUiKey.InteractionWindow, Pilot), Is.True, "the window closed again.");

            SEntMan.System<ChatSystem>().TrySendInGameICMessage(Pilot, "This is the ship.", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(SEntMan.GetComponent<WGHelmCallProbeComponent>(other).Speakers, Is.EqualTo(new[] { Pilot }), "the other end didn't hear the pilot once.");

            var recipients = new Dictionary<ICommonSession, ChatSystem.ICChatRecipientData>();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new ExpandICChatRecipientsEvent(holopad.Hologram!.Value.Owner, 1f, recipients));
            Assert.That(recipients.Keys, Does.Contain(_player), "the pilot doesn't hear the other end.");

            recipients.Clear();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new ExpandICChatRecipientsEvent(_owner, 1f, recipients));
            Assert.That(recipients.Keys, Does.Not.Contain(_player), "the pilot hears more than the holopad.");
        });
    }

    /// <summary>Whether a window's message from the pilot is turned away, asked as the engine asks it.</summary>
    private bool Refused(EntityUid target, Enum key, BoundUserInterfaceMessage message)
    {
        var attempt = new BoundUserInterfaceMessageAttempt(Pilot, target, key, message);
        SEntMan.EventBus.RaiseEvent(EventSource.Local, ref attempt);
        return attempt.Cancelled;
    }

    /// <summary>A stunned body works nothing, and is offered nothing.</summary>
    [Test]
    public async Task StunnedWorksNothingTest()
    {
        await StartLinked();
        var door = await Door(2f);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedStunSystem>().TryStun(Pilot, TimeSpan.FromSeconds(5), true);
            Assert.That(Links.TryBolt(Link, door, true), Is.False);
            Assert.That(SEntMan.GetComponent<DoorBoltComponent>(door).BoltsDown, Is.False);

            SEntMan.RemoveComponent<StunnedComponent>(Pilot);
            Assert.That(Links.TryBolt(Link, door, true), Is.True, "Control: it can when it isn't stunned.");
        });
    }

    /// <summary>A hit on the helm throws it out, and it waits ten seconds.</summary>
    [Test]
    public async Task HelmHitTest()
    {
        await StartLinked();
        await Server.WaitAssertion(() =>
        {
            var hit = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index(Blunt), FixedPoint2.New(20));
            SEntMan.System<DamageableSystem>().TryChangeDamage(_helm, hit, true);
            AssertBack();
            Assert.That(Links.TryStartPlug(Port, _helm), Is.False, "it went straight back in.");
        });
        await RunSeconds(11);
        await Server.WaitAssertion(() => Assert.That(Links.TryStartPlug(Port, _helm), Is.True));
    }

    /// <summary>It comes off when the ship is locked against it or changes owner, when it is unbuckled, and when the helm is gone.</summary>
    [Test]
    public async Task OtherWaysOutTest([Values("locked", "sold", "unbuckled", "gone", "left")] string way)
    {
        await StartLinked();
        await Server.WaitPost(() =>
        {
            switch (way)
            {
                case "locked":
                    SEntMan.GetComponent<WGShipAccessComponent>(Ship).Locked = true;
                    break;
                case "sold":
                    SEntMan.GetComponent<WGShipAccessComponent>(Ship).OwnerUsers.Clear();
                    break;
                case "unbuckled":
                    SEntMan.System<SharedBuckleSystem>().TryUnbuckle(Pilot, _owner);
                    break;
                case "gone":
                    SEntMan.DeleteEntity(_helm);
                    break;
                case "left":
                    Server.PlayerMan.SetAttachedEntity(_player, null);
                    break;
            }
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Linked, Is.False);
            Assert.That(way != "sold" || !Links.HasLeave(Pilot, Ship), Is.True, "the old owner's leave stands.");
            Assert.That(SEntMan.HasComponent<StationAiOverlayComponent>(Pilot), Is.False);
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta => meta.EntityPrototype?.ID == "WGHelmEye"), Is.False);
        });
    }
}

/// <summary>Marks a test holopad and records whose words reach it over a call.</summary>
[RegisterComponent]
public sealed partial class WGHelmCallProbeComponent : Component
{
    public readonly List<EntityUid> Speakers = new();
}

/// <summary>Test-only listener on the far end of a call.</summary>
public sealed class WGHelmCallProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHelmCallProbeComponent, TelephoneMessageReceivedEvent>(OnReceived);
    }

    private void OnReceived(Entity<WGHelmCallProbeComponent> ent, ref TelephoneMessageReceivedEvent args)
    {
        ent.Comp.Speakers.Add(args.MessageSource);
    }
}
