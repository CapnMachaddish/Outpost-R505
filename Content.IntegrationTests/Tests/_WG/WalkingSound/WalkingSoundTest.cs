#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Mono.Company;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.WalkingSound;
using Content.Server._Mono.Cloning;
using Content.Shared._WG.Augments;
using Content.Shared._WG.InnateOrgans;
using Content.Server.Database;
using Content.Server.Physics.Controllers;
using Content.Server.Station.Systems;
using Content.Shared._WG.WalkingSound;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.WalkingSound;

/// <summary>The profile keeps a walking sound, a character's steps make it only without shoes, and the creator sets it.</summary>
[TestFixture]
[TestOf(typeof(WGWalkingSoundSystem))]
public sealed class WalkingSoundTest
{
    private const string Heels = "WGWalkingSoundHeels";
    private const string Spurs = "WGWalkingSoundSpurs";
    private const string HeelsCollection = "FootstepHighHeels";

    [Test]
    public async Task ProfileTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        HumanoidCharacterProfile heels = default!;

        await server.WaitAssertion(() =>
        {
            var human = HumanoidCharacterProfile.RandomWithSpecies("Human");
            heels = (HumanoidCharacterProfile) human.WithWalkingSound(Heels).Validated(pair.Player!, IoCManager.Instance!);
            var unknown = (HumanoidCharacterProfile) human.WithWalkingSound("WGWalkingSoundNonsense")
                .Validated(pair.Player!, IoCManager.Instance!);

            Assert.Multiple(() =>
            {
                Assert.That(human.WalkingSound, Is.EqualTo(WGWalkingSoundRules.Default));
                Assert.That(heels.WalkingSound.Id, Is.EqualTo(Heels), "Validation dropped a real sound.");
                Assert.That(unknown.WalkingSound, Is.EqualTo(WGWalkingSoundRules.Default));
                Assert.That(heels.Clone().WalkingSound.Id, Is.EqualTo(Heels), "Copies drop the sound.");
                Assert.That(heels.MemberwiseEquals(heels.WithWalkingSound(Spurs)), Is.False);
                Assert.That(WGWalkingSoundRules.FromStored(""), Is.EqualTo(WGWalkingSoundRules.Default));
            });
        });

        var db = GetDb(server.ResolveDependency<IConfigurationManager>(), server.ResolveDependency<ILogManager>());
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, heels);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile) prefs!.Characters.Single().Value;
        Assert.That(loaded.WalkingSound.Id, Is.EqualTo(Heels), "The sound was not saved.");

        await pair.CleanReturnAsync();
    }

    [TestCase("Human")]
    [TestCase("Felinid", Description = "Silent without shoes until a sound is picked")]
    public async Task StepTest(string species)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var spawning = entMan.System<StationSpawningSystem>();
            var inventory = entMan.System<InventorySystem>();
            var profile = HumanoidCharacterProfile.RandomWithSpecies(species);
            var body = spawning.SpawnPlayerMob(map.GridCoords, job: null, profile.WithWalkingSound(Heels), station: null);
            inventory.TryUnequip(body, "shoes", silent: true, force: true);

            Assert.That(StepSound(entMan, body), Is.EqualTo(HeelsCollection), "Bare feet should make the picked sound.");

            var shoes = entMan.SpawnAttachedTo("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(inventory.TryEquip(body, shoes, "shoes", silent: true, force: true), "The shoes don't go on.");
            Assert.That(StepSound(entMan, body), Is.Not.EqualTo(HeelsCollection), "Worn shoes should keep their own sound.");

            inventory.TryUnequip(body, "shoes", silent: true, force: true);
            entMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
            Assert.That(StepSound(entMan, body), Is.Not.EqualTo(HeelsCollection),
                "Loading a default profile should take the picked sound off.");

            entMan.DeleteEntity(shoes);
            entMan.DeleteEntity(body);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LoudSuitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var walking = entMan.System<WGWalkingSoundSystem>();
            var body = entMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null,
                HumanoidCharacterProfile.RandomWithSpecies("Human"), station: null);
            inventory.TryUnequip(body, "shoes", silent: true, force: true);
            var barefoot = StepSound(entMan, body);

            var suit = entMan.SpawnAttachedTo("ClothingOuterHardsuitJuggernaut", map.GridCoords);
            Assert.That(inventory.TryEquip(body, suit, "outerClothing", silent: true, force: true), "The suit doesn't go on.");
            var stomp = StepSound(entMan, body);
            Assert.That(stomp, Is.Not.Null.And.Not.EqualTo(barefoot), "The suit has no footsteps of its own.");

            walking.SetWalkingSound(body, Heels);
            Assert.That(StepSound(entMan, body), Is.EqualTo(stomp), "A picked sound should not hide a loud suit.");

            entMan.DeleteEntity(suit);
            entMan.DeleteEntity(body);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GeneticCloneTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var cloning = entMan.System<GeneticCloningSystem>();
            var body = entMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null,
                HumanoidCharacterProfile.RandomWithSpecies("Human").WithWalkingSound(Heels), station: null);
            var record = cloning.Snapshot(body, EntityUid.Invalid);
            entMan.DeleteEntity(body);

            var clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), map.MapCoords);
            Assert.That(entMan.TryGetComponent<WGWalkingSoundComponent>(clone, out var walking), "The clone lost its walking sound.");
            Assert.That(walking!.Sound.Id, Is.EqualTo(Heels));
            entMan.DeleteEntity(clone);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OrganPreviewTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var editor = CreateEditor(client);
            var preview = editor.FindControl<WGWalkingSoundPreviewButton>("WalkingSoundPreview");
            var studio = client.ResolveDependency<IUserInterfaceManager>().GetUIController<CharacterStudioUIController>();
            editor.SetProfile(HumanoidCharacterProfile.RandomWithSpecies("IPC").WithWalkingSound(Heels), null);
            Assert.That((preview.Sound as SoundCollectionSpecifier)?.Collection, Is.EqualTo(HeelsCollection));

            studio.OrgansChanged!(new List<WGOrganPick> { new("WGNoisyServos", WGAugmentSlot.LeftLeg) });
            Assert.That((preview.Sound as SoundCollectionSpecifier)?.Collection, Is.EqualTo("FootstepBorg"),
                "Noisy servos drown the picked sound in game, so the preview should play them.");

            studio.OrgansChanged!(new List<WGOrganPick>());
            Assert.That((preview.Sound as SoundCollectionSpecifier)?.Collection, Is.EqualTo(HeelsCollection));
            studio.OrgansChanged = null;
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PreviewStopsWhenHiddenTest()
    {
        await using var pair = await PoolManager.GetServerClient();

        await pair.Client.WaitAssertion(() =>
        {
            var tab = new BoxContainer();
            var preview = new WGWalkingSoundPreviewButton();
            tab.AddChild(preview);
            preview.SetSound(new SoundCollectionSpecifier(HeelsCollection));
            preview.SetPlaying(true);

            tab.Visible = false;
            tab.Visible = true;
            Assert.That(preview.Playing, Is.False, "The preview should not resume after its tab was hidden.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CreatorTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var proto = client.ResolveDependency<IPrototypeManager>();
            var editor = CreateEditor(client);

            editor.SetProfile(HumanoidCharacterProfile.RandomWithSpecies("Human").WithWalkingSound(Heels), null);
            var button = editor.FindControl<OptionButton>("WalkingSoundButton");
            var sounds = WGWalkingSoundRules.Ordered(proto);
            Assert.That(sounds[button.SelectedId].ID, Is.EqualTo(Heels), "The dropdown doesn't show the profile's sound.");

            var preview = editor.FindControl<WGWalkingSoundPreviewButton>("WalkingSoundPreview");
            Assert.That(preview.Disabled, Is.False, "A picked sound can't be played.");
            preview.SetPlaying(true);

            // Raise the dropdown's pick the way a click on its popup does.
            var spurs = sounds.FindIndex(s => s.ID == Spurs);
            var picked = (Action<OptionButton.ItemSelectedEventArgs>?) typeof(OptionButton)
                .GetField(nameof(OptionButton.OnItemSelected), BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(button);
            picked!.Invoke(new OptionButton.ItemSelectedEventArgs(spurs, button));

            Assert.Multiple(() =>
            {
                Assert.That(editor.Profile!.WalkingSound.Id, Is.EqualTo(Spurs), "Picking a sound didn't change the profile.");
                Assert.That(button.SelectedId, Is.EqualTo(spurs));
                Assert.That(editor.IsDirty, "Picking a sound should mark the profile unsaved.");
                Assert.That(preview.Playing, "Picking another sound should keep the preview going.");
            });

            var none = sounds.FindIndex(s => s.ID == WGWalkingSoundRules.Default.Id);
            picked.Invoke(new OptionButton.ItemSelectedEventArgs(none, button));
            Assert.That(preview is { Playing: true, Disabled: false }, "The default should play the species' own steps.");

            editor.SetProfile(HumanoidCharacterProfile.RandomWithSpecies("Felinid"), null);
            Assert.That(preview is { Playing: false, Disabled: true }, "A species silent without shoes has nothing to play.");
            editor.SetProfile(HumanoidCharacterProfile.RandomWithSpecies("Felinid").WithWalkingSound(Heels), null);
            Assert.That(preview.Disabled, Is.False, "A silent species is heard once it picks a sound.");
        });

        await pair.CleanReturnAsync();
    }

    private static HumanoidProfileEditor CreateEditor(RobustIntegrationTest.ClientIntegrationInstance client)
    {
        return new HumanoidProfileEditor(
            client.ResolveDependency<IClientPreferencesManager>(),
            client.ResolveDependency<IConfigurationManager>(),
            client.ResolveDependency<IEntityManager>(),
            client.ResolveDependency<IFileDialogManager>(),
            client.ResolveDependency<ILogManager>(),
            client.ResolveDependency<IPlayerManager>(),
            client.ResolveDependency<IPrototypeManager>(),
            client.ResolveDependency<IResourceCache>(),
            client.ResolveDependency<JobRequirementsManager>(),
            client.ResolveDependency<MarkingManager>(),
            client.ResolveDependency<CompanyManager>());
    }

    /// <summary>The sound collection or file the mover picks for the body's next step, or null for a silent one.</summary>
    private static string? StepSound(IEntityManager entMan, EntityUid body)
    {
        var mobMover = entMan.GetComponent<MobMoverComponent>(body);
        mobMover.StepSoundDistance = 100f;

        var method = typeof(SharedMoverController).GetMethod("TryGetSound", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var args = new object?[]
        {
            false, body, entMan.GetComponent<InputMoverComponent>(body), mobMover,
            entMan.GetComponent<TransformComponent>(body), null, null,
        };
        var heard = (bool) method.Invoke(entMan.System<MoverController>(), args)!;
        if (!heard)
            return null;

        return args[5] switch
        {
            SoundCollectionSpecifier collection => collection.Collection,
            SoundPathSpecifier path => path.Path.ToString(),
            _ => null,
        };
    }

    private static ServerDbSqlite GetDb(IConfigurationManager cfg, ILogManager log)
    {
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, log.GetSawmill("db.ops"));
    }
}
