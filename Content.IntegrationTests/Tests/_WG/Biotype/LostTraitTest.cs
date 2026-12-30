#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Content.Client._WG.Biotype.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Server._NF.Traits.Assorted;
using Content.Server._WG.Warmth;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Traits;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Biotype;

/// <summary>
/// Uncloneable is closed to synthetics. Characters saved with it load, save and spawn as before, with every trait its
/// points paid for, until their player opens them in the character creator.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBiotypeGates))]
public sealed class LostTraitTest
{
    private const int Slot = 0;
    private static readonly ProtoId<TraitPrototype> Uncloneable = "Uncloneable";
    private static readonly ProtoId<TraitCategoryPrototype> Physical = "Physical";

    /// <summary>Uncloneable's 4 points help pay for 8 points of others, which are 2 over the limit without it.</summary>
    private static readonly ProtoId<TraitPrototype>[] Saved =
        { Uncloneable, "Steadfast", "SelfAware", "StrikingCalluses", "TemperatureTolerance" };

    private static HumanoidCharacterProfile Character(IPrototypeManager prototypes, IEnumerable<ProtoId<TraitPrototype>> traits,
        string species = "IPC")
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);
        foreach (var trait in traits)
            profile = profile.WithTraitPreference(trait, prototypes);
        return profile;
    }

    [TestCase("IPC", WGBiotype.Default, true)]
    [TestCase("Synth", WGBiotype.Default, true)]
    [TestCase("Human", WGBiotype.Synthetic, true)]
    [TestCase("Human", WGBiotype.Default, false)]
    [TestCase("IPC", WGBiotype.Organic, false)]
    public async Task UncloneableIsClosedToSynthetics(string species, WGBiotype biotype, bool closed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithBiotype(biotype);
            Assert.That(WGBiotypeGates.TraitBlocked(server.ProtoMan.Index(Uncloneable), profile, server.ProtoMan), Is.EqualTo(closed));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheSavedCharacterKeepsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        var user = pair.Player!.UserId;

        // The pooled player may have characters of other tests.
        var free = Enumerable.Range(1, 29).Except(prefs.GetPreferences(user).Characters.Keys).Take(4).ToArray();
        Assert.That(free, Has.Length.EqualTo(4));

        IReadOnlySet<ProtoId<TraitPrototype>> Stored(int slot = Slot) =>
            ((HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot]).TraitPreferences;

        async Task Run(Func<Task> operation)
        {
            Task task = default!;
            await server.WaitPost(() => task = operation());
            await PoolManager.WaitUntil(server, () => task.IsCompleted, 300);
            await task;
        }

        var organic = Character(server.ProtoMan, new[] { Uncloneable }, "Human");
        Assert.That(Character(server.ProtoMan, Saved).TraitPreferences, Is.EquivalentTo(Saved));

        // A client can't give it to a synthetic, neither one made anew nor an organic one turned synthetic.
        await Run(() => prefs.SetProfile(user, Slot, organic));
        Assert.That(Stored(), Does.Contain(Uncloneable));
        await Run(() => prefs.SetProfile(user, Slot, organic.WithBiotype(WGBiotype.Synthetic), authoritative: false));
        Assert.That(Stored(), Does.Not.Contain(Uncloneable), "An organic character turned synthetic kept it.");
        await Run(() => prefs.SetProfile(user, Slot, Character(server.ProtoMan, Saved), authoritative: false));
        Assert.That(Stored(), Does.Not.Contain(Uncloneable), "A client gave it to an IPC.");
        Assert.That(Stored(), Is.Not.Empty);

        // A saved one keeps everything: read back, and after a save that has nothing to do with traits.
        await Run(() => prefs.SetProfile(user, Slot, Character(server.ProtoMan, Saved)));
        var row = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, CancellationToken.None))!.Characters[Slot];
        Assert.That(row.TraitPreferences, Is.EquivalentTo(Saved), "The database doesn't have the character.");
        var cached = prefs.GetPreferences(user);
        await Run(() => prefs.RefreshPreferencesAsync(pair.Player!, CancellationToken.None));
        Assert.That(prefs.GetPreferences(user), Is.Not.SameAs(cached), "The character wasn't read back.");
        Assert.That(Stored(), Is.EquivalentTo(Saved), "Loading the character took traits off.");
        await Run(() => prefs.SetProfile(user, Slot, Character(server.ProtoMan, Saved).WithName("Unit Seven"), authoritative: false));
        Assert.That(Stored(), Is.EquivalentTo(Saved), "A save from outside the creator took traits off without a word.");

        // It lets the client give the trait to no other character: not one in another slot, though it matches...
        await Run(() => prefs.SetProfile(user, free[0], Character(server.ProtoMan, new ProtoId<TraitPrototype>[] { "SelfAware" })));
        await Run(() => prefs.SetProfile(user, free[0], Character(server.ProtoMan, Saved), authoritative: false));
        Assert.That(Stored(free[0]), Does.Not.Contain(Uncloneable), "Another saved character took it.");

        // ... and not a new one with other traits or of another race.
        await Run(() => prefs.SetProfile(user, free[1],
            Character(server.ProtoMan, new ProtoId<TraitPrototype>[] { Uncloneable, "SelfAware" }), authoritative: false));
        Assert.That(Stored(free[1]), Is.EquivalentTo(new ProtoId<TraitPrototype>[] { "SelfAware" }), "A new character took it.");
        await Run(() => prefs.SetProfile(user, free[2],
            Character(server.ProtoMan, Saved, "Human").WithBiotype(WGBiotype.Synthetic), authoritative: false));
        Assert.That(Stored(free[2]), Does.Not.Contain(Uncloneable), "A new character of another race took it.");

        // A copy of the keeper is a whole one, and the keeper still saves.
        await Run(() => prefs.SetProfile(user, free[3], Character(server.ProtoMan, Saved).WithName("Unit Eight"), authoritative: false));
        Assert.That(Stored(free[3]), Is.EquivalentTo(Saved));
        await Run(() => prefs.SetProfile(user, Slot, Character(server.ProtoMan, Saved).WithName("Unit Nine"), authoritative: false));
        Assert.That(Stored(), Is.EquivalentTo(Saved));

        await pair.Client.WaitPost(() =>
        {
            foreach (var slot in free)
                clientPrefs.DeleteCharacter(slot);
        });
        await pair.RunTicksSync(30);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CreatorTakesItOffAndSaysWhyOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = client.ResolveDependency<IClientPreferencesManager>();
        var states = client.ResolveDependency<IStateManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = pair.Player!.UserId;

        void Show(LobbyGui.LobbyGuiState state) => ((LobbyState) states.CurrentState).Lobby!.SwitchState(state);

        // An earlier test on this client may have left the creator open.
        await client.WaitPost(() => Show(LobbyGui.LobbyGuiState.Default));
        await pair.RunTicksSync(5);

        IReadOnlySet<ProtoId<TraitPrototype>> Stored() =>
            ((HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[Slot]).TraitPreferences;

        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, Slot, Character(server.ProtoMan, Saved)));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(20);

        WGLostTraitWindow[] Notices() => ui.WindowRoot.Children.OfType<WGLostTraitWindow>().ToArray();

        HumanoidProfileEditor editor = default!;
        await client.WaitAssertion(() =>
        {
            Assert.That(Notices(), Is.Empty, "The notice came up before the creator was opened.");

            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            editor = Descendants(((LobbyState) states.CurrentState).Lobby!).OfType<HumanoidProfileEditor>().Single();
            Assert.That(editor.Profile!.TraitPreferences, Is.EquivalentTo(Saved.Where(id => id != Uncloneable)));
            Assert.That(WGBiotypeGates.PointsOver(editor.Profile!, client.ProtoMan.Index(Physical), client.ProtoMan), Is.EqualTo(2));
            Assert.That(editor.IsDirty, Is.True);

            Assert.That(Notices(), Has.Length.EqualTo(1), "The player wasn't told.");
            var text = Notices()[0].MessageLabel.GetMessage();
            Assert.That(text, Does.Contain("can't be cloned"));
            Assert.That(text, Does.Contain("over the limit"));
            Notices()[0].Close();

            // Back to the saved character, which still has it: gone again, but said once.
            editor.ResetToDefault();
            Assert.That(editor.Profile!.TraitPreferences, Does.Not.Contain(Uncloneable));
            Assert.That(Notices(), Is.Empty, "The player was told twice.");

            // Closed without saving, the character still has it, so the next opening says so again.
            Show(LobbyGui.LobbyGuiState.Default);
            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            Assert.That(Notices(), Has.Length.EqualTo(1), "The player wasn't told again about an unsaved character.");
            Notices()[0].Close();
        });
        await server.WaitAssertion(() => Assert.That(Stored(), Is.EquivalentTo(Saved), "Opening the creator changed the saved character."));

        // Rebalanced and saved.
        await client.WaitPost(() => clientPrefs.UpdateCharacter(
            editor.Profile!.WithoutTraitPreference("StrikingCalluses", client.ProtoMan), Slot));
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() => Assert.That(Stored(),
            Is.EquivalentTo(new ProtoId<TraitPrototype>[] { "Steadfast", "SelfAware", "TemperatureTolerance" })));
        await client.WaitAssertion(() =>
        {
            Show(LobbyGui.LobbyGuiState.Default);
            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            Assert.That(Notices(), Is.Empty, "The player was told about a character that was saved without it.");
            Show(LobbyGui.LobbyGuiState.Default);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The player joins a running round with the saved character, whose body gets every trait it was saved with.</summary>
    [Test]
    public async Task SavedCharacterJoinsTheRound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var user = pair.Player!.UserId;
        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(10);
        Assert.That(ticker.UserHasJoinedGame(user), Is.False);

        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, prefs.GetPreferences(user).SelectedCharacterIndex,
            Character(server.ProtoMan, Saved)));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        await server.WaitPost(() => ticker.MakeJoinGame(pair.Player!, EntityUid.Invalid));
        await PoolManager.WaitUntil(server, () => ticker.UserHasJoinedGame(user), maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            Assert.That(pair.Player!.AttachedEntity, Is.Not.Null);
            var body = pair.Player!.AttachedEntity!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<SiliconComponent>(body), Is.True, "The player isn't in the IPC.");
                Assert.That(entMan.HasComponent<UncloneableComponent>(body), Is.True);
                Assert.That(entMan.HasComponent<WGSteadfastComponent>(body), Is.True);
                Assert.That(entMan.HasComponent<WGColdToleranceComponent>(body), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        return root.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}
