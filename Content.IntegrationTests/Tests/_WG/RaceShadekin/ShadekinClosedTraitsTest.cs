#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Traits.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Controls;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Traits;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using NUnit.Framework;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>
/// Dark Healing is retired and the light sensitivity traits are closed to Shadekin. Characters saved with them stay as
/// they are until their player opens them in the character creator, which says what came off.
/// </summary>
[TestFixture]
[TestOf(typeof(WGClosedTraits))]
public sealed class ShadekinClosedTraitsTest
{
    private const int Slot = 0;

    /// <summary>The first two come off, which leaves 8 points of traits where 6 are allowed.</summary>
    private static readonly ProtoId<TraitPrototype>[] Saved =
        { "ExtremeLightSensitivity", "ShadekinRegeneration", "Steadfast", "SelfAware", "StrikingCalluses", "TemperatureTolerance" };

    private static HumanoidCharacterProfile Character(IPrototypeManager prototypes, IEnumerable<ProtoId<TraitPrototype>> traits,
        string species = "Shadekin")
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);
        foreach (var trait in traits)
            profile = profile.WithTraitPreference(trait, prototypes);
        return profile;
    }

    [Test]
    public async Task OnlyTheSavedCharacterKeepsThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            var keeper = Character(prototypes, Saved);
            Assert.That(keeper.TraitPreferences, Is.EquivalentTo(Saved));
            Assert.That(keeper.GetValidTraits(keeper.TraitPreferences, prototypes), Is.EquivalentTo(Saved), "validation took traits off");

            var slots = new Dictionary<int, ICharacterProfile>
            {
                [0] = keeper,
                [1] = Character(prototypes, new ProtoId<TraitPrototype>[] { "SelfAware" }),
            };
            HumanoidCharacterProfile Send(HumanoidCharacterProfile sent, int slot) => WGClosedTraits.WithoutNew(sent, slot, slots, prototypes);

            var kept = Saved.Skip(2).ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(Send(keeper.WithName("Dusk"), 0).TraitPreferences, Is.EquivalentTo(Saved), "the saved character lost traits");
                Assert.That(Send(keeper, 2).TraitPreferences, Is.EquivalentTo(Saved), "a copy lost traits");
                Assert.That(Send(keeper, 1).TraitPreferences, Is.EquivalentTo(kept), "another character took them");
                Assert.That(Send(Character(prototypes, Saved.Take(3)), 2).TraitPreferences,
                    Is.EquivalentTo(new ProtoId<TraitPrototype>[] { "Steadfast" }), "a new character took them");

                var human = Character(prototypes, new ProtoId<TraitPrototype>[] { "ExtremeLightSensitivity" }, "Human");
                Assert.That(Send(human, 2).TraitPreferences, Is.EquivalentTo(human.TraitPreferences), "closed to other races too");

                // Someone who changed race with Dark Healing on: retired is for everyone.
                var changed = Character(prototypes, new ProtoId<TraitPrototype>[] { "ShadekinRegeneration" }, "Human");
                Assert.That(Send(changed, 2).TraitPreferences, Is.Empty, "a new human took a retired trait");
                slots[3] = changed;
                Assert.That(Send(changed, 3).TraitPreferences, Is.EquivalentTo(changed.TraitPreferences), "the saved human lost it");
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CreatorTakesThemOffAndSaysWhy()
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
        IReadOnlySet<ProtoId<TraitPrototype>> Stored() =>
            ((HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[Slot]).TraitPreferences;
        WGClosedTraitWindow[] Notices() => ui.WindowRoot.Children.OfType<WGClosedTraitWindow>().ToArray();

        // An earlier test on this client may have left the creator open.
        await client.WaitPost(() => Show(LobbyGui.LobbyGuiState.Default));
        await pair.RunTicksSync(5);

        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, Slot, Character(server.ProtoMan, Saved)));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(20);

        HumanoidProfileEditor editor = default!;
        await client.WaitAssertion(() =>
        {
            Assert.That(Notices(), Is.Empty, "The notice came up before the creator was opened.");
            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            var lobby = Descendants(((LobbyState) states.CurrentState).Lobby!).ToList();
            editor = lobby.OfType<HumanoidProfileEditor>().Single();
            Assert.That(editor.Profile!.TraitPreferences, Is.EquivalentTo(Saved.Skip(2)));
            Assert.That(Descendants(editor).OfType<TraitEntry>().Any(entry => entry.Trait.ID == "ShadekinRegeneration"), Is.False,
                "Dark Healing is still on the list.");

            Assert.That(Notices(), Has.Length.EqualTo(1), "The player wasn't told.");
            var text = Notices()[0].MessageLabel.GetMessage();
            Assert.That(text, Does.Contain("heals in the dark"));
            Assert.That(text, Does.Contain("2 points over the limit"));
            Notices()[0].Close();

            // Closed without saving, the character still has them, so the next opening says so again.
            Show(LobbyGui.LobbyGuiState.Default);
            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            Assert.That(Notices(), Has.Length.EqualTo(1), "The player wasn't told again about an unsaved character.");
            Notices()[0].Close();

            // Another notice of the kind is up: this one waits for it instead of covering it.
            Show(LobbyGui.LobbyGuiState.Default);
            var other = new FancyWindow { Name = WGClosedTraitWindow.NoticeName };
            other.OpenCentered();
            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            Assert.That(Notices(), Is.Empty, "Two notices at a time.");
            other.Close();
            Assert.That(Notices(), Has.Length.EqualTo(1), "The second notice never came.");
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
            Assert.That(Notices(), Is.Empty, "The player was told about a character that was saved without them.");
            Show(LobbyGui.LobbyGuiState.Default);
        });
        // A human who still has the retired one: it comes off too, though it was never closed to humans.
        var human = Character(server.ProtoMan, new ProtoId<TraitPrototype>[] { "ShadekinRegeneration", "SelfAware" }, "Human");
        await server.WaitPost(() => save = prefs.SetProfile(user, Slot, human));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(20);
        await client.WaitAssertion(() =>
        {
            Show(LobbyGui.LobbyGuiState.CharacterSetup);
            Assert.That(editor.Profile!.TraitPreferences, Is.EquivalentTo(new ProtoId<TraitPrototype>[] { "SelfAware" }));
            Assert.That(Notices(), Has.Length.EqualTo(1), "The human wasn't told.");
            Notices()[0].Close();
            Show(LobbyGui.LobbyGuiState.Default);
        });
        await server.WaitAssertion(() => Assert.That(Stored(), Is.EquivalentTo(human.TraitPreferences), "Opening the creator changed the saved human."));

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        return root.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}
