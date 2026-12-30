using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.RoundSetup;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class RoundSetupUiTest
{
    /// <summary>The words that stay lower case inside a label ("Player-facing text" in Wolfgate Guidelines.md).</summary>
    private static readonly HashSet<string> MinorWords = new()
    {
        "a", "an", "the", "and", "or", "nor", "but", "of", "to", "in", "on", "at", "as", "by", "for", "from", "into",
        "onto", "per", "via", "with",
    };

    /// <summary>Labels that need a second player, a launched crew, a faction, a company or a saved scenario to show.</summary>
    private static readonly string[] ConditionalLabels =
    {
        "accept", "accept-invite", "assign-ship", "assign-ship-approve", "assign-ship-cancel", "assign-ship-confirm",
        "assign-ship-decline", "assign-ship-heading", "assign-ship-request", "assign-ship-request-confirm",
        "back-create", "back-lobbies", "back-saved", "cancel-join", "change-setup", "company-crew-heading",
        "company-crew-none", "decline", "delete-confirm", "delete-setup", "finish-ready", "flow-my-lobby", "formed-create",
        "invite-none", "job-unselected", "join", "join-code", "join-round", "join-warning-confirm", "kick", "load-setup",
        "message-host", "messages", "payment-approve", "payment-launch", "posting", "posting-send", "ready", "recruiting",
        "recruiting-toggle", "reject", "request-join", "requests", "role-remove", "role-save", "rotate-code",
        "saved-setups", "scenario-crash", "scenario-faction", "scenario-formed", "scenario-normal", "scenario-ship",
        "share-code", "ship-class-all", "ship-start-central", "ship-start-faction", "ship-start-random", "transfer",
    };

    /// <summary>Every button, checkbox and heading a new ship crew's leader sees, page by page, is in Title Case.</summary>
    [Test]
    public async Task SetupPagesUseTitleCase()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        await Request(pair, new WGRoundSetupRequest(WGRoundSetupAction.Refresh));
        WGRoundSetupWindow window = null!;
        await pair.Client.WaitPost(() =>
        {
            window = new WGRoundSetupWindow();
            window.FitTo(new Vector2(1280, 800));
            window.OpenCentered();
        });
        await CheckPage(pair, window, "flow-create");
        await pair.Client.WaitPost(() => window.OpenCreate());
        await CheckPage(pair, window, "choose-scenario");

        var state = await Request(pair, new WGRoundSetupRequest(WGRoundSetupAction.Create)
        {
            Scenario = WGRoundScenario.Ship, Title = "Mercy",
        });
        var id = state.OwnLobby!.Value;
        await pair.Client.WaitPost(() => window.ShowLobby(id));
        await CheckPage(pair, window, "personal-job");
        foreach (var (section, heading) in new[] { ("ship", "ship"), ("crew-section", "roles"), ("admission", "invite-players") })
        {
            Button button = null!;
            await pair.Client.WaitPost(() => button = Buttons(Named<Control>(window, "RoundSetupSections"), section).Single());
            await Click(pair, button);
            await CheckPage(pair, window, heading);
            if (section != "crew-section")
                continue;
            await pair.Client.WaitPost(() => button = Buttons(window, "role-new").Single());
            await Click(pair, button);
            await CheckPage(pair, window, "role-name");
            await pair.Client.WaitPost(() => button = Buttons(window, "role-cancel").Single());
            await Click(pair, button);
        }

        await pair.Client.WaitPost(() => window.Close());
        await Request(pair, new WGRoundSetupRequest(WGRoundSetupAction.Leave) { LobbyId = id });
        await pair.CleanReturnAsync();
    }

    /// <summary>The window's labels that the page check can't bring up are in Title Case too.</summary>
    [Test]
    public async Task ConditionalSetupLabelsUseTitleCase()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var loc = pair.Client.ResolveDependency<ILocalizationManager>();
        await pair.Client.WaitAssertion(() =>
        {
            var keys = ConditionalLabels
                .Concat(Enum.GetValues<WGLobbyAccess>().Select(access => "access-" + access.ToString().ToLowerInvariant()))
                .Concat(Enum.GetValues<WGCrewRoster>().Select(roster => "roster-" + roster.ToString().ToLowerInvariant()))
                .Concat(WGFactionCrewPolicy.All.Select(faction => "faction-" + faction.ToString().ToLowerInvariant()))
                .Select(key => "wg-round-setup-" + key)
                .Append("wg-ship-preview-reset-view")
                .ToArray();
            Assert.Multiple(() =>
            {
                foreach (var key in keys)
                {
                    Assert.That(loc.TryGetString(key, out var text), Is.True, $"{key} has no string.");
                    Assert.That(IsTitleCase(text ?? string.Empty), Is.True, $"{key}: \"{text}\"");
                }

                var ask = loc.GetString("wg-company-quick-request-crew", ("crew", "Mercy"), ("rank", "Captain"));
                Assert.That(IsTitleCase(ask), Is.True, ask);
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Checks that the page with this label is showing, then the case of every label on it.</summary>
    private static async Task CheckPage(TestPair pair, WGRoundSetupWindow window, string expected)
    {
        await pair.RunTicksSync(2);
        await pair.Client.WaitAssertion(() =>
        {
            var labels = SetupLabels(window).ToArray();
            Assert.That(labels, Does.Contain(Loc.GetString("wg-round-setup-" + expected)), "The page under test is not showing.");
            Assert.That(labels.Where(label => !IsTitleCase(label)), Is.Empty);
        });
    }

    /// <summary>The visible button and checkbox captions and section headings under a control.</summary>
    private static IEnumerable<string> SetupLabels(Control root)
    {
        foreach (var control in Descendants(root).Where(control => control.VisibleInTree))
        {
            var text = control switch
            {
                Button button => button.Text,
                CheckBox box => box.Text,
                RichTextLabel label when label.HasStyleClass("WGRoundSetupHeading") => label.GetFormattedMessage()?.ToString(),
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(text))
                yield return text;
        }
    }

    private static bool IsTitleCase(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i].Trim('(', ')', ',', ':', '?');
            if (word.Length == 0 || !char.IsLetter(word[0]))
                continue;
            if (i > 0 && i < words.Length - 1 && MinorWords.Contains(word.ToLowerInvariant()))
            {
                if (char.IsUpper(word[0]))
                    return false;
            }
            else if (word.Split('-').Any(part => part.Length > 0 && char.IsLower(part[0])))
                return false;
        }

        return true;
    }
}
