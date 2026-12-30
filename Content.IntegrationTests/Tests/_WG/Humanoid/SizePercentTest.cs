#nullable enable
using Content.IntegrationTests.Tests._WG.EngineCompat;
using System.Reflection;
using Content.Client._Mono.Company;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CharacterStudio;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared.Humanoid.Markings;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Humanoid;

/// <summary>The typed height and width percentages follow their sliders and set them, clamped to range.</summary>
[TestFixture]
public sealed class SizePercentTest
{
    [Test]
    public async Task PercentFollowsAndSetsSliderTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var editor = new HumanoidProfileEditor(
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

            var slider = editor.FindControl<Slider>("HeightSlider");
            var percent = editor.FindControl<LineEdit>("HeightPercent");

            slider.Value = 1.1f;
            Assert.That(percent.Text, Is.EqualTo("110"), "the box follows the slider");

            Enter(percent, "95%");
            Assert.That(slider.Value, Is.EqualTo(0.95f).Within(0.001f), "typing sets the slider");

            Enter(percent, "500");
            Assert.That(slider.Value, Is.EqualTo(slider.MaxValue).Within(0.001f), "out of range clamps");
            Assert.That(percent.Text, Is.EqualTo(MathF.Round(slider.MaxValue * 100).ToString()));

            Enter(percent, "95.5");
            Assert.That(slider.Value, Is.EqualTo(0.96f).Within(0.001f), "a fraction rounds to a whole percent");
            Assert.That(percent.Text, Is.EqualTo("96"), "so the box shows what was stored");

            Enter(percent, "NaN");
            Assert.That(float.IsFinite(slider.Value), Is.True, "NaN is refused");
            Assert.That(percent.Text, Is.EqualTo("96"));

            Enter(percent, "500");
            Enter(percent, "tall");
            Assert.That(percent.Text, Is.EqualTo(MathF.Round(slider.MaxValue * 100).ToString()), "junk is put back");

            var width = editor.FindControl<Slider>("WidthSlider");
            var widthPercent = editor.FindControl<LineEdit>("WidthPercent");
            Assert.That(slider.MaxValue, Is.EqualTo(2f));
            Assert.That(width.MinValue, Is.EqualTo(1.6f));
            Enter(widthPercent, "200");
            Assert.That(width.Value, Is.EqualTo(2f));
            Enter(percent, "150");
            Assert.That(widthPercent.Text, Is.EqualTo("180"));
            Enter(widthPercent, "80");
            Assert.That(widthPercent.Text, Is.EqualTo("120"));
            Enter(percent, "80");
            Assert.That(widthPercent.Text, Is.EqualTo("96"));
            Enter(widthPercent, "200");
            Assert.That(width.Value, Is.EqualTo(0.96f).Within(0.001f));

            var bodies = client.System<BodyRigSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var large = profile.WithCharacterAppearance(profile.Appearance.WithHeight(2f).WithWidth(1.9f));
            var body = bodies.Template("Human", profile.Sex)!;
            StudioBody.Resize(body, 64);
            var hash = Content.Server._WG.BodyRig.BodyRigSystem.Hash(body);
            client.ResolveDependency<IUserInterfaceManager>().RootControl.AddChild(editor);
            editor.SetProfile(large.WithBodyRig(hash), null);
            bodies.Remember(hash, body);
            Assert.That(slider.MaxValue, Is.EqualTo(2f));
            Assert.That(width.MaxValue, Is.EqualTo(2f));
            Assert.That(editor.Profile!.Appearance.Width, Is.EqualTo(1.9f));
            Assert.That(editor.Profile.Appearance.Height, Is.EqualTo(2f));
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(editor.PreviewDummy).Scale.Y, Is.EqualTo(2f));

            var full = body.Clone();
            Array.Fill(full.Parts[0].Pixels, (byte) 255);
            var fullHash = Content.Server._WG.BodyRig.BodyRigSystem.Hash(full);
            editor.SetProfile(large.WithBodyRig(fullHash), null);
            bodies.Remember(fullHash, full);
            // Art that fills the canvas still reaches the 120% every body had before larger sizes.
            Assert.That(slider.MaxValue, Is.EqualTo(1.2f));
            Assert.That(width.MaxValue, Is.EqualTo(1.2f));
            Assert.That(editor.Profile!.Appearance.Width, Is.EqualTo(1.2f));
            Assert.That(editor.Profile.Appearance.Height, Is.EqualTo(1.2f));
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(editor.PreviewDummy).Scale.Y, Is.EqualTo(1.2f));

            editor.SetProfile(large, null);
            Assert.That(percent.Text, Is.EqualTo("200"));
            Assert.That(widthPercent.Text, Is.EqualTo("190"));
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(editor.PreviewDummy).Scale.X, Is.EqualTo(1.9f));
            Enter(percent, "100");
            Assert.That(editor.Profile!.Appearance.Width, Is.EqualTo(1.2f));

            editor.Teardown();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Types text and raises the entered event the way pressing Enter does.</summary>
    private static void Enter(LineEdit edit, string text)
    {
        edit.Text = text;
        var entered = (Action<LineEdit.LineEditEventArgs>?) typeof(LineEdit)
            .GetField(nameof(LineEdit.OnTextEntered), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(edit);
        entered!.Invoke(new LineEdit.LineEditEventArgs(edit, text));
    }
}
