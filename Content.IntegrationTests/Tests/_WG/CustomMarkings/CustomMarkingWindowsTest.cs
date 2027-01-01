using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.IntegrationTests.Tests._WG.CharacterStudio;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>The library and the studio open, lay out and fill in from the server without errors.</summary>
[TestFixture]
[TestOf(typeof(CustomMarkingLibraryWindow))]
[TestOf(typeof(CharacterStudioWindow))]
public sealed class CustomMarkingWindowsTest
{
    [Test]
    public async Task WindowsOpenTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var system = client.System<CustomMarkingSystem>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");

        var art = new CustomMarkingArt();
        art.SetPixel(0, CustomMarkingArt.South, 16, 12, new Rgba32(10, 200, 10, 255));

        CustomMarkingLibraryWindow library = null;
        CharacterStudioWindow editor = null;
        await client.WaitPost(() =>
        {
            library = new CustomMarkingLibraryWindow(() => profile);
            library.OpenCentered();
            editor = new CharacterStudioWindow(() => profile);
            editor.OpenCentered();
            editor.OpenMarking(null, art, "Leaf");
            system.Save(0, "Leaf", CustomMarkingPlacement.Hair, art);
        });

        await pair.RunTicksSync(30);

        await client.WaitAssertion(() =>
        {
            Assert.That(system.Library, Has.Count.EqualTo(1), "the library reached the client");
            Assert.That(library.IsOpen, Is.True);
            Assert.That(editor.IsOpen, Is.True);

            var labels = Descendants(library).OfType<Label>().Select(label => label.Text).ToList();
            Assert.That(labels, Does.Contain("Leaf"), "the library lists the saved marking");
            Assert.That(labels, Does.Contain(Loc.GetString("wg-custom-marking-library-subtitle-all",
                ("placement", Loc.GetString("wg-custom-marking-placement-hair")))));
            var shared = Descendants(library).OfType<Button>()
                .Single(button => button.Text == Loc.GetString("wg-custom-marking-library-all-characters"));
            Assert.That(shared.Pressed, Is.True, "saved with no character, the marking is offered to all of them");
            Assert.That(Descendants(editor).OfType<CustomMarkingCanvas>().Count(), Is.EqualTo(2),
                "the studio shows the drawing and its one frame");
            Assert.That(Descendants(editor).OfType<StudioDollView>().Count(view => view.Doll != null), Is.EqualTo(CustomMarkingRules.Facings),
                "and the character in each facing");

            // A window opens at its own size, whatever the screen's: the text above the library's list wraps
            // instead of stretching the window, and every button fits in what the window asks for.
            var viewport = new Vector2(1920, 1080);
            foreach (var window in new Control[] { library, editor })
            {
                window.Measure(viewport);
                var size = window.DesiredSize;
                var most = window == library ? new Vector2(900, 768) : new Vector2(1331, 831);
                Assert.That(size.X, Is.LessThan(most.X), $"{window.GetType().Name} is no wider than what it shows needs");
                Assert.That(size.Y, Is.LessThan(most.Y), $"{window.GetType().Name} is no taller than what it shows needs");

                window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                foreach (var button in Descendants(window).OfType<BaseButton>())
                {
                    var what = button is Button text ? text.Text : button.ToolTip;
                    var bottomRight = button.GlobalPosition - window.GlobalPosition + button.Size;
                    Assert.That(bottomRight.X, Is.LessThanOrEqualTo(size.X), $"{what} fits horizontally");
                    Assert.That(bottomRight.Y, Is.LessThanOrEqualTo(size.Y), $"{what} fits vertically");
                }
            }

            // Tools and actions are icons, so each must say what it does.
            var icons = Descendants(editor).OfType<CustomMarkingIconButton>().ToList();
            Assert.That(icons, Has.Count.GreaterThanOrEqualTo(14), "the tools, undo and redo and the facing operations are icon buttons");
            Assert.That(icons.All(icon => !string.IsNullOrEmpty(icon.ToolTip)), Is.True, "every icon button has a tooltip");
            var boxes = Descendants(editor).OfType<CheckBox>().ToList();
            Assert.That(boxes.Count(box => box.ToolTip == Loc.GetString("wg-custom-marking-editor-symmetry")), Is.EqualTo(1),
                "mirror drawing is switched on and off");
            Assert.That(boxes.Count(box => box.ToolTip == Loc.GetString("wg-custom-marking-editor-side-mirror")), Is.EqualTo(1),
                "side mirroring is switched on and off");

            // An animated marking's frames have their controls, and the tools say what they do on the drawing.
            foreach (var loc in FrameControls)
            {
                Assert.That(icons.Count(icon => IsFor(icon, Loc.GetString(loc))), Is.EqualTo(1), loc);
            }

            Assert.That(icons.Count(icon => icon.ToolTip == Loc.GetString("wg-custom-marking-tool-pencil", ("layer", "drawing"))), Is.EqualTo(1));

            // What the canvas changes is picked by name: the drawing, the erased body and the glow.
            var layers = Descendants(editor).OfType<Button>()
                .Where(button => button.Text == Loc.GetString("wg-custom-marking-layer-erase") || button.Text == Loc.GetString("wg-custom-marking-layer-glow"))
                .ToList();
            Assert.That(layers, Has.Count.EqualTo(2), "erase and glow are layers of their own");

            // A still marking has one frame: nothing to play or take out, and no time to set; disabled buttons say why.
            var needsTwo = Loc.GetString("wg-custom-marking-editor-frame-needs-two");
            Assert.Multiple(() =>
            {
                Assert.That(Icon(editor, "wg-custom-marking-editor-frame-add").Disabled, Is.False);
                Assert.That(Icon(editor, "wg-custom-marking-editor-frame-remove").Disabled, Is.True);
                Assert.That(Icon(editor, "wg-custom-marking-editor-frame-remove").ToolTip, Does.EndWith(needsTwo));
                Assert.That(Icon(editor, "wg-custom-marking-editor-frame-play").Disabled, Is.True);
                Assert.That(Descendants(editor).OfType<FloatSpinBox>().Single(box => box.Name == "FrameTime").Parent!.Visible, Is.False);

                // The front has no other side to be copied to.
                var copy = Descendants(editor).OfType<Button>().Single(button => IsFor(button, Loc.GetString("wg-custom-marking-editor-mirror", ("layer", "drawing"))));
                Assert.That(copy.Disabled, Is.True);
                Assert.That(copy.ToolTip, Does.EndWith(Loc.GetString("wg-custom-marking-editor-mirror-sides")));
            });

            // The colour drawn with is offered to pick again.
            var used = Loc.GetString("wg-custom-marking-editor-used-colour", ("hex", CustomMarkingArt.ToColor(new Rgba32(10, 200, 10, 255)).WithAlpha(1f).ToHex()), ("opacity", 100f));
            Assert.That(Descendants(editor).OfType<ContainerButton>().Count(button => button.ToolTip == used), Is.EqualTo(1), used);

            // Opacity can be typed as well as dragged, and the two follow each other.
            var opacityBox = Descendants(editor).OfType<FloatSpinBox>().Single(box => box.Name == "OpacityValue");
            var opacitySlider = Descendants(editor).OfType<Slider>().Single(slider => slider.Name == "Opacity");
            opacitySlider.Value = 40;
            Assert.That(opacityBox.Value, Is.EqualTo(40f));

            // The body's hair can be left out of the picture, to see what is under it; it is there to start with.
            Assert.That(Descendants(editor).OfType<StudioMenu>().SelectMany(menu => menu.Items.Children).OfType<CheckBox>()
                .Count(box => box.Text == StudioTools.Get("show-hair").Label), Is.EqualTo(1));
            Assert.That(Descendants(editor).OfType<CustomMarkingCanvas>().Select(canvas => canvas.HideHair), Has.All.False);

            // The library shows each marking from its finished sprite, so an animated one plays there.
            Assert.That(Descendants(library).OfType<CustomMarkingCanvas>().Select(canvas => canvas.ArtState), Has.All.Not.Null);

            // A facing tile is picked by clicking anywhere on it, so its preview must not take the click itself.
            var canvases = Descendants(editor).OfType<CustomMarkingCanvas>().ToList();
            Assert.That(canvases.Count(canvas => canvas.MouseFilter == Control.MouseFilterMode.Ignore), Is.EqualTo(1),
                "the frame strip is picked by its tiles");
            Assert.That(Descendants(editor).OfType<StudioDollView>().Select(view => view.MouseFilter), Has.All.EqualTo(Control.MouseFilterMode.Ignore),
                "the facings are picked by their tiles");
            Assert.That(canvases.Count(canvas => canvas.MouseFilter == Control.MouseFilterMode.Stop), Is.EqualTo(1), "only the canvas is drawn on");
            Assert.That(Descendants(library).OfType<CustomMarkingIconButton>().All(icon => !string.IsNullOrEmpty(icon.ToolTip)), Is.True);
            Assert.That(Descendants(library).OfType<CustomMarkingIconButton>().Count(), Is.EqualTo(3), "a library row offers edit, export and delete");

            // Wearing from outside, as the creator does when a profile loads.
            library.SetWorn(new List<CustomMarking> { new(system.Library[0].Hash, CustomMarkingPlacement.Hair) });
            Assert.That(Descendants(library).OfType<Button>().Any(button => button.Text == Loc.GetString("wg-custom-marking-library-take-off")),
                Is.True, "a worn marking offers to come off");

            CharacterStudioTest.CloseStudio(editor);
            library.Close();
        });

        await pair.RunTicksSync(5);

        // An animated marking that erases a little of the body, and one that erases all of it and draws nothing.
        var blinking = art.Clone();
        blinking.AddFrame(0);
        blinking.SetFrameTime(1, 750);
        blinking.SetErased(CustomMarkingArt.South, 16, 16, true);
        var vanishing = new CustomMarkingArt();
        for (var y = 0; y < CustomMarkingRules.FrameSize; y++)
        {
            for (var x = 0; x < CustomMarkingRules.FrameSize; x++)
            {
                vanishing.SetErased(CustomMarkingArt.South, x, y, true);
            }
        }

        await client.WaitAssertion(() =>
        {
            var animated = new CharacterStudioWindow(() => profile);
            animated.OpenCentered();
            animated.OpenMarking(null, blinking, "Blink");
            var tooMuch = Loc.GetString("wg-custom-marking-editor-erase-too-much", ("percent", CustomMarkingErase.MinKeptPercent));
            Assert.Multiple(() =>
            {
                foreach (var loc in FrameControls)
                {
                    Assert.That(Icon(animated, loc).Disabled, Is.False, loc);
                }

                Assert.That(Descendants(animated).OfType<CustomMarkingFrameStrip>().Single().Previews.Count(), Is.EqualTo(2),
                    "the strip shows each frame");

                var time = Descendants(animated).OfType<FloatSpinBox>().Single(box => box.Name == "FrameTime");
                Assert.That(time.Parent!.Visible, Is.True, "each frame of an animated marking has its time");
                Assert.That(time.Value, Is.EqualTo(CustomMarkingRules.DefaultFrameTime / 1000f).Within(0.001f), "the first frame's");
                Assert.That(Descendants(animated).OfType<Label>().Select(label => label.Text),
                    Does.Contain(Loc.GetString("wg-custom-marking-editor-frame-count", ("frame", 1), ("frames", 2))));
                Assert.That(Descendants(animated).OfType<Label>().Select(label => label is StudioText text ? text.Text : label.Text), Does.Not.Contain(tooMuch));
                Assert.That(Descendants(animated).OfType<Button>().Select(button => button.Text), Does.Not.Contain(tooMuch));
                Assert.That(Descendants(animated).OfType<CustomMarkingCanvas>().Select(canvas => canvas.Erase), Has.All.Not.Null,
                    "the body is shown without what the marking erases");
            });

            var size = new Vector2(1920, 1080);
            animated.Measure(size);
            Assert.That(animated.DesiredSize.Y, Is.LessThan(831), "the studio is no taller with the frame time showing");
            CharacterStudioTest.CloseStudio(animated);

            // Erasing more than a body may lose is said as it happens, not only found out in a round.
            var vanished = new CharacterStudioWindow(() => profile);
            vanished.OpenCentered();
            vanished.OpenMarking(null, vanishing, "Gone");
            Assert.That(Descendants(vanished).OfType<StudioText>().Where(text => text.VisibleInTree).Select(text => text.Text), Does.Contain(tooMuch));
            CharacterStudioTest.CloseStudio(vanished);
        });

        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    private static readonly string[] FrameControls =
    {
        "wg-custom-marking-editor-frame-add",
        "wg-custom-marking-editor-frame-remove",
        "wg-custom-marking-editor-frame-play",
        "wg-custom-marking-editor-frame-reverse",
        "wg-custom-marking-editor-frame-time-all",
    };

    private static CustomMarkingIconButton Icon(Control window, string loc)
    {
        return Descendants(window).OfType<CustomMarkingIconButton>().Single(icon => IsFor(icon, Loc.GetString(loc)));
    }

    /// <summary>Whether a button's tooltip is the given text, with or without a reason it is disabled under it.</summary>
    private static bool IsFor(Control button, string tooltip)
    {
        return button.ToolTip == tooltip || button.ToolTip?.StartsWith(tooltip + "\n") == true;
    }

    /// <summary>The creator's tiles list the library, show what is worn and keep a tile for a worn marking it doesn't hold.</summary>
    [Test]
    public async Task QuickListTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var system = client.System<CustomMarkingSystem>();

        var art = new CustomMarkingArt();
        art.SetPixel(0, CustomMarkingArt.South, 16, 12, new Rgba32(10, 200, 10, 255));

        CustomMarkingQuickList list = null;
        await client.WaitPost(() =>
        {
            list = new CustomMarkingQuickList { Profile = () => HumanoidCharacterProfile.DefaultWithSpecies("Human") };
            client.ResolveDependency<IUserInterfaceManager>().RootControl.AddChild(list);
            system.Save(0, "Leaf", CustomMarkingPlacement.Hair, art);
        });

        await pair.RunTicksSync(30);

        await client.WaitAssertion(() =>
        {
            Assert.That(system.Library, Has.Count.EqualTo(1));
            var entry = system.Library[0];

            var tiles = Descendants(list).OfType<Content.Client._WG.Humanoid.WolfgateMarkingTile>().ToList();
            Assert.That(tiles, Has.Count.EqualTo(1), "a tile for the saved marking");
            Assert.That(tiles[0].Pressed, Is.False);
            Assert.That(tiles[0].ToolTip, Does.Contain("Leaf"));
            Assert.That(tiles[0].ToolTip, Does.Contain(Loc.GetString("wg-custom-marking-tile-edit")), "a tile says it can be edited");

            // The first tile draws a new marking.
            var draw = Descendants(list).OfType<ContainerButton>()
                .Single(button => button.ToolTip == Loc.GetString("wg-custom-marking-tile-new-tooltip"));
            Assert.That(draw.Disabled, Is.False);

            // The creator's tiles and the library share one studio: another marking opens beside the first.
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<CharacterStudioUIController>();
            Assert.That(controller.OpenMarking(entry, art, "Leaf", list.Profile!, _ => { }), Is.True);
            Assert.That(controller.OpenMarking(null, new CustomMarkingArt(), string.Empty, list.Profile!, _ => { }), Is.True);
            Assert.That(controller.Studio?.Document.Markings, Has.Count.EqualTo(2));
            controller.Close();
            Assert.That(controller.Studio, Is.Null, "with nothing drawn it closes without asking");

            // Worn: its tile is pressed, and a worn marking the library doesn't hold gets a tile too.
            var stray = new CustomMarking(new string('d', CustomMarkingRules.HashLength), CustomMarkingPlacement.Skin);
            list.SetWorn(new List<CustomMarking> { new(entry.Hash, entry.Placement), stray });
            tiles = Descendants(list).OfType<Content.Client._WG.Humanoid.WolfgateMarkingTile>().ToList();
            Assert.That(tiles, Has.Count.EqualTo(2));
            Assert.That(tiles.All(tile => tile.Pressed), Is.True);

            // With as many on as allowed, the rest can't be pressed.
            var max = client.CfgMan.GetCVar(CustomMarkingCVars.MaxWorn);
            var full = Enumerable.Range(0, max)
                .Select(i => new CustomMarking(i.ToString("x64"), CustomMarkingPlacement.Skin))
                .ToList();
            list.SetWorn(full);
            tiles = Descendants(list).OfType<Content.Client._WG.Humanoid.WolfgateMarkingTile>().ToList();
            Assert.That(tiles, Has.Count.EqualTo(max + 1));
            var left = tiles.Single(tile => !tile.Pressed);
            Assert.That(left.Disabled, Is.True);
            Assert.That(left.ToolTip, Does.Contain(Loc.GetString("wg-custom-marking-reason-worn-full", ("max", max))), "and say why");

            list.Orphan();
        });

        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }
}
