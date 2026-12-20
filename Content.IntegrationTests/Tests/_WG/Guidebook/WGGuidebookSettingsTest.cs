#nullable enable
using System.Linq;
using Content.Client._WG.Guidebook.Settings;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.Shared._WG.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>The guidebook settings: their defaults, list parsing, the start page choice and the start-here checklist.</summary>
[TestFixture]
public sealed class WGGuidebookSettingsTest
{
    [Test]
    public void ListsRoundTrip()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideSettings.ParseList(null), Is.Empty);
            Assert.That(WGGuideSettings.ParseList(" , ,"), Is.Empty);
            Assert.That(WGGuideSettings.ParseList(" Controls ,Survival,,Controls"), Is.EqualTo(new[] { "Controls", "Survival" }));

            var ids = new[] { "Controls", "CharacterCreation", "WGContracts" };
            Assert.That(WGGuideSettings.ParseList(WGGuideSettings.FormatList(ids)), Is.EqualTo(ids));
            Assert.That(WGGuideSettings.FormatList(new[] { "A", " A ", "", "B" }), Is.EqualTo("A,B"));
        });
    }

    [Test]
    public void HiddenSectionsIgnoreUnknownIds()
    {
        var hidden = WGGuideSettings.ParseHidden("Science,NoSuchSection, Medical", new[] { "Science", "Medical", "Service" });
        Assert.That(hidden, Is.EquivalentTo(new[] { "Science", "Medical" }));
    }

    [Test]
    public void TextScaleIsClamped()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideSettings.ClampTextScale(0.1f), Is.EqualTo(WGGuidebookSettingsCVars.MinTextScale));
            Assert.That(WGGuideSettings.ClampTextScale(9f), Is.EqualTo(WGGuidebookSettingsCVars.MaxTextScale));
            Assert.That(WGGuideSettings.ClampTextScale(float.NaN), Is.EqualTo(1f));
            Assert.That(WGGuideSettings.TextSize(1f), Is.EqualTo(WGGuideSettings.BaseTextSize));
        });
    }

    [Test]
    public void StartPageChoice()
    {
        bool Listed(string id) => id is "Controls" or "Survival" or "NewPlayer";

        Assert.Multiple(() =>
        {
            Assert.That(WGGuideSettings.ChooseStart(WGGuidebookSettingsCVars.StartHome, "Controls", "Survival", Listed, "NewPlayer"),
                Is.Null, "home always opens the home page");
            Assert.That(WGGuideSettings.ChooseStart(WGGuidebookSettingsCVars.StartLast, null, "Survival", Listed, "NewPlayer"),
                Is.EqualTo("Survival"), "last opens the saved page");
            Assert.That(WGGuideSettings.ChooseStart(WGGuidebookSettingsCVars.StartLast, null, "Gone", Listed, "NewPlayer"),
                Is.Null, "last falls back to home when the page is gone");
            Assert.That(WGGuideSettings.ChooseStart(WGGuidebookSettingsCVars.StartLast, null, "", Listed, "NewPlayer"),
                Is.Null, "last falls back to home when nothing was saved");
            Assert.That(WGGuideSettings.ChooseStart(WGGuidebookSettingsCVars.StartDefault, "Controls", "Survival", Listed, "NewPlayer"),
                Is.EqualTo("Controls"), "default reopens this session's page");
            Assert.That(WGGuideSettings.ChooseStart(WGGuidebookSettingsCVars.StartDefault, null, "Survival", Listed, "NewPlayer"),
                Is.EqualTo("NewPlayer"), "default falls back to the server's default guide");
            Assert.That(WGGuideSettings.ChooseStart("nonsense", "Controls", "Survival", Listed, "NewPlayer"),
                Is.Null, "an unknown value opens the home page");
        });
    }

    [Test]
    public void DefaultsAreValid()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuidebookSettingsCVars.HoverPreviews.DefaultValue, Is.True);
            Assert.That(WGGuideSettings.ClampTextScale(WGGuidebookSettingsCVars.TextScale.DefaultValue), Is.EqualTo(1f));
            Assert.That(WGGuideSettings.StartPages, Does.Contain(WGGuidebookSettingsCVars.StartPage.DefaultValue));
            Assert.That(WGGuidebookSettingsCVars.StartPage.DefaultValue, Is.EqualTo(WGGuidebookSettingsCVars.StartHome));
            Assert.That(WGGuidebookSettingsCVars.LastPage.DefaultValue, Is.Empty);
            Assert.That(WGGuidebookSettingsCVars.TreeDepth.DefaultValue, Is.Zero, "the contents should open with every section collapsed.");
            Assert.That(WGGuidebookSettingsCVars.WindowWidth.DefaultValue, Is.Zero);
            Assert.That(WGGuidebookSettingsCVars.WindowHeight.DefaultValue, Is.Zero);
            Assert.That(WGGuidebookSettingsCVars.AutoOpenNewPlayers.DefaultValue, Is.True);
            Assert.That(WGGuideSettings.ParseList(WGGuidebookSettingsCVars.HiddenSections.DefaultValue), Is.Empty);
            Assert.That(WGGuideSettings.ParseList(WGGuidebookSettingsCVars.Recent.DefaultValue), Is.Empty);
            Assert.That(WGGuideSettings.ParseList(WGGuidebookSettingsCVars.ChecklistRead.DefaultValue), Is.Empty);
            Assert.That(WGGuidebookSettingsCVars.ChecklistDismissed.DefaultValue, Is.False);
        });
    }

    [Test]
    public async Task ChecklistAndSectionsAreReal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var config = client.ResolveDependency<IConfigurationManager>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var lore = client.System<WGLoreBookSystem>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                // Registered on the client, so the settings save and load.
                Assert.That(config.IsCVarRegistered(WGGuidebookSettingsCVars.TextScale.Name));

                Assert.That(prototypes.TryIndex(WGGuidebookWindow.StartHereChecklist, out var checklist),
                    $"the {WGGuidebookWindow.StartHereChecklist} checklist is missing.");
                Assert.That(checklist!.Entries, Is.Not.Empty);
                Assert.That(checklist.Entries.Distinct().Count(), Is.EqualTo(checklist.Entries.Count), "a page is listed twice.");
                foreach (var id in checklist.Entries)
                {
                    Assert.That(prototypes.HasIndex(id), $"checklist page {id} doesn't exist.");
                    Assert.That(lore.IsLore(id), Is.False, $"checklist page {id} is lore, which opens in the lore book.");
                }

                var sections = WGGuideSettings.StockSections(prototypes, lore,
                    client.ResolveDependency<IUserInterfaceManager>());
                Assert.That(sections, Is.Not.Empty);
                Assert.That(sections.Any(id => lore.IsLore(id)), Is.False, "a lore page is listed as a section.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
