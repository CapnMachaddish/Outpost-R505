#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.PlanetComms;
using Content.IntegrationTests.Tests._WG.RaceSlime;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.CryoSleep;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Contracts;
using Content.Server._WG.CoreUpload;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Shipyard;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Server.Ghost;
using Content.Server.Silicons.Laws;
using Content.Server.Storage.EntitySystems;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.CoreUpload;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipAi;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Ghost;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Standing;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.CoreUpload;

/// <summary>A machine's mind in an AI core: who may move in, how it gets back, and that neither body nor mind is lost or doubled.</summary>
[TestFixture]
[TestOf(typeof(WGCoreUploadSystem))]
public sealed class CoreUploadTest : WolfmedGameTest
{
    private const string Cyborg = "PlayerBorgBattery";
    private const string BodyName = "Testing Machine";
    private static readonly ProtoId<RadioChannelPrototype> KeyChannel = "Service";

    // Connected: a player's bans and hours are only known once they have joined.
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    /// <summary>With a round running: before one, a mind whose entity is deleted gets no ghost.</summary>
    private static PoolSettings PsInRound => new() { Connected = true, Dirty = true, DummyTicker = false };

    private TestMapData _map = default!;
    private EntityUid _body;
    private EntityUid _core;
    private EntityUid _brain;

    private WGCoreUploadSystem Uploads => SEntMan.System<WGCoreUploadSystem>();
    private SharedMindSystem Minds => SEntMan.System<SharedMindSystem>();
    private ICommonSession Player => ServerSession!;
    private EntityUid Ship => _map.Grid.Owner;
    private Entity<WGCoreHostComponent> Host => (_core, SEntMan.GetComponent<WGCoreHostComponent>(_core));
    private Entity<WGCoreMindComponent> Mind => (_brain, SEntMan.GetComponent<WGCoreMindComponent>(_brain));

    private EntityCoordinates At(float x, float y = 0f) => _map.GridCoords.Offset(new Vector2(0.5f + x, 0.5f + y));

    /// <param name="organic">The species of the body, for one of flesh that breathes the air around it.</param>
    private async Task Start(string body, string core = "PlayerStationAiVessel", string? organic = null)
    {
        _map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, _map);
            _body = organic == null ? SlimeTestKit.PlaceBody(SEntMan, _map, body) : SEntMan.SpawnAttachedTo(body, At(0f));
            if (organic != null)
                Convert(organic, WGBiotype.Organic);

            SEntMan.System<MetaDataSystem>().SetEntityName(_body, BodyName);
            _brain = WGAiTestHelpers.SpawnAi(SEntMan, At(1f), core);
            _core = SEntMan.GetComponent<TransformComponent>(_brain).ParentUid;
        });
        await RunSeconds(1.5f);
        await Server.WaitPost(() => Minds.ControlMob(Player.UserId, _body));
        await RunSeconds(1);
    }

    private async Task MoveIn()
    {
        await Server.WaitAssertion(() => Assert.That(Uploads.TryStartMove(_body, Host), Is.True, $"refused: {Uploads.Refusal(_body, Host)}"));
        await RunSeconds(11);
        await Server.WaitAssertion(() => Assert.That(Player.AttachedEntity, Is.EqualTo(_brain), "the player isn't in the core."));
    }

    private void Convert(string species, WGBiotype biotype)
    {
        SEntMan.System<SharedWGBiotypeSystem>().Apply(_body, biotype, SProtoMan.Index<SpeciesPrototype>(species));
    }

    private string? Refused() => Uploads.Refusal(_body, Host)?.Id;

    private void AssertHome()
    {
        Assert.That(Player.AttachedEntity, Is.EqualTo(_body), "the player isn't back in the body.");
        Assert.That(SEntMan.HasComponent<WGEmptyBodyComponent>(_body), Is.False);
        Assert.That(SEntMan.HasComponent<WGCoreMindComponent>(_brain), Is.False);
        Assert.That(SEntMan.HasComponent<WGCoreOccupiedComponent>(_core), Is.False);
        Assert.That(Minds.TryGetMind(_body, out _, out var mind) && mind.OwnedEntity == _body, Is.True);
    }

    /// <summary>Every kind of machine goes in as itself, leaves its body behind, and comes back to it.</summary>
    [TestCase(Cyborg)]
    [TestCase("MobIPC")]
    [TestCase("MobSynth")]
    public async Task InAndOutTest(string prototype)
    {
        await Start(prototype);
        var coreName = string.Empty;
        await Server.WaitPost(() => coreName = SEntMan.GetComponent<MetaDataComponent>(_brain).EntityName);
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(_brain).EntityName, Is.EqualTo(BodyName));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(_core).EntityName, Is.EqualTo(BodyName));
            Assert.That(SEntMan.HasComponent<WGEmptyBodyComponent>(_body), Is.True);
            Assert.That(Minds.TryGetMind(_body, out _, out _), Is.False, "one mind is in two bodies.");
            Assert.That(SEntMan.System<SiliconLawSystem>().GetLaws(_brain).Laws, Is.Not.Empty, "a guest has the core's laws.");
            if (SEntMan.HasComponent<StandingStateComponent>(_body))
                Assert.That(SEntMan.System<StandingStateSystem>().Stand(_body), Is.False, "an empty body stood up.");

            Assert.That(Uploads.TryStartReturn(Mind), Is.True);
        });
        await RunSeconds(11);
        await Server.WaitAssertion(() =>
        {
            AssertHome();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(_brain).EntityName, Is.EqualTo(coreName));
            Assert.That(Refused(), Is.Null, "it can't go in a second time.");
        });
    }

    /// <summary>
    /// A visiting mind keeps its character's name in the core, out in a cyborg and home again, so its contracts stay its own
    /// (reports 3046 and 3055).
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task CharacterNameStaysTest(bool viaCyborg)
    {
        const string character = "Testing Character";
        await Start("MobIPC");
        var contracts = SEntMan.System<WGContractSystem>();
        EntityUid mindId = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Minds.TryGetMind(_body, out mindId, out var mind), Is.True);
            mind!.CharacterName = character;
        });
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            AssertName(_brain);
            if (viaCyborg)
            {
                var driven = SEntMan.SpawnAttachedTo("WGAiCoreTestBorg", At(0f, 2f));
                SEntMan.System<AiRemoteControlSystem>().AiTakeControl(_brain, driven);
                Assert.That(Player.AttachedEntity, Is.EqualTo(driven), "Precondition: the AI is out in the cyborg.");
                AssertName(driven);

                // A rename still reaches the core from there, and not the visitor's mind.
                SEntMan.System<MetaDataSystem>().SetEntityName(driven, "Out And About");
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(_core).EntityName, Is.EqualTo("Out And About"));
                AssertName(driven);
            }

            Assert.That(Uploads.TryComeHome(_brain, "wg-core-home"), Is.True);
            AssertHome();
            AssertName(_body);
        });

        void AssertName(EntityUid at)
        {
            Assert.That(SEntMan.GetComponent<MindComponent>(mindId).CharacterName, Is.EqualTo(character), "the mind was renamed.");
            Assert.That(contracts.HolderOf(at)?.Character, Is.EqualTo(character), "contracts go by another name.");
        }
    }

    /// <summary>A ship's own AI is no visitor: its player's mind takes the AI's name, then and on a rename (reports 3046 and 3055).</summary>
    [Test]
    public async Task ShipAiTakesTheNameTest()
    {
        await Start("MobIPC");
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<WGShipAiBrainComponent>(_brain);
            var mind = Minds.CreateMind(null, "Testing Person");
            Minds.TransferTo(mind, _brain);
            Assert.That(mind.Comp.CharacterName, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(_brain).EntityName));

            SEntMan.System<MetaDataSystem>().SetEntityName(_core, "Restless Hull");
            Assert.That(mind.Comp.CharacterName, Is.EqualTo("Restless Hull"));
        });
    }

    /// <summary>A mind speaks and hears on its body's encryption keys in the core, and the core has only its own channels after it (report 2908).</summary>
    [TestCase(Cyborg)]
    [TestCase("MobIPC")]
    public async Task KeysComeAlongTest(string prototype)
    {
        await Start(prototype);
        var channel = SProtoMan.Index(KeyChannel);
        var spy = SEntMan.System<WGPlanetCommsTestSystem>();
        EntityUid listener = default;
        string[] sent = [], heard = [];
        await Server.WaitAssertion(() =>
        {
            sent = Sends(_brain);
            heard = Hears(_brain);
            Assert.That(sent, Does.Not.Contain(KeyChannel.Id), "Precondition: the core doesn't have the channel itself.");

            var keys = SEntMan.GetComponent<EncryptionKeyHolderComponent>(_body);
            var key = SEntMan.SpawnAttachedTo("EncryptionKeyService", At(-1f));
            Assert.That(SEntMan.System<SharedContainerSystem>().Insert(key, keys.KeyContainer), Is.True, "the key didn't go in.");
            Assert.That(Sends(_body), Does.Contain(KeyChannel.Id), "Precondition: the body has the channel.");

            listener = SEntMan.SpawnAttachedTo(null, At(-2f));
            SEntMan.EnsureComponent<ActiveRadioComponent>(listener).Channels.Add(KeyChannel);
            SEntMan.EnsureComponent<WGPlanetCommsTestReceiverComponent>(listener);
            SEntMan.EnsureComponent<WGPlanetCommsTestReceiverComponent>(_brain);
        });
        await MoveIn();

        // The map has no telecom server.
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<TelecomExemptComponent>(_brain);
            spy.Deliveries.Clear();
            SEntMan.System<ChatSystem>().TrySendInGameICMessage(_brain, $":{channel.KeyCode} the core calls", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(spy.Deliveries, Does.Contain(listener), "nobody heard the mind on its key's channel.");
            Assert.That(spy.Deliveries, Does.Contain(_brain), "the mind doesn't hear its key's channel.");
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            Assert.That(chat.WgRadioChannels().Select(c => c.ID), Does.Contain(KeyChannel.Id), "the chat box doesn't list the channel.");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Uploads.TryComeHome(_brain, "wg-core-home"), Is.True);
            AssertHome();
            Assert.That(Sends(_brain), Is.EquivalentTo(sent), "the core kept the key.");
            Assert.That(Hears(_brain), Is.EquivalentTo(heard), "the core still hears the key's channel.");
            Assert.That(Sends(_body), Does.Contain(KeyChannel.Id), "the body lost its key.");
        });
    }

    private string[] Sends(EntityUid uid) => SEntMan.GetComponent<IntrinsicRadioTransmitterComponent>(uid).Channels.Select(c => c.Id).ToArray();

    private string[] Hears(EntityUid uid) => SEntMan.GetComponent<ActiveRadioComponent>(uid).Channels.Select(c => c.Id).ToArray();

    /// <summary>
    /// A machine person of flesh goes in and comes back too. Its body breathes on for minutes by itself, no hungrier than it was, and
    /// suffocates as anyone would once there is no air.
    /// </summary>
    [TestCase("MobSynth", "Synth")]
    [TestCase("MobIPC", "IPC")]
    [TestCase("MobProtogen", "Protogen")]
    public async Task FleshInAndOutTest(string prototype, string species)
    {
        await Start(prototype, organic: species);
        await MoveIn();
        var hungers = SEntMan.System<HungerSystem>();
        float hunger = 0f, thirst = 0f;
        await Server.WaitPost(() =>
        {
            var empty = SEntMan.GetComponent<WGEmptyBodyComponent>(_body);
            (hunger, thirst) = (empty.Hunger!.Value, empty.Thirst!.Value);

            // As if hours had gone by.
            hungers.SetHunger(_body, 0f);
            SEntMan.System<ThirstSystem>().SetThirst(_body, SEntMan.GetComponent<ThirstComponent>(_body), 0f);
        });
        await RunSeconds(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(hungers.GetHunger(SEntMan.GetComponent<HungerComponent>(_body)), Is.EqualTo(hunger).Within(1.5f), "the body starves.");
            Assert.That(SEntMan.GetComponent<ThirstComponent>(_body).CurrentThirst, Is.EqualTo(thirst).Within(1.5f), "the body dries out.");
            Assert.That(SEntMan.GetComponent<RespiratorComponent>(_body).SuffocationCycles, Is.Zero, "the body doesn't breathe.");
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(_body), Is.True);
            Assert.That(Player.AttachedEntity, Is.EqualTo(_brain));
            Assert.That(Uploads.TryStartReturn(Mind), Is.True);
        });
        await RunSeconds(11);
        await Server.WaitAssertion(AssertHome);
    }

    /// <summary>A body of flesh that dies while its mind is away can't be gone back to until it lives again, and is still home when the core is lost.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task FleshDiesMeanwhileTest(bool revived)
    {
        await Start("MobSynth", organic: "Synth");
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            var states = SEntMan.System<MobStateSystem>();
            states.ChangeMobState(_body, MobState.Dead);
            Assert.That(Player.AttachedEntity, Is.EqualTo(_brain), "the mind died with its body.");
            Assert.That(Mind.Comp.ToldDead, Is.True, "nobody told them.");
            Assert.That(Uploads.HasLivingBody(_brain), Is.False);
            Assert.That(Uploads.TryStartReturn(Mind), Is.False, "it went back into a dead body.");

            if (revived)
            {
                states.ChangeMobState(_body, MobState.Alive);
                Assert.That(Uploads.CanReturn(Mind), Is.True);
                Assert.That(Uploads.TryComeHome(_brain, "wg-core-home"), Is.True);
            }
            else
            {
                SEntMan.DeleteEntity(_core);
            }

            Assert.That(Player.AttachedEntity, Is.EqualTo(_body), "the player isn't in the body.");
            Assert.That(SEntMan.HasComponent<WGEmptyBodyComponent>(_body), Is.False);
        });
    }

    /// <summary>The machine species count with either biotype, any other only with a synthetic body.</summary>
    [Test]
    public async Task OnlyMachinesTest()
    {
        await Start("MobHuman");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Uploads.IsMachine(_body), Is.False);
            Assert.That(Refused(), Is.EqualTo("wg-core-refuse-body"));
            Convert("Human", WGBiotype.Synthetic);
            Assert.That(Uploads.IsMachine(_body), Is.True);
            Convert("Human", WGBiotype.Organic);
            Assert.That(Uploads.IsMachine(_body), Is.False, "a Human made flesh again still counts.");

            var protogen = SEntMan.SpawnAttachedTo("MobProtogen", At(-1f));
            Assert.That(Uploads.IsMachine(protogen), Is.True);

            var driven = SEntMan.SpawnAttachedTo(Cyborg, At(-1f));
            Assert.That(Uploads.IsMachine(driven), Is.True);
            SEntMan.EnsureComponent<AiRemoteControllerComponent>(driven).AiHolder = _brain;
            Assert.That(Uploads.IsMachine(driven), Is.False, "a cyborg an AI is out in has no mind of its own.");
            SEntMan.GetComponent<AiRemoteControllerComponent>(driven).AiHolder = null;
        });
    }

    /// <summary>A core that is loose, closed or taken takes nobody. Its ship's owner can use one they closed, and has no laws in it.</summary>
    [Test]
    public async Task CoreRefusesTest()
    {
        await Start("MobIPC");
        await Server.WaitAssertion(() =>
        {
            var transforms = SEntMan.System<SharedTransformSystem>();
            transforms.Unanchor(_core, SEntMan.GetComponent<TransformComponent>(_core));
            Assert.That(Refused(), Is.EqualTo("wg-core-refuse-loose"));
            transforms.AnchorEntity((_core, SEntMan.GetComponent<TransformComponent>(_core)));
            Assert.That(Refused(), Is.Null);

            SEntMan.System<WGAiCoreExitSystem>().SetClosed(_core, true);
            Assert.That(Refused(), Is.EqualTo("wg-core-refuse-closed"));
            SEntMan.EnsureComponent<WGShipAccessComponent>(Ship).OwnerUsers.Add(Player.UserId);
            Assert.That(Refused(), Is.Null);

            var stranger = Minds.CreateMind(null, "Stranger");
            Minds.TransferTo(stranger, _brain);
            Assert.That(Refused(), Is.EqualTo("wg-core-refuse-full"));
            Minds.TransferTo(stranger, null, createGhost: false);
        });
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SiliconLawSystem>().GetLaws(_brain).Laws, Is.Empty, "an owner has no laws in the core of their own ship.");
            Assert.That(Uploads.TryComeHome(_brain, "wg-core-home"), Is.True);
            AssertHome();
            Assert.That(SEntMan.System<SiliconLawSystem>().GetLaws(_brain).Laws, Is.Not.Empty, "the core lost its laws for good.");
        });
    }

    /// <summary>A faction's core takes only that faction's machines.</summary>
    [Test]
    public async Task FactionCoreTest()
    {
        await Start("MobIPC", "PlayerStationAiTSFMC");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Refused(), Is.EqualTo("wg-core-refuse-company"));
            SEntMan.EnsureComponent<CompanyComponent>(_body).CompanyName = "TSF";
            Assert.That(Refused(), Is.Null);
        });
    }

    /// <summary>The hours the core's ghost role asks for count here too.</summary>
    [Test]
    public async Task PlayTimeCountsTest()
    {
        await Start("MobIPC");
        await OverrideCVar(Side.Server, CCVars.GameRoleTimers, true);
        await Server.WaitAssertion(() => Assert.That(Refused(), Is.EqualTo("wg-core-refuse-player")));
    }

    /// <summary>Someone else's ship takes a mind only with its owner's leave, and the owner can send it back.</summary>
    [Test]
    public async Task OwnersLeaveTest()
    {
        await Start("MobSynth");
        EntityUid owner = default;
        await Server.WaitPost(() => owner = SlimeTestKit.PlaceBody(SEntMan, _map, "MobHuman", -1f));
        var others = await Server.AddDummySessions(1);
        await Server.WaitAssertion(() =>
        {
            Server.PlayerMan.SetAttachedEntity(others[0], owner);
            SEntMan.EnsureComponent<WGShipAccessComponent>(Ship).OwnerUsers.Add(others[0].UserId);
            Assert.That(Uploads.TryStartMove(_body, Host), Is.False, "it went in without leave.");
            Assert.That(Uploads.TryMove(_body, Host), Is.False);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept((owner, null), "WGCoreLeaveAsk"), Is.True, "the owner wasn't asked.");
            Assert.That(Uploads.HasLeave(_body, Ship), Is.True);
        });
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Uploads.SendHome(_brain, _body), Is.False, "someone else than the owner sent them back.");
            Assert.That(Uploads.SendHome(_brain, owner), Is.True);
            AssertHome();
            Assert.That(Uploads.HasLeave(_body, Ship), Is.False);
        });
    }

    /// <summary>The mind stays in the core when its body dies or is destroyed. Losing the core after that makes it a ghost.</summary>
    [Test]
    [PairConfig(nameof(PsInRound))]
    public async Task BodyLostTest()
    {
        await Start(Cyborg);
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<MobStateSystem>().ChangeMobState(_body, MobState.Dead);
            Assert.That(Player.AttachedEntity, Is.EqualTo(_brain));
            Assert.That(Uploads.HasLivingBody(_brain), Is.False);
            Assert.That(Uploads.TryStartReturn(Mind), Is.False, "it went back into a dead body.");

            SEntMan.DeleteEntity(_body);
            Assert.That(Player.AttachedEntity, Is.EqualTo(_brain), "the mind went with the body.");
            Assert.That(Mind.Comp.Body, Is.Null);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Player.AttachedEntity, Is.EqualTo(_brain), "the mind didn't stay in the core.");
            SEntMan.DeleteEntity(_core);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<GhostComponent>(Player.AttachedEntity), Is.True));
    }

    /// <summary>A core that is destroyed, unbolted or emptied by an intellicard throws the mind back into its body.</summary>
    [TestCase("destroyed")]
    [TestCase("unbolted")]
    [TestCase("carded")]
    public async Task CoreLostTest(string how)
    {
        await Start("MobIPC");
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            switch (how)
            {
                case "destroyed":
                    SEntMan.DeleteEntity(_core);
                    break;
                case "unbolted":
                    SEntMan.System<SharedTransformSystem>().Unanchor(_core, SEntMan.GetComponent<TransformComponent>(_core));
                    break;
                default:
                    var containers = SEntMan.System<SharedContainerSystem>();
                    Assert.That(containers.Remove(_brain, containers.GetContainer(_core, StationAiCoreComponent.Container)), Is.True);
                    break;
            }

            AssertHome();
        });
    }

    /// <summary>A body without its mind can't be sold with the ship or put into cryosleep, and a sale sends the mind back to it.</summary>
    [Test]
    public async Task SaleAndCryoTest()
    {
        await Start("MobIPC");
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            var pod = SEntMan.SpawnAttachedTo("MachineCryoSleepPod", At(0f, 2f));
            Assert.That(SEntMan.System<CryoSleepSystem>().InsertBody(_body, SEntMan.GetComponent<CryoSleepComponent>(pod), false), Is.False);

            var storage = SEntMan.SpawnAttachedTo("CryogenicSleepUnit", At(0f, 2f));
            var containers = SEntMan.System<SharedContainerSystem>();
            var bed = containers.GetContainer(storage, SEntMan.GetComponent<CryostorageComponent>(storage).ContainerId);
            Assert.That(containers.Insert(_body, bed), Is.False, "the body went into cryostorage without its mind.");

            var locker = SEntMan.SpawnAttachedTo("LockerSteel", At(0f, -1f));
            Assert.That(SEntMan.System<EntityStorageSystem>().Insert(_body, locker), Is.True, "Precondition: the body fits the locker.");
            var found = SEntMan.System<ShipyardSystem>().FoundOrganics(locker, SEntMan.GetEntityQuery<MobStateComponent>(), SEntMan.GetEntityQuery<TransformComponent>());
            Assert.That(found, Is.EqualTo(BodyName), "the ship would be sold with the body aboard.");

            SEntMan.System<WGAiSellUpSystem>().GhostAi(_brain, _core, At(0f));
            AssertHome();
        });
    }

    /// <summary>A body carried off the ship is out of reach, and doesn't keep its mind from leaving the core another way.</summary>
    [Test]
    public async Task BodyOutOfReachTest()
    {
        await Start("MobIPC");
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Uploads.CanReturn(Mind), Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(_body, new EntityCoordinates(_map.MapUid, new Vector2(200f, 200f)));
            Assert.That(Uploads.HasLivingBody(_brain), Is.True, "Precondition: the body is alive.");
            Assert.That(Uploads.CanReturn(Mind), Is.False);
        });
    }

    /// <summary>A sale brings someone home who is out in a cyborg, and doesn't leave them in it.</summary>
    [Test]
    public async Task SaleWhileInCyborgTest()
    {
        await Start("MobIPC");
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            var driven = SEntMan.SpawnAttachedTo("WGAiCoreTestBorg", At(0f, 2f));
            SEntMan.System<AiRemoteControlSystem>().AiTakeControl(_brain, driven);
            Assert.That(Player.AttachedEntity, Is.EqualTo(driven), "Precondition: the AI is out in the cyborg.");

            var sold = new ShipSoldEvent(Ship, _core, Ship, 0);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref sold);
            AssertHome();
            Assert.That(Minds.TryGetMind(driven, out _, out _), Is.False);
            Assert.That(SEntMan.GetComponent<AiRemoteControllerComponent>(driven).AiHolder, Is.Null);
        });
    }

    /// <summary>A cyborg that gets another player's brain is theirs. The first mind keeps the core, and its own loose brain after that.</summary>
    [Test]
    public async Task BodyGetsAnotherBrainTest()
    {
        await Start(Cyborg);
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var slot = containers.GetContainer(_body, SEntMan.GetComponent<BorgChassisComponent>(_body).BrainContainerId);
            var old = Mind.Comp.BodyBrain!.Value;
            Assert.That(containers.Remove(old, slot), Is.True);

            var other = SEntMan.SpawnAttachedTo("PositronicBrain", At(0f, 2f));
            var stranger = Minds.CreateMind(null, "Stranger");
            Minds.TransferTo(stranger, other);
            Assert.That(containers.Insert(other, slot), Is.True);

            Assert.That(Minds.TryGetMind(_body, out var now, out _), Is.True);
            Assert.That(now, Is.EqualTo(stranger.Owner));
            Assert.That(SEntMan.HasComponent<WGEmptyBodyComponent>(_body), Is.False, "the new mind's body still counts as empty.");
            Assert.That(SEntMan.GetComponent<PowerCellDrawComponent>(_body).Enabled, Is.True, "the new mind's body is switched off.");
            Assert.That(Player.AttachedEntity, Is.EqualTo(_brain));
            Assert.That(Uploads.TryStartReturn(Mind), Is.False);

            SEntMan.DeleteEntity(_core);
            Assert.That(Player.AttachedEntity, Is.EqualTo(old), "the first mind didn't get its own brain back.");
            Assert.That(Minds.TryGetMind(_body, out now, out _) && now == stranger.Owner, Is.True, "the new mind was thrown out.");
            Assert.That(SEntMan.GetComponent<PowerCellDrawComponent>(_body).Enabled, Is.True);
        });
    }

    /// <summary>The Cent-Sec core is made from the ship core, and takes nobody all the same.</summary>
    [Test]
    public async Task CentSecCoreTest()
    {
        await Start("MobIPC", "PlayerStationAiSecurity");
        await Server.WaitAssertion(() => Assert.That(Refused(), Is.EqualTo("wg-core-refuse-closed")));
    }

    /// <summary>Ghosting out of the core gives up both. The body is nobody's after that, and the core opens to ghosts.</summary>
    [Test]
    public async Task GhostingTest()
    {
        await Start("MobIPC");
        await MoveIn();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Minds.TryGetMind(Player, out var mindId, out var mind), Is.True);
            Assert.That(SEntMan.System<GhostSystem>().OnGhostAttempt(mindId, true, viaCommand: true, mind: mind), Is.True);
            Assert.That(mind!.OwnedEntity, Is.Not.EqualTo(_brain), "the ghost still holds the core.");
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(_body), Is.True);
            Assert.That(SEntMan.HasComponent<WGEmptyBodyComponent>(_body), Is.False);
            Assert.That(SEntMan.HasComponent<WGCoreMindComponent>(_brain), Is.False);
            Assert.That(SEntMan.HasComponent<WGCoreOccupiedComponent>(_core), Is.False);
        });
    }
}
