using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Mono.Company;
using Content.Client._WG.BodyRig;
using Content.Client._WG.Humanoid;
using Content.Client._WG.ShipAccess;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Humanoid;

/// <summary>Layout of the character creator's Markings tab and applied markings.</summary>
[TestFixture]
[TestOf(typeof(WolfgateMarkingPicker))]
public sealed class WolfgateMarkingPickerLayoutTest
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

    private static HumanoidProfileEditor CreateEditor(TestPair pair)
    {
        var client = pair.Client;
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

    /// <summary>The custom body's note wraps before the preview, including after a resize.</summary>
    [Test]
    public async Task CustomBodyMarkingsFitBesidePreview()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var editor = CreateEditor(pair);
            var bodies = client.System<BodyRigSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var body = bodies.Template("Human", profile.Sex)!;
            var hash = Content.Server._WG.BodyRig.BodyRigSystem.Hash(body);
            bodies.Remember(hash, body);
            editor.SetProfile(profile.WithBodyRig(hash), null);
            var tab = editor.FindControl<BoxContainer>("MarkingsTab");
            editor.FindControl<TabContainer>("TabContainer").CurrentTab = tab.GetPositionInParent();
            var note = editor.FindControl<RichTextLabel>("BodyRigMarkingsNote");
            var preview = editor.GetChild(1);
            Assert.That(note.Visible, Is.True);

            foreach (var width in new[] { 1700f, 1200f, 1500f })
            {
                var size = new Vector2(width, 900);
                editor.Measure(size);
                editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                Assert.That(preview.Position.X + preview.Width, Is.LessThanOrEqualTo(width),
                    $"Preview overflows the editor at width {width}.");
                Assert.That(tab.GlobalPosition.X + tab.Width, Is.LessThanOrEqualTo(preview.GlobalPosition.X));
                Assert.That(note.DesiredSize.X, Is.LessThanOrEqualTo(note.Width + 1));
            }

            editor.Teardown();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The hint on the Custom Markings card wraps beside the preview, including after a resize.</summary>
    [Test]
    public async Task CustomMarkingsHintWrapsBesidePreview()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var enabled = client.CfgMan.GetCVar(CustomMarkingCVars.Enabled);
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(CustomMarkingCVars.Enabled, true));
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var editor = CreateEditor(pair);
            var host = new LayoutContainer();
            host.AddChild(editor);
            ui.RootControl.AddChild(host);
            try
            {
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), null);
                var tab = editor.FindControl<BoxContainer>("MarkingsTab");
                editor.FindControl<TabContainer>("TabContainer").CurrentTab = tab.GetPositionInParent();
                var text = client.ResolveDependency<ILocalizationManager>().GetString("wg-custom-marking-creator-hint");
                var hint = Descend(tab).OfType<Label>().Single(label => label.Text == text);
                var preview = editor.GetChild(1);
                hint.Measure(Vector2Helpers.Infinity);
                var oneLine = hint.DesiredSize.X;

                foreach (var width in new[] { 1280f, 1000f, 1700f, 900f })
                {
                    var size = new Vector2(width, 800);
                    editor.Measure(size);
                    editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                    Assert.That(preview.Position.X + preview.Width, Is.LessThanOrEqualTo(width),
                        $"The preview runs off the window at width {width}.");
                    Assert.That(hint.GlobalPosition.X + hint.Width, Is.LessThanOrEqualTo(preview.GlobalPosition.X),
                        $"The hint runs under the preview at width {width}.");
                    if (hint is WGWrappedLabel wrapped)
                        ShipAccessTest.AssertShownInFull(wrapped, ui, $"width {width}");
                    else
                        Assert.That(oneLine, Is.LessThanOrEqualTo(hint.Width + 1), $"The hint runs past its card at width {width}.");
                }

                Assert.That((hint as WGWrappedLabel)?.Lines, Has.Count.GreaterThan(1), "The narrowest editor needs more than one line.");
            }
            finally
            {
                host.Orphan();
            }
        });

        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(CustomMarkingCVars.Enabled, enabled));
        await pair.CleanReturnAsync();
    }
    /// <summary>Applied markings keep their full row height after hiding and showing the card.</summary>
    [Test]
    public async Task AppliedCardLayoutTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var markings = client.ResolveDependency<MarkingManager>();
        WolfgateMarkingPicker picker = default!;
        LayoutContainer host = default!;
        var chest = new List<MarkingPrototype>();

        await client.WaitPost(() =>
        {
            var editor = CreateEditor(pair);
            editor.SetSize = new Vector2(1366, 768);
            host = new LayoutContainer { SetSize = new Vector2(1920, 1080) };
            host.AddChild(editor);
            ui.RootControl.AddChild(host);

            // Nothing applied, so the card starts hidden.
            editor.SetProfile(HumanoidCharacterProfile.RandomWithSpecies("Human").WithCharacterAppearance(
                HumanoidCharacterAppearance.DefaultWithSpecies("Human").WithMarkings(new List<Marking>())), null);
            picker = editor.FindControl<WolfgateMarkingPicker>("Markings");
            var tabs = editor.FindControl<TabContainer>("TabContainer");
            tabs.CurrentTab = editor.FindControl<BoxContainer>("MarkingsTab").GetPositionInParent();

            var buttons = (Dictionary<HumanoidVisualLayers, Button>) typeof(WolfgateMarkingPicker).GetField("_partButtons", Flags)!.GetValue(picker)!;
            var pressed = (System.Delegate) typeof(BaseButton).GetField(nameof(BaseButton.OnPressed), Flags)!.GetValue(buttons[HumanoidVisualLayers.Chest])!;
            pressed.DynamicInvoke(new object[] { null });

            chest.AddRange(Descend(picker).OfType<WolfgateMarkingTile>()
                .Select(t => markings.Markings[t.MarkingId!])
                .Where(m => m.MarkingCategory == MarkingCategories.Chest && !m.ForcedColoring && m.Sprites.Count == 1)
                .Take(2));
        });
        await pair.RunTicksSync(3);
        Assert.That(chest, Has.Count.EqualTo(2), "Need two single-sprite chest markings.");

        var card = (Control) typeof(WolfgateMarkingPicker).GetField("_appliedCard", Flags)!.GetValue(picker)!;
        await client.WaitAssertion(() => Assert.That(card.Visible, Is.False, "The card should start hidden."));

        // On, off (the card hides), then another on (the card shows again at the size it had before).
        var sequence = new[] { chest[0], chest[0], chest[1] };
        for (var i = 0; i < sequence.Length; i++)
        {
            var marking = sequence[i];
            await client.WaitPost(() => picker.Toggle(marking));
            await pair.RunTicksSync(3);
            if (i == 1)
                await client.WaitAssertion(() => Assert.That(card.Visible, Is.False, "The card should hide once nothing is applied."));
        }

        await client.WaitAssertion(() =>
        {
            Assert.That(card.Visible, Is.True);
            foreach (var control in Descend(card).Where(c => c.VisibleInTree && c is not ContainerButton))
            {
                Assert.That(control.Size.Y, Is.GreaterThanOrEqualTo(control.DesiredSize.Y - control.Margin.SumVertical - 2f),
                    $"{control.GetType().Name} was laid out {control.Size.Y} tall instead of {control.DesiredSize.Y}.");
            }
        });

        await client.WaitPost(() => host.Orphan());
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descend(Control control)
    {
        yield return control;
        foreach (var child in control.Children)
        {
            foreach (var descendant in Descend(child))
                yield return descendant;
        }
    }
}
