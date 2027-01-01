#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Augments;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.Station.Systems;
using Content.Server.Telephone;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Onyx.Body;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Telephone;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Bug reports from the 2026-12-05 feedback export: bodies, species, speech and spawns.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1205BodiesTest
{
    private const string TestPhone = "WGTestBodiesPhone";
    private const string SpawnerSource = "WGTestBodiesSpawnerSource";
    private const string SpawnedThing = "WGTestBodiesSpawnedThing";
    private const string CustomSpecies = "Starborn";
    private static readonly ProtoId<LanguagePrototype> Thaveyan = "Thaveyan";
    private static readonly ProtoId<WGAugmentPrototype> HaloBurst = "WGAugmentHaloBurst";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {TestPhone}
  name: test phone
  components:
  - type: Appearance
  - type: Speech
  - type: Telephone
    requiresPower: false
    speakerVolume: Speak
    listeningRange: 3
    transmissionRange: Unlimited
    compatibleRanges: [ Unlimited ]

- type: entity
  id: {SpawnedThing}
  name: spawned thing

- type: entity
  id: {SpawnerSource}
  name: spawner source
  components:
  - type: EntityTableSpawner
    deleteSpawnerAfterSpawn: false
    offset: 0
    table: !type:AllSelector
      children:
      - id: {SpawnedThing}
";

    /// <summary>#1812: a custom species name shows on examine only while the face does.</summary>
    [Test]
    public async Task CustomSpeciesHiddenByMaskTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var humanoids = server.System<SharedHumanoidAppearanceSystem>();
            var cards = server.System<Content.Server._WG.ExamineCard.ExamineCardSystem>();
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var viewer = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            humanoids.LoadProfile(mob, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCustomSpeciesName(CustomSpecies));
            var appearance = em.GetComponent<HumanoidAppearanceComponent>(mob);

            Assert.That(humanoids.GetVisibleSpecies(mob, appearance), Is.EqualTo(CustomSpecies));
            Assert.That(cards.BuildCard(mob, viewer).Species, Is.EqualTo(CustomSpecies));

            var mask = em.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(server.System<InventorySystem>().TryEquip(mob, mask, "mask", silent: true, force: true));

            var basic = humanoids.GetSpeciesRepresentation("Human");
            Assert.Multiple(() =>
            {
                Assert.That(humanoids.GetVisibleSpecies(mob, appearance), Is.EqualTo(basic),
                    "the examine text names the custom species through a mask.");
                Assert.That(cards.BuildCard(mob, viewer).Species, Is.EqualTo(basic),
                    "the examine card names the custom species through a mask.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1688: an artifact in a bag spawns its mob beside the bag, not as a hidden child of it.</summary>
    [Test]
    public async Task ArtifactSpawnLeavesBagTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var containers = server.System<SharedContainerSystem>();
            var bag = em.SpawnAttachedTo(null, map.GridCoords);
            var pocket = containers.EnsureContainer<Container>(bag, "wg-test-bag");
            var artifact = em.SpawnAttachedTo(null, map.GridCoords);
            Assert.That(containers.Insert(artifact, pocket));

            // As XAEApplyComponents does: the spawner is added to the artifact where it is, and spawns at once.
            em.AddComponents(artifact, server.ProtoMan.Index<EntityPrototype>(SpawnerSource));

            var spawned = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == SpawnedThing)
                    spawned.Add(uid);
            }

            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(em.GetComponent<TransformComponent>(spawned[0]).ParentUid, Is.EqualTo(map.Grid.Owner),
                    "the spawn was parented to the bag it can't be seen in.");
                Assert.That(containers.IsEntityOrParentInContainer(spawned[0]), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1649: a call carries the speaker's language, not the phone's Universal.</summary>
    [Test]
    public async Task TelephoneKeepsSpeakersLanguageTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var minds = em.System<SharedMindSystem>();
        var phones = em.System<TelephoneSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var thaveyan = server.ProtoMan.Index(Thaveyan);
        var spawned = new List<EntityUid>();
        EntityUid speaker = default;

        await server.WaitAssertion(() =>
        {
            // Far enough apart that the listener hears only the far phone.
            var there = map.GridCoords.Offset(new Vector2(30, 0));
            var near = em.SpawnAttachedTo(TestPhone, map.GridCoords);
            var far = em.SpawnAttachedTo(TestPhone, there);
            speaker = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var listener = em.SpawnAttachedTo("MobHuman", there);
            spawned.AddRange(new[] { near, far, speaker, listener });
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, listener);

            Entity<TelephoneComponent> a = (near, em.GetComponent<TelephoneComponent>(near));
            Entity<TelephoneComponent> b = (far, em.GetComponent<TelephoneComponent>(far));
            phones.CallTelephone(a, b, speaker);
            phones.AnswerTelephone(b, listener);
            Assert.That(a.Comp.CurrentState, Is.EqualTo(TelephoneState.InCall));
        });
        await pair.RunTicksSync(5);

        var before = chat.History.Count;
        await server.WaitPost(() => em.System<ChatSystem>().TrySendInGameICMessage(speaker, "meet me at the dock",
            InGameICChatType.Speak, ChatTransmitRange.Normal, languageOverride: thaveyan));

        List<ChatMessage> Heard() => chat.History.Skip(before).Select(h => h.Msg).Where(m => m.Channel == ChatChannel.Local).ToList();
        for (var i = 0; i < 120 && Heard().Count == 0; i++)
        {
            await pair.RunTicksSync(1);
        }

        var heard = Heard();
        Assert.That(heard, Is.Not.Empty, "the far phone relayed nothing.");
        Assert.That(heard[0].WrappedMessage, Does.Contain("font=\"Thaveyan\""),
            "the call was relayed in Universal, not the language it was spoken in.");

        await server.WaitPost(() =>
        {
            foreach (var uid in spawned)
            {
                em.DeleteEntity(uid);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1598: a chest implant the body spawned with is fitted, so a forfeit takes it and its unlock and leaves nothing
    /// to sell back in the creator.
    /// </summary>
    [TestCase("Human")]
    [TestCase("Shadekin")]
    public async Task ForfeitTakesChestImplantTest(string species)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var augments = server.System<WGAugmentSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var map = await pair.CreateTestMap();
        var userId = new NetUserId(Guid.NewGuid());
        const int slot = 0;

        var halo = new WGAugmentPick(HaloBurst);
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species)
            .WithAugmentImplants(new[] { halo })
            .WithAugmentUnlocks(new[] { HaloBurst });
        await db.InitPrefsAsync(userId, profile, default);

        EntityUid mob = default;
        var unfitted = new HashSet<WGAugmentPick>();
        await server.WaitPost(() =>
        {
            mob = spawning.SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            unfitted = augments.Unfitted(mob, profile);
        });
        Assert.That(unfitted, Is.Empty, $"a {species} spawned with the halo burst reads as never having had it.");

        var played = new WGAugmentSystem.PlayedCharacter(slot, EntityUid.Invalid, mob,
            new Dictionary<WGAugmentPlace, WGAugmentChoice>(), new HashSet<WGAugmentPick> { halo }) { Unfitted = unfitted };
        Task? forfeit = null;
        await server.WaitPost(() => forfeit = augments.Forfeit(userId, played, "wg-augments-forfeit"));
        Assert.That(forfeit, Is.Not.Null);
        await PoolManager.WaitUntil(server, () => forfeit!.IsCompleted, maxTicks: 300);
        Assert.That(forfeit!.IsCompletedSuccessfully, $"The forfeit failed: {forfeit.Exception}");

        var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(userId, default))!.Characters[slot];
        Assert.Multiple(() =>
        {
            Assert.That(stored.AugmentImplants, Is.Empty, "the forfeit left the halo burst picked.");
            Assert.That(stored.AugmentUnlocks, Is.Empty, "the forfeit left the halo burst's unlock to sell back.");
        });

        await server.WaitPost(() => entities.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Owner calls: #1837 the reviver carries 70u and runs it all in by the first shock; #1603 a slime's core takes a
    /// smaller share of torso hits than a brain, keeping the brain's other organ data.
    /// </summary>
    [Test]
    public async Task PrototypeCallsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var proto = server.ProtoMan;

            Assert.That(proto.Index<EntityPrototype>("WGAutosurgeonReviver").TryComp<AutoSurgeonComponent>(out var surgeon, factory),
                Is.True);
            var reviver = (WGReviverComponent) surgeon!.ComponentsToUser!["WGReviver"].Component;

            Assert.That(proto.Index<EntityPrototype>("SentientSlimeCore").TryComp<OrganDamageComponent>(out var core, factory),
                Is.True);
            Assert.That(proto.Index<EntityPrototype>("OrganHumanBrain").TryComp<OrganDamageComponent>(out var brain, factory),
                Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(reviver.Reserve, Is.EqualTo(70f), "#1837: the reviver's reserve.");
                Assert.That(reviver.InfuseRate * reviver.ChargeTime.TotalSeconds, Is.GreaterThanOrEqualTo(reviver.Reserve),
                    "#1837: the reserve isn't all in by the first shock.");

                Assert.That(core!.SelectionWeight, Is.EqualTo(0.4f).Within(0.0001f), "#1603: the slime core's share of torso hits.");
                Assert.That(core.HitChance, Is.EqualTo(brain!.HitChance).Within(0.0001f), "#1603: the core lost the brain's hit chance.");
                Assert.That(core.DamageMultipliers, Is.EquivalentTo(brain.DamageMultipliers),
                    "#1603: the core lost the brain's damage multipliers.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1683: every mob whose reactions wash chemical burns off with water also cools hot cyberware and lets
    /// antiseptics clean its wounds, as the humanoid base does.
    /// </summary>
    [Test]
    public async Task WashingSpeciesAlsoCoolAndDisinfectTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var checkedCount = 0;

            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<ReactiveComponent>(out var reactive, factory)
                        || reactive.Reactions == null)
                        continue;

                    var effects = reactive.Reactions.SelectMany(r => r.Effects).Select(e => e.GetType().Name).ToList();
                    if (!effects.Contains("WashChemicalBurns"))
                        continue;

                    checkedCount++;
                    Assert.That(effects, Does.Contain("WolfmedCoolOverheating"), $"{proto.ID} doesn't cool hot cyberware with water.");
                    Assert.That(effects, Does.Contain("WolfmedCleanWounds"), $"{proto.ID} can't have its wounds cleaned with antiseptics.");
                }
            });

            Assert.That(checkedCount, Is.GreaterThan(0), "No mob washes chemical burns, so nothing was checked.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1824: answering the song while down and joining the Choir gets the body back up. The heal leaves someone else's
    /// loose limb alone, and leaving the Choir gives back the revive setting the heal changed.
    /// </summary>
    [Test]
    public async Task ChoirJoinGetsDownedPlayerUpTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var s = new WolfmedScenario(em);
        var mobState = em.System<MobStateSystem>();
        EntityUid body = default;
        EntityUid limb = default;
        var allowedBefore = false;

        await server.WaitPost(() =>
        {
            s.SetAir(map.MapUid, true);
            body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            limb = em.SpawnAttachedTo("LeftArmHuman", map.GridCoords);
            // As a cyborg has: the heal switches it off, so leaving has to put it back.
            em.System<MobThresholdSystem>().SetAllowRevives(body, true);
            allowedBefore = em.GetComponent<MobThresholdsComponent>(body).AllowRevives;
        });
        await pair.RunSeconds(2);

        // Bled out past the line where Wolfmed puts a body under.
        await server.WaitPost(() => s.SetBlood(body, 0.33f));
        await pair.RunSeconds(2);

        bool Down() => mobState.IsCritical(body) || em.HasComponent<WolfmedDownedComponent>(body);
        await server.WaitAssertion(() =>
        {
            Assert.That(Down(), Is.True, "the fixture never went down.");
            em.System<WGChoirSystem>().Join(body);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGChoirMemberComponent>(body), Is.True);
            Assert.That(mobState.IsAlive(body), Is.True, "a downed player who joined the Choir is still out.");
            Assert.That(Down(), Is.False, "a downed player who joined the Choir is still down.");
            Assert.That(em.EntityExists(limb) && !em.IsQueuedForDeletion(limb), Is.True,
                "joining the Choir deleted a loose limb that may be someone else's.");

            em.RemoveComponent<WGChoirMemberComponent>(body);
            Assert.That(em.GetComponent<MobThresholdsComponent>(body).AllowRevives, Is.EqualTo(allowedBefore),
                "leaving the Choir didn't give back the body's revive setting.");
        });

        await server.WaitPost(() =>
        {
            em.DeleteEntity(body);
            em.DeleteEntity(limb);
        });
        await pair.CleanReturnAsync();
    }
}
