#nullable enable
using System.Linq;
using System.Text.Json;
using Content.Client._WG.CharacterPreview;
using Content.Client._WG.TitleScreen;
using Content.Client.Lobby.UI;
using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using ServerFields = Content.Server._WG.TitleScreen.WGTitleFieldSystem;

namespace Content.IntegrationTests.Tests._WG.TitleScreen;

/// <summary>The panel's values for the title screen's text fields reach the lobby, reset to the defaults and never touch a button.</summary>
[TestFixture]
public sealed class WGTitleFieldsTest
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    private static LobbyGui Lobby(IUserInterfaceManager ui)
    {
        var screen = (LobbyGui) ui.ActiveScreen!;
        // A pooled client may come back still in character setup, which hides the menu column.
        screen.SwitchState(LobbyGui.LobbyGuiState.Default);
        return screen;
    }

    private static int LineHeight(Control label)
    {
        label.ForceRunStyleUpdate();
        Assert.That(label.TryGetStyleProperty(Label.StylePropertyFont, out Font? font), Is.True);
        return font!.GetLineHeight(1f);
    }

    /// <summary>What the server is given reaches a client in the lobby, held to its ranges, and shows on each field.</summary>
    [Test]
    public async Task ValuesReachTheLobby()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var songHeight = 0;

        await client.WaitAssertion(() =>
        {
            var screen = Lobby(ui);
            songHeight = LineHeight(screen.LobbySong);
            Assert.That(screen.StartTime.FontOverride, Is.Null);
            Assert.That(((WGSoftShadow) screen.StartTime.Parent!).Strength, Is.EqualTo(WGTitleFields.CountdownShadow));
        });

        await server.WaitAssertion(() =>
        {
            var fields = server.System<ServerFields>();
            Assert.That(fields.TryPost(Json("""
                {"actor": "tester", "fields": {
                    "countdown": {"size": 24, "color": "#FFCC00", "shadow": 0.6},
                    "title": {"size": 99, "shown": false, "shadow": 0.5},
                    "namePlate": {"shadow": 2, "color": "#112233"},
                    "stationTime": {"shown": false},
                    "song": {"size": 20, "color": "#00ff00"},
                    "notice": {"size": 3}
                }}
                """), out var error), Is.True, error);

            var state = Json(fields.StateJson()).GetProperty("fields");
            Assert.That(state.EnumerateArray().Select(field => field.GetProperty("id").GetString()),
                Is.EqualTo(WGTitleFields.All.Select(field => field.Id)));
            var countdown = state[0];
            Assert.That(countdown.GetProperty("sizeMin").GetInt32(), Is.EqualTo(8));
            Assert.That(countdown.GetProperty("sizeMax").GetInt32(), Is.EqualTo(48));
            Assert.That(countdown.GetProperty("defaultSize").GetInt32(), Is.EqualTo(22));
            Assert.That(countdown.GetProperty("defaultShadow").GetSingle(), Is.EqualTo(0.8f));
            Assert.That(countdown.GetProperty("hasShadow").GetBoolean(), Is.True);
            Assert.That(countdown.GetProperty("size").GetInt32(), Is.EqualTo(24));
            Assert.That(countdown.GetProperty("color").GetString(), Is.EqualTo("#ffcc00"));
            Assert.That(countdown.GetProperty("shadow").GetSingle(), Is.EqualTo(0.6f));
            Assert.That(countdown.GetProperty("shown").GetBoolean(), Is.True);
            var title = state[1];
            Assert.That(title.GetProperty("size").GetInt32(), Is.EqualTo(48), "a size past the range is held to it");
            Assert.That(title.GetProperty("hasShadow").GetBoolean(), Is.False);
            Assert.That(title.GetProperty("defaultShadow").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(title.GetProperty("shadow").ValueKind, Is.EqualTo(JsonValueKind.Null), "a field without a shadow takes none");
            Assert.That(title.GetProperty("shown").GetBoolean(), Is.False);
            Assert.That(state[2].GetProperty("shadow").GetSingle(), Is.EqualTo(1f));
            Assert.That(state[3].GetProperty("size").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(state[3].GetProperty("color").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(state[5].GetProperty("size").GetInt32(), Is.EqualTo(8));
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var settings = client.System<WGTitleScreenSystem>().FieldSettings;
            Assert.That(settings.Get(WGTitleFields.Countdown).Size, Is.EqualTo(24));
            Assert.That(settings.Get(WGTitleFields.Title).Size, Is.EqualTo(48));

            var screen = Lobby(ui);
            var yellow = Color.FromHex("#ffcc00");
            foreach (var label in new[] { screen.StartTime, screen.MenuStartTime })
            {
                Assert.That(label.FontOverride, Is.Not.Null, $"{label.Name} takes the size");
                Assert.That(label.FontColorOverride, Is.EqualTo(yellow), $"{label.Name} takes the colour");
            }

            var shadow = (WGSoftShadow) screen.StartTime.Parent!;
            Assert.That(shadow.Strength, Is.EqualTo(0.6f));
            Assert.That(shadow.Visible, Is.True);

            Assert.That(screen.ServerName.Visible, Is.False, "the text title is hidden");
            Assert.That(screen.TitleWordmark.FallbackShown, Is.False);
            Assert.That(screen.StationTime.Visible, Is.False);
            Assert.That(screen.CharacterPreview.NamePlate!.Strength, Is.EqualTo(1f));
            Assert.That(screen.CharacterPreview.BalanceLine.FontColorOverride, Is.EqualTo(Color.FromHex("#112233")));

            Assert.That(screen.LobbySong.Visible, Is.True);
            Assert.That(LineHeight(screen.LobbySong), Is.GreaterThan(songHeight), "rich text takes the size through its own style rule");

            foreach (var button in new Control[] { screen.ReadyButton, screen.ObserveButton, screen.OptionsButton, screen.LeaveButton })
            {
                Assert.That(button.Visible, Is.True, $"{button.Name} stays");
            }
        });

        await server.WaitPost(() => server.System<ServerFields>().Apply(new WGTitleFieldSettings()));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>Resetting one field leaves the others, and resetting all brings every field back to how the skin has it.</summary>
    [Test]
    public async Task ResetRestoresDefaults()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var songHeight = 0;

        await client.WaitAssertion(() => songHeight = LineHeight(Lobby(ui).LobbySong));
        await server.WaitAssertion(() =>
        {
            var fields = server.System<ServerFields>();
            Assert.That(fields.TryPost(Json("""
                {"fields": {
                    "countdown": {"size": 30, "color": "#ff0000", "shadow": 0.1, "shown": false},
                    "song": {"size": 20, "color": "#00ff00", "shown": false}
                }}
                """), out var error), Is.True, error);
            Assert.That(fields.TryPost(Json("""{"reset": ["countdown"]}"""), out error), Is.True, error);
            Assert.That(fields.Settings.Fields.Keys, Is.EquivalentTo(new[] { WGTitleFields.Song }));
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var screen = Lobby(ui);
            Assert.That(screen.StartTime.FontOverride, Is.Null);
            Assert.That(screen.StartTime.FontColorOverride, Is.Null);
            Assert.That(screen.StartTime.Parent!.Visible, Is.True);
            Assert.That(((WGSoftShadow) screen.StartTime.Parent!).Strength, Is.EqualTo(WGTitleFields.CountdownShadow));
            Assert.That(screen.LobbySong.Visible, Is.False, "the song was not reset");
        });

        await server.WaitAssertion(() =>
        {
            var fields = server.System<ServerFields>();
            // A property sent as null goes back to its default by itself.
            Assert.That(fields.TryPost(Json("""{"fields": {"song": {"shown": null}}}"""), out var error), Is.True, error);
            Assert.That(fields.Settings.Get(WGTitleFields.Song).Shown, Is.True);
            Assert.That(fields.Settings.Get(WGTitleFields.Song).Size, Is.EqualTo(20));
            Assert.That(fields.TryPost(Json("""{"reset": true}"""), out error), Is.True, error);
            Assert.That(fields.Settings.Fields, Is.Empty);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(client.System<WGTitleScreenSystem>().FieldSettings.Fields, Is.Empty);
            var screen = Lobby(ui);
            Assert.That(screen.LobbySong.Visible, Is.True);
            Assert.That(screen.LobbySong.Stylesheet, Is.Null);
            Assert.That(LineHeight(screen.LobbySong), Is.EqualTo(songHeight));
            Assert.That(screen.StationTime.Visible, Is.True);
            Assert.That(screen.StationTime.FontOverride, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A body that names something other than a field, such as a button, is refused whole and changes nothing.</summary>
    [Test]
    public async Task UnknownFieldIsRejected()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await server.WaitAssertion(() =>
        {
            var fields = server.System<ServerFields>();
            Assert.That(fields.TryPost(Json("""{"fields": {"countdown": {"size": 20}}}"""), out var error), Is.True, error);

            foreach (var body in new[]
                     {
                         """{"fields": {"countdown": {"size": 30}, "ReadyButton": {"shown": false}}}""",
                         """{"fields": {"LeaveButton": {"shown": false}}}""",
                         """{"reset": ["countdown", "OptionsButton"]}""",
                         """{"fields": {"countdown": {"color": "red"}}}""",
                         """{"fields": {"countdown": {"size": "big"}}}""",
                         """{"fields": {"countdown": {"size": 30}}, "reset": true}""",
                         """{"actor": "tester"}""",
                         """[]""",
                     })
            {
                Assert.That(fields.TryPost(Json(body), out error), Is.False, body);
                Assert.That(error, Is.Not.Empty, body);
                Assert.That(fields.Settings.Fields.Keys, Is.EquivalentTo(new[] { WGTitleFields.Countdown }), body);
                Assert.That(fields.Settings.Get(WGTitleFields.Countdown).Size, Is.EqualTo(20), body);
                Assert.That(fields.Settings.Get(WGTitleFields.Countdown).Color, Is.Null, body);
            }

            Assert.That(fields.TryPost(Json("""{"fields": {"ObserveButton": {"shown": false}}}"""), out error), Is.False);
            Assert.That(error, Does.Contain("ObserveButton"));

            // Values that never came through a body are held to the fields too.
            var direct = new WGTitleFieldSettings();
            direct.Fields["ReadyButton"] = new WGTitleFieldStyle { Shown = false };
            fields.Apply(direct);
            Assert.That(fields.Settings.Fields, Is.Empty);
        });
        await pair.RunTicksSync(10);

        // A client told to hide a button, by whatever means, has nothing that would do it.
        await client.WaitAssertion(() =>
        {
            var forged = new WGTitleFieldSettings();
            foreach (var name in new[] { "ReadyButton", "ObserveButton", "OptionsButton", "LeaveButton" })
            {
                forged.Fields[name] = new WGTitleFieldStyle { Shown = false, Size = 8, Color = "#000000" };
            }

            client.System<WGTitleScreenSystem>().SetFieldSettings(forged);
            var screen = Lobby(ui);
            foreach (var button in new Button[] { screen.ReadyButton, screen.ObserveButton, screen.OptionsButton, screen.LeaveButton })
            {
                Assert.That(button.Visible, Is.True, $"{button.Name} stays");
                Assert.That(button.Label.FontOverride, Is.Null, $"{button.Name} keeps its size");
                Assert.That(button.Label.FontColorOverride, Is.Null, $"{button.Name} keeps its colour");
            }

            client.System<WGTitleScreenSystem>().SetFieldSettings(new WGTitleFieldSettings());
        });

        await pair.CleanReturnAsync();
    }
}
