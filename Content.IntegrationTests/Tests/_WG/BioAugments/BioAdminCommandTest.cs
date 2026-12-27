#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.Server._WG.Augments;
using Content.Server._WG.BioAugments;
using Content.Server.Preferences.Managers;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Biotype;
using Content.Shared.Actions;
using Content.Shared._Goobstation.Autosurgeon;
using Robust.Shared.Timing;
using Content.Shared.Body.Systems;
using Content.Shared.Overlays;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Server.Console;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BioAugments;

/// <summary>Exercise the registered console commands, their live effects and character-slot isolation.</summary>
[TestFixture]
[TestOf(typeof(WGBioCommand))]
public sealed class BioAdminCommandTest
{
    /// <summary>Capture expected validation errors without triggering the test host's fail-on-error handler.</summary>
    private sealed class ValidationShell(IConsoleHost host) : IConsoleShell
    {
        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;
        private string? _error;

        public void Reject(string verb, string character, string args)
        {
            _error = null;
            var input = args.Split(' ', StringSplitOptions.RemoveEmptyEntries).Prepend(character).ToArray();
            host.AvailableCommands["wg_bioaugments_" + verb].Execute(this, string.Join(" ", input), input);
            Assert.That(_error, Is.Not.Null.And.Not.Empty);
        }

        public void WriteError(string text) => _error = text;
        public void WriteLine(string text) => Assert.Fail(text);
        public void WriteLine(FormattedMessage message) => Assert.Fail();
        public void ExecuteCommand(string command) => Assert.Fail();
        public void RemoteExecuteCommand(string command) => Assert.Fail();
        public void Clear() { }
    }

    [Test]
    public async Task EditBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var console = server.ResolveDependency<IServerConsoleHost>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var bio = server.System<WGBioAugmentSystem>();
        var map = await pair.CreateTestMap();
        var player = pair.Player!;
        // The grant checks the saved slot as well as the body. A random profile can be synthetic.
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(player.UserId, 0,
            HumanoidCharacterProfile.DefaultWithSpecies("Human")));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            const string name = "Alex Morgan";
            server.System<MetaDataSystem>().SetEntityName(mob, name);
            var hardware = server.System<WGAugmentSystem>();
            server.PlayerMan.SetAttachedEntity(player, mob);
            void Deploy(EntityUid body) =>
                hardware.Track(player.UserId, new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, body, new(), new()));
            var selector = WGBioCommand.Selectors(new[] { (name, player.Name, mob) }).Single().Selector;
            void Run(string verb, string args = "") =>
                console.ExecuteCommand(null, $"wg_bioaugments_{verb} \"{selector}\" {args}".TrimEnd());
            WGBioHostComponent Host() => entities.GetComponent<WGBioHostComponent>(mob);

            var validation = new ValidationShell(console);
            var add = console.AvailableCommands["wg_bioaugments_add"];
            CompletionOption[] Characters() => add.GetCompletion(validation, new[] { "" }).Options;
            Assert.That(Characters(), Is.Empty, "An attached body alone is not a deployment.");
            Deploy(mob);
            Assert.That(Characters().Single().Value, Is.EqualTo(selector));
            validation.Reject("status", name, "");
            Assert.That(Characters().Single().Hint, Is.EqualTo(player.Name));
            validation.Reject("status", entities.GetNetEntity(mob).ToString(), "");
            validation.Reject("status", "Alex", "");
            var options = add.GetCompletion(validation, new[] { name, "WG" }).Options;
            Assert.That(options.Select(o => o.Value), Is.EquivalentTo(proto.EnumeratePrototypes<WGBioAugmentPrototype>().Select(m => m.ID)));
            Assert.That(add.Help, Does.Contain("--persist"));

            Run("status");
            validation.Reject("add", selector, "WGAmberShroud 4");
            validation.Reject("add", selector, "MissingMutation 1");
            server.PlayerMan.SetAttachedEntity(player, null);
            Assert.That(Characters(), Is.Empty);
            validation.Reject("add", selector, "WGAmberShroud 2 --persist");
            server.PlayerMan.SetAttachedEntity(player, mob);
            Assert.That(entities.HasComponent<WGBioHostComponent>(mob), Is.False);
            Run("add", "WGAmberShroud 2");
            Assert.That(Host().Reserve.Stages["WGAmberShroud"], Is.EqualTo(2));
            Assert.That(Host().Reserve.Fuel, Is.EqualTo(WGBioReserve.Capacity));
            Assert.That(bio.CaptureDna(mob), Is.Empty);
            Run("serum", "0");
            var action = entities.GetComponent<WorldTargetActionComponent>(Host().Actions["WGAmberShroud"]);
            Assert.That(action.Enabled, Is.False);
            validation.Reject("serum", selector, "151");
            Assert.That(Host().Reserve.Fuel, Is.Zero);
            Run("serum", "29");
            Assert.That(action.Enabled, Is.True);
            Run("all", "3");
            Assert.That(Host().Reserve.Stages.Count, Is.EqualTo(options.Length));
            Assert.That(Host().Reserve.Stages.Values, Is.All.EqualTo(3));
            Assert.That(Host().Reserve.Fuel, Is.EqualTo(29 * WGBioReserve.Units));
            Assert.That(entities.HasComponent<NightVisionComponent>(mob), Is.True);
            var oldId = Host().Actions["WGAbductingTendril"];
            var actions = server.System<SharedActionsSystem>();
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            actions.SetCooldown(oldId, now, now + TimeSpan.FromSeconds(15));
            Run("add", "WGAbductingTendril 2");
            var replacement = Host().Actions["WGAbductingTendril"];
            Assert.That(replacement, Is.Not.EqualTo(oldId));
            Assert.That(entities.GetComponent<EntityTargetActionComponent>(replacement).Cooldown?.End,
                Is.EqualTo(now + TimeSpan.FromSeconds(15)));
            Run("remove", "WGAmberShroud");
            Assert.That(Host().Actions.ContainsKey("WGAmberShroud"), Is.False);
            Assert.That(bio.AdminStatus(mob), Does.Contain("WGBloodBoil=3"));
            Run("clear");
            Assert.That(entities.HasComponent<WGBioHostComponent>(mob), Is.False);
            Assert.That(entities.HasComponent<WGBioStatusComponent>(mob), Is.False);
            Assert.That(entities.HasComponent<NightVisionComponent>(mob), Is.False);
            Assert.That(entities.HasComponent<WGBioTemporaryComponent>(mob), Is.False);

            var machine = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.EnsureComponent<WGBiotypeComponent>(machine).Biotype = WGBiotype.Synthetic;
            var namesakes = WGBioCommand.Selectors(new[] { (name, "one", mob), ("alex morgan", "two", machine) }).ToArray();
            Assert.That(namesakes.Single(c => c.Body == mob).Selector, Does.StartWith("Alex Morgan (one #"));
            Assert.That(namesakes.Single(c => c.Body == machine).Selector, Does.StartWith("alex morgan (two #"));

            server.PlayerMan.SetAttachedEntity(player, machine);
            Assert.That(Characters(), Is.Empty);
            server.System<MetaDataSystem>().SetEntityName(machine, name);
            Deploy(machine);
            Assert.That(Characters().Single().Value, Is.Not.EqualTo(selector));
            validation.Reject("bank", selector, "100");
            validation.Reject("all", Characters().Single().Value, "1");
            Assert.That(entities.HasComponent<WGBioHostComponent>(machine), Is.False);
            server.PlayerMan.SetAttachedEntity(player, mob);
            Deploy(mob);
            var root = server.System<SharedBodySystem>().GetRootPartOrNull(mob)!.Value.Entity;
            entities.EnsureComponent<CyberneticsComponent>(root);
            validation.Reject("add", selector, "WGBloodBoil 2");
            Assert.That(entities.HasComponent<WGBioHostComponent>(mob), Is.False);
            server.PlayerMan.SetAttachedEntity(player, null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SeparateEventAndSavedChanges()
    {
        // Dirty: the character deployed here stays on record, and the next lobby test's orders for its slot would be refused.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var console = server.ResolveDependency<IServerConsoleHost>();
        var hardware = server.System<WGAugmentSystem>();
        var bio = server.System<WGBioAugmentSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var map = await pair.CreateTestMap();
        var states = client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
        const string original = "Bio:DNA:WGSecondaryHeart=2";
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBioAugments(original, 11);
        Task? setup = null;
        await server.WaitPost(() => setup = prefs.SetProfile(user, 0, profile));
        await PoolManager.WaitUntil(server, () => setup!.IsCompleted, 300);
        Assert.That(setup!.IsCompletedSuccessfully, Is.True);
        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            hardware.OnSpawned(mob, user, Stored(), new WGAugmentSpawnSlot(0, EntityUid.Invalid));
            var played = new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(), new());
            const string name = "Cora Lane";
            server.System<MetaDataSystem>().SetEntityName(mob, name);
            var selector = WGBioCommand.Selectors(hardware.DeployedBioCharacters()).Single().Selector;
            void Run(string verb, string args = "") =>
                console.ExecuteCommand(null, $"wg_bioaugments_{verb} \"{selector}\" {args}".TrimEnd());

            bio.SetSleeping(mob, true);
            new ValidationShell(console).Reject("bank", selector, "150");
            Assert.That(Stored().BankedGoo, Is.EqualTo(11));
            bio.SetSleeping(mob, false);
            Run("all", "3");
            Run("serum", "150");
            Assert.That(hardware.SaveBody(user, played, mob), Is.Null);
            Assert.That(Stored().BioAugments, Is.EqualTo(original));
            new ValidationShell(console).Reject("bank", selector, "1001");
            Assert.That(Stored().BankedGoo, Is.EqualTo(11));
            Run("bank", "1000");
            Assert.That(Stored().BankedGoo, Is.EqualTo(1000));
            Run("add", "WGAmberShroud 1 --persist");
            Assert.That(Stored().BioAugments, Is.EqualTo("Bio:DNA:WGAmberShroud=1,WGSecondaryHeart=2"));
            new ValidationShell(console).Reject("serum", selector, "42 --persist");
            Run("serum", "42");
            Run("remove", "WGAmberShroud --persist");
            Assert.That(Stored().BioAugments, Is.EqualTo("Bio:DNA:WGSecondaryHeart=2"));
            Run("clear");
            Assert.That(entities.HasComponent<WGBioHostComponent>(mob), Is.False);
            Assert.That(hardware.SaveBody(user, played, mob), Is.Null);
            Assert.That(bio.CaptureDna(mob), Is.EqualTo(Stored().BioAugments));
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.Empty);
            var kit = entities.SpawnAttachedTo("WGAutosurgeonPainEditor", map.GridCoords);
            var component = entities.GetComponent<AutoSurgeonComponent>(kit);
            var surgeon = server.System<AutoSurgeonSystem>();
            Assert.That(surgeon.WgRefusesHost((kit, component), mob, mob), Is.True);
            Assert.That(surgeon.WgApplyUpgrade(mob, component), Is.False);
            Run("clear", "--persist");
            Assert.That(entities.HasComponent<WGBioStatusComponent>(mob), Is.False);
            Assert.That(Stored().BioAugments, Is.Empty);
            Assert.That(Stored().BankedGoo, Is.EqualTo(1000));
            Assert.That(bio.CaptureDna(mob), Is.Empty);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }
}
