using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.BodyRig.Admin;
using Content.Client._WG.BodyRig.UI;
using Content.Client._WG.CharacterStudio;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Inventory;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.EUI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.GearMounts;
using Content.Shared._WG.Underwear;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using CustomMarkingSystem = Content.Client._WG.CustomMarkings.CustomMarkingSystem;
using ServerBodyRigAdminEui = Content.Server._WG.BodyRig.BodyRigAdminEui;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.CharacterStudio;

/// <summary>The character studio as a player uses it, through its own controls.</summary>
[TestOf(typeof(CharacterStudioWindow))]
public sealed class CharacterStudioTest : InteractionTest
{
    private HumanoidCharacterProfile _profile = default!;
    private CharacterStudioWindow _window = default!;

    public override async Task Setup()
    {
        await base.Setup();
        _profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        await Client.WaitPost(() => _window = Open());
        await RunTicks(10);
    }

    // Not an override of TearDown(), which runs once the pair is back in the pool; this runs before it is returned.
    [TearDown]
    public async Task CloseStudio()
    {
        await Client.WaitPost(() =>
        {
            CloseStudio(_window);
            Client.CfgMan.SetCVar(CharacterStudioCVars.OpenFolds, string.Empty);
            Client.CfgMan.SetCVar(CharacterStudioCVars.OnPurpose, string.Empty);
        });
        await RunTicks(5);
    }

    /// <summary>Closes the studio without its question about unsaved edits.</summary>
    internal static void CloseStudio(CharacterStudioWindow window)
    {
        typeof(CharacterStudioWindow).GetField("_closeConfirmed", Private)!.SetValue(window, true);
        window.Close();
    }

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private StudioDocument Doc => _window.Document;

    /// <summary>Opens the studio on the test's character, which wears what it is told to.</summary>
    private CharacterStudioWindow Open(int? slot = null)
    {
        var window = new CharacterStudioWindow(() => _profile, slot)
        {
            OnBodyChanged = hash => _profile = _profile.WithBodyRig(hash),
            OnWornChanged = worn => _profile = _profile.WithCustomMarkings(worn),
        };
        window.OpenCentered();
        return window;
    }

    private EntityUid?[] Dolls => (EntityUid?[]) Value("_dolls")!;

    private List<StudioTask> Tasks => (List<StudioTask>) Value("_taskList")!;

    /// <summary>What a list of the Check room says, line by line.</summary>
    private List<string> Lines(string field)
    {
        return Control<Control>(field).Children.OfType<StudioTaskRow>().Select(row => row.Text).ToList();
    }

    private T Control<T>(string field) where T : Control
    {
        return GetControlFromField<T>(field, _window);
    }

    private async Task Click(string field)
    {
        var control = Control<BaseButton>(field);
        Assert.That(control.Disabled, Is.False, $"{field} is disabled: {control.ToolTip}");
        await ClickControl(control);
    }

    private async Task Pick(StudioPick pick)
    {
        await Client.WaitPost(() => _window.Pick(pick));
        await RunTicks(1);
    }

    private async Task OpenRoom(StudioRoom room, StudioTab tab = StudioTab.None)
    {
        await Client.WaitPost(() => _window.SetRoom(room, tab));
        await RunTicks(2);
    }

    /// <summary>Opens the fine settings of every room.</summary>
    private async Task OpenFolds()
    {
        await Client.WaitPost(() => ((List<StudioFold>) Value("_folds")!).ForEach(fold => fold.Open = true));
        await RunTicks(2);
    }

    /// <summary>Drags a part's row onto another row.</summary>
    private async Task Drag(int part, StudioPick onto)
    {
        await Client.WaitPost(() =>
        {
            var tree = Control<StudioLayerTree>("_tree");
            var row = tree.Rows.Single(r => r.Layer == onto);
            var at = row.GlobalPosition + new Vector2(10, row.Height / 2);
            tree.Drag(part, at, false);
            tree.Drag(part, at, true);
        });
        await RunTicks(1);
    }

    /// <summary>How many of a part's pixels are drawn.</summary>
    private static int Opaque(BodyRigPart part)
    {
        return Enumerable.Range(0, part.Pixels.Length / 4).Count(i => part.Pixels[i * 4 + 3] != 0);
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

    private async Task WaitFor(Func<bool> done, int tries = 80)
    {
        for (var i = 0; i < tries && !done(); i++)
        {
            await RunTicks(5);
        }
    }

    /// <summary>As <see cref="WaitFor"/>, but for up to some real seconds: the server's save cooldowns run on real time, not ticks.</summary>
    private async Task WaitForSeconds(Func<bool> done, double seconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && watch.Elapsed.TotalSeconds < seconds)
        {
            await RunTicks(5);
            await Task.Delay(20);
        }
    }

    /// <summary>The wheel zooms the canvas in around a point of it. It can be moved about but not away, and zooms out to fit again.</summary>
    [Test]
    public async Task CanvasZooms([Values] bool large)
    {
        await Click("_customButton");
        if (large)
        {
            await Client.WaitPost(() => Doc.EditBody(body => StudioBody.Resize(body, BodyRigRules.MaxCanvas)));
            await Pick(StudioPick.Part(0));
        }

        await RunTicks(10);
        var canvas = Control<CustomMarkingCanvas>("_canvas");
        var host = Control<StudioCanvasHost>("_canvasHost");
        var whole = canvas.PixelSize.X;
        Vector2 at = host.PixelSize / 3;
        Assert.That(canvas.Size, Is.EqualTo(large ? BodyRigRules.MaxCanvas : CustomMarkingRules.FrameSize));
        // As the game sends it, to whatever is under the cursor.
        var wheel = UiMan.GetType().GetMethod("MouseWheel", new[] { typeof(MouseWheelEventArgs) })!;

        // Within the rounding of one screen pixel.
        Vector2 ArtAt() => (at - canvas.PixelPosition) * canvas.Size / canvas.PixelSize.X;
        async Task Zoom(bool closer, int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                await Client.WaitPost(() =>
                {
                    var point = new ScreenCoordinates(host.GlobalPixelPosition + at, host.Window?.Id ?? default);
                    wheel.Invoke(UiMan, new object[] { new MouseWheelEventArgs(new Vector2(0, closer ? 1 : -1), point) });
                });
                await RunTicks(1);
            }
        }

        void Covers()
        {
            Assert.That(canvas.PixelPosition.X, Is.LessThanOrEqualTo(0));
            Assert.That(canvas.PixelPosition.Y, Is.LessThanOrEqualTo(0));
            Assert.That(canvas.PixelPosition.X + canvas.PixelSize.X, Is.GreaterThanOrEqualTo(host.PixelSize.X - 1));
            Assert.That(canvas.PixelPosition.Y + canvas.PixelSize.Y, Is.GreaterThanOrEqualTo(host.PixelSize.Y - 1));
        }

        // Until it covers the view it stays in the middle of it.
        await Zoom(true, 1);
        Assert.That(canvas.PixelSize.X, Is.GreaterThan(whole));
        for (var i = 0; i < 20 && canvas.PixelSize.X < host.PixelSize.X * 1.5f; i++)
        {
            await Zoom(true, 1);
        }

        var before = ArtAt();
        await Zoom(true, 1);
        Assert.That(canvas.PixelSize.X % canvas.Size, Is.Zero, "Art pixels differ in size.");
        Assert.That(ArtAt().X, Is.EqualTo(before.X).Within(0.5f));
        Assert.That(ArtAt().Y, Is.EqualTo(before.Y).Within(0.5f));
        Covers();

        await Zoom(true, 50);
        var closest = canvas.PixelSize.X;
        await Client.WaitPost(() => host.Pan(new Vector2(100000, 100000)));
        await RunTicks(1);
        Covers();
        Assert.That(canvas.PixelPosition, Is.EqualTo(Vector2i.Zero));
        await Client.WaitPost(() => host.Pan(new Vector2(-100000, -100000)));
        await RunTicks(1);
        Covers();
        Assert.That(canvas.PixelSize.X, Is.EqualTo(closest));

        await Zoom(false, 60);
        Assert.That(canvas.PixelSize.X, Is.EqualTo(whole));
        Assert.That(canvas.PixelPosition.X, Is.EqualTo((host.PixelSize.X - whole) / 2).Within(1));
    }

    /// <summary>The mirror line moves by half a pixel, in the facing shown only.</summary>
    [Test]
    public async Task MirrorLineMoves()
    {
        await Click("_customButton");
        await OpenRoom(StudioRoom.Paint);
        await Click("_symmetry");
        var canvas = Control<CustomMarkingCanvas>("_canvas");
        var middle = canvas.MirrorAxis;
        Assert.That(middle, Is.Not.Null);

        await Click("_lineRight");
        Assert.That(canvas.MirrorAxis, Is.EqualTo(middle + 1));
        await Click("_lineLeft");
        await Click("_lineLeft");
        Assert.That(canvas.MirrorAxis, Is.EqualTo(middle - 1));

        // Off and on again, it stands where it was left.
        await Click("_symmetry");
        Assert.That(canvas.MirrorAxis, Is.Null);
        await Click("_symmetry");
        Assert.That(canvas.MirrorAxis, Is.EqualTo(middle - 1));
    }

    [Test]
    public async Task BuildDrawSaveAndWear()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        var server = SEntMan.System<ServerBodyRigSystem>();

        await Client.WaitAssertion(() =>
        {
            Assert.That(Doc.Body, Is.Null, "A character opens with its species' body.");
            Assert.That(Dolls, Has.All.Not.Null, "A preview doll is missing.");
            Assert.That(Control<Control>("_speciesPanel").Visible, Is.True);
        });

        await Click("_customButton");
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Doc.Body?.Parts, Has.Count.GreaterThanOrEqualTo(BodyRigHuman.Parts), "The body starts as the species' parts.");
            Assert.That(Dolls.All(d => bodies.IsWorn(d!.Value)), Is.True, "The dolls wear the body.");
            Assert.That(Control<Control>("_partPanel").Visible, Is.True, "Its first part is picked.");
        });

        var start = Doc.Body!.Parts.Count;

        // Draw on a part: the torso, in the middle of the canvas.
        await OpenRoom(StudioRoom.Paint);
        var before = Doc.Body!.Parts[0].Pixels;
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        var drawn = Doc.Body!.Parts[0].Pixels;
        Assert.That(drawn, Is.Not.SameAs(before));
        Assert.That(drawn, Is.Not.EqualTo(before), "The pencil drew on the part.");

        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts[0].Pixels, Is.EqualTo(before), "Undo takes it back.");
        await Click("_redoButton");
        Assert.That(Doc.Body!.Parts[0].Pixels, Is.EqualTo(drawn), "Redo brings it back.");

        // A new part, drawn from nothing, given a kind and what it does.
        await Click("_addPart");
        var tail = Doc.Body!.Parts.Count - 1;
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(tail)));
        Assert.That(Opaque(Doc.Body.Parts[tail]), Is.Zero);
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        Assert.That(Opaque(Doc.Body!.Parts[tail]), Is.Positive, "An empty part can be drawn on.");

        Assert.That(Control<CheckBox>("_holds").Disabled, Is.True, "Decoration can't hold.");
        await Client.WaitPost(() =>
        {
            Doc.EditBody(body => StudioBody.SetKind(body, tail, BodyRigKind.Tail));
            _window.Pick(StudioPick.Part(tail));
        });
        await RunTicks(1);
        await Click("_holds");
        await Click("_moves");
        Assert.Multiple(() =>
        {
            Assert.That(BodyRigRules.Can(Doc.Body!.Parts[tail], BodyRigAbility.Holds), Is.True);
            Assert.That(BodyRigRules.Can(Doc.Body.Parts[tail], BodyRigAbility.Moves), Is.True);
            Assert.That(Control<RichTextLabel>("_summary").GetMessage(), Does.Contain("3 hands"));
        });

        // Attached by dragging its row, but never to what hangs from it.
        Assert.That(Doc.Body!.Parts[tail].Parent, Is.EqualTo(0), "It hangs from the part that was picked.");
        await Drag(tail, StudioPick.Part(1));
        Assert.That(Doc.Body!.Parts[tail].Parent, Is.EqualTo(1));
        await Drag(1, StudioPick.Part(tail));
        Assert.That(Doc.Body!.Parts[1].Parent, Is.Not.EqualTo(tail), "A loop is refused.");

        // A marking on it, in the same studio.
        await Click("_addMarking");
        Assert.That(Doc.Markings, Has.Count.EqualTo(1));
        var key = Doc.Markings[0].Key;
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Marking(key)));
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        Assert.That(Doc.Marking(key)!.Art!.IsBlank(), Is.False, "The marking was drawn on.");
        await RunTicks(10);
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        await Click("_wearButton");
        await WaitFor(() => _profile.BodyRig != null && _profile.CustomMarkings.Count > 0);
        Assert.That(_profile.BodyRig, Is.Not.Null, $"Not worn: {Control<StudioText>("_status").Text}");
        Assert.That(_profile.CustomMarkings, Has.Count.EqualTo(1));
        Assert.That(Doc.BodyUnsaved, Is.False);
        Assert.That(Doc.Markings[0].Unsaved, Is.False);

        Task<byte[]> loading = default!;
        await Server.WaitPost(() => loading = server.GetData(_profile.BodyRig!));
        await WaitFor(() => loading.IsCompleted);
        var stored = BodyRigCodec.Decode(await loading, Content.Server._WG.BodyRig.BodyRigPixels.Read);
        Assert.That(stored, Is.Not.Null, "The server can't load the saved body.");
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Parts, Has.Count.EqualTo(start + 1));
            Assert.That(stored.Parts[tail].Parent, Is.EqualTo(1));
            Assert.That(BodyRigRules.Can(stored.Parts[tail], BodyRigAbility.Moves), Is.True);
            Assert.That(stored.Parts[0].Pixels, Is.EqualTo(Doc.Body!.Parts[0].Pixels));
            Assert.That(ServerBodyRigSystem.Hash(stored), Is.EqualTo(_profile.BodyRig), "The stored body hashes differently.");
        });

        // Everything is saved, so it closes without asking and takes its dolls along.
        var dolls = Dolls.Select(d => d!.Value).ToList();
        await Client.WaitPost(() => _window.Close());
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_window.IsOpen, Is.False, "A saved studio closes without asking.");
            Assert.That(dolls.Any(d => CEntMan.EntityExists(d)), Is.False, "A preview doll outlived the studio.");
        });

        // Opened again, the character is as it was left.
        await Client.WaitPost(() => _window = Open());
        await WaitFor(() => Doc.Body != null && Doc.Markings.All(m => m.Art != null));
        Assert.That(Doc.Body?.Parts, Has.Count.EqualTo(start + 1), "The worn body opens with the studio.");
        Assert.That(Doc.Markings, Has.Count.EqualTo(1));
        Assert.That(Doc.CanUndo, Is.False, "Opening what is worn is no edit.");
        Assert.That(Doc.BodyUnsaved, Is.False);
    }

    /// <summary>
    /// Leaving the name box renames the part, which lists the layers again: the row under the cursor has to still be
    /// there for the click that did it.
    /// </summary>
    [Test]
    public async Task RenamingKeepsTheClickedRow()
    {
        await Click("_customButton");
        var name = Control<LineEdit>("_partName");
        var tree = Control<StudioLayerTree>("_tree");
        StudioLayerRow row = default!;
        await Client.WaitPost(() =>
        {
            row = tree.Rows.Single(r => r.Layer == StudioPick.Part(2));
            name.GrabKeyboardFocus();
            name.Text = "Renamed";
            name.ReleaseKeyboardFocus();
        });
        await RunTicks(1);
        Assert.That(Doc.Body!.Parts[0].Name, Is.EqualTo("Renamed"));
        Assert.That(tree.Rows.Single(r => r.Layer == StudioPick.Part(2)), Is.SameAs(row));
        await ClickControl(row);
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(2)));
        Assert.That(tree.Rows.Where(r => r.Pressed).Select(r => r.Layer), Is.EqualTo(new[] { StudioPick.Part(2) }));
    }

    /// <summary>Making the body custom, then editing it, can all be undone, down to the species' own body.</summary>
    [Test]
    public async Task BodyStepsUndo()
    {
        await Click("_customButton");
        await RunTicks(10);
        var start = Doc.Body!.Parts.Count;
        await Pick(StudioPick.Part(3));
        await Click("_copyPart");
        var added = StudioBody.Subtree(Doc.Body!, 3).Count;
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(start + added), "A copy takes along what hangs from the part.");
        await Click("_remove");
        await Click("_remove");
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(start + added - 2));
        for (var i = 0; i < 3; i++)
        {
            await Click("_undoButton");
        }

        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(start));
        await Click("_undoButton");
        await RunTicks(10);
        Assert.That(Doc.Body, Is.Null);
        Assert.That(Doc.CanUndo, Is.False);
        Assert.That(Dolls.Any(d => CEntMan.System<ClientBodyRigSystem>().IsWorn(d!.Value)), Is.False, "The dolls are back in the species' body.");
    }

    /// <summary>
    /// Clothing mode dresses a limb with its hand or foot, in all garments or one by one: the dolls get an outfit, the
    /// other limbs keep what they wear, and a kind's and side's own clothing follows them until it is changed.
    /// </summary>
    [Test]
    public async Task ClothingModeDressesLimbs()
    {
        await Click("_customButton");
        await RunTicks(10);
        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Left);
        await Pick(StudioPick.Part(leg));
        Assert.That(Control<Control>("_clothingPanel").Visible, Is.False);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Clothing));
        await RunTicks(10);
        Assert.That(Control<Control>("_clothingPanel").Visible, Is.True);
        Assert.That(Control<OptionButton>("_outfit").SelectedId, Is.Not.Zero, "The dolls are dressed, so what is set is seen.");
        Assert.That(StudioBody.Dressing(Doc.Body!, leg, 0), Is.EqualTo(StudioDressing.Worn));
        Assert.That(StudioBody.Dressing(Doc.Body!, leg, 2), Is.EqualTo(StudioDressing.Uncovered), "Gloves have no legs.");

        // A limb is dressed in everything at once, and the foot on it with it.
        var foot = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Foot && p.Side == BodyRigSide.Left);
        Assert.That(StudioBody.DressedAs(Doc.Body!, leg), Is.EqualTo(BodyRigWear.LLeg));
        await Click("_clothingBare");
        Assert.That(Doc.Body!.Parts[leg].Wears, Has.All.EqualTo(BodyRigWear.None));
        Assert.That(Doc.Body!.Parts[foot].Wears, Has.All.EqualTo(BodyRigWear.None));
        Assert.That(Control<Button>("_clothingBare").Pressed, Is.True);
        await Client.WaitPost(() => _window.SetWear(BodyRigWear.RLeg));
        await RunTicks(5);
        Assert.That(Doc.Body!.Parts[leg].Wears, Has.All.EqualTo(BodyRigWear.RLeg));
        Assert.That(Doc.Body!.Parts[foot].Wears, Has.All.EqualTo(BodyRigWear.RFoot));
        Assert.That(StudioBody.Dressing(Doc.Body!, leg, 0), Is.EqualTo(StudioDressing.Shared), "The other leg wears it as well.");
        await Click("_clothingWrap");
        Assert.That(StudioBody.Dressing(Doc.Body!, leg, 0), Is.EqualTo(StudioDressing.Wrapped));
        Assert.That(Doc.Body!.Parts[foot].Wears, Has.All.EqualTo(BodyRigWear.RFoot), "A foot doesn't wrap with the leg.");
        await Click("_clothingAuto");
        Assert.That(Doc.Body!.Parts[leg].Wears, Has.All.EqualTo(BodyRigWear.LLeg));
        Assert.That(Doc.Body!.Parts[foot].Wears, Has.All.EqualTo(BodyRigWear.LFoot));

        // With none picked, all of them are, but for decoration.
        await Click("_clothingBare");
        var eyes = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.None);
        await Pick(StudioPick.Body);
        await Click("_dressAll");
        Assert.That(Doc.Body!.Parts[leg].Wears, Has.All.EqualTo(BodyRigWear.LLeg));
        Assert.That(Doc.Body!.Parts[eyes].Wears, Has.All.EqualTo(BodyRigWear.Under));
        await Pick(StudioPick.Part(leg));

        // Garment by garment, only the one worked on changes.
        Assert.That(Control<Control>("_garments").Visible, Is.False);
        await Client.WaitPost(() => _window.SetPerGarment(true));
        await RunTicks(5);
        Assert.That(Control<Control>("_garments").Visible, Is.True);
        await Click("_clothingBare");
        Assert.That(Doc.Body!.Parts[leg].Wears, Is.EqualTo(new[] { BodyRigWear.None, BodyRigWear.LLeg, BodyRigWear.LLeg, BodyRigWear.LLeg }));
        Assert.That(StudioBody.Dressing(Doc.Body!, leg, 0), Is.EqualTo(StudioDressing.Bare));
        Assert.That(StudioBody.DressedAs(Doc.Body!, leg), Is.Null);
        await Client.WaitPost(() => _window.SetWear(BodyRigWear.RLeg));
        await RunTicks(5);
        await Click("_clothingAuto");
        Assert.That(Doc.Body!.Parts[leg].Wears, Has.All.EqualTo(BodyRigWear.LLeg));
        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts[leg].Wears[0], Is.EqualTo(BodyRigWear.RLeg));
        await Client.WaitPost(() => _window.SetGarment(3));
        await RunTicks(5);
        Assert.That(Control<Button>("_clothingWrap").Disabled, Is.True, "Shoes don't wrap.");

        // Wrapping the uniform wraps the suit that would hide it, and what differs is said, with the fold closed too.
        await Click("_clothingAuto");
        await Client.WaitPost(() => _window.SetGarment(0));
        await RunTicks(5);
        await Click("_clothingWrap");
        Assert.That(Doc.Body!.Parts[leg].Wears, Is.EqualTo(new[] { BodyRigWear.Wrap, BodyRigWear.Wrap, BodyRigWear.LLeg, BodyRigWear.LLeg }));
        await Client.WaitPost(() => _window.SetGarment(1));
        await RunTicks(5);
        await Click("_clothingBare");
        Assert.That(Doc.Body!.Parts[leg].Wears[0], Is.EqualTo(BodyRigWear.Wrap), "Only wrapping goes for both.");
        foreach (var each in new[] { true, false })
        {
            await Client.WaitPost(() => _window.SetPerGarment(each));
            await RunTicks(5);
            Assert.That(Control<RichTextLabel>("_clothingMixed").Visible, Is.True);
            Assert.That(Control<RichTextLabel>("_clothingMixed").GetMessage(), Does.Contain("Uniform: Wrapped, Suit: None, Shoes: left leg"));
        }

        await Click("_clothingAuto");
        Assert.That(Control<RichTextLabel>("_clothingMixed").Visible, Is.False);
        await Client.WaitAssertion(() =>
        {
            var part = StudioDocument.Copy(Doc.Body!).Parts[leg];
            part.Kind = BodyRigKind.Segment;
            part.WearAll(BodyRigWear.None);
            StudioBody.DressGarment(part, 1, BodyRigRules.DefaultWear(part.Kind, part.Side));
            Assert.That(part.Wears, Is.EqualTo(new[] { BodyRigWear.Wrap, BodyRigWear.Wrap, BodyRigWear.None, BodyRigWear.None }));
            Assert.That(StudioBody.MixedGarments(part), Is.Empty, "Gloves and shoes have nothing for it.");
            part.Wears[1] = BodyRigWear.None;
            Assert.That(StudioBody.MixedGarments(part), Is.EqualTo(new[] { 0, 1 }));
            part.WearAll(BodyRigWear.None);
            Assert.That(StudioBody.MixedGarments(part), Is.Empty);
        });
        await Client.WaitPost(() =>
        {
            _window.SetPerGarment(true);
            _window.SetGarment(0);
            _window.SetWear(BodyRigWear.RLeg);
        });
        await RunTicks(5);

        // Dolls in other outfits stand by, in the body, until the mode is left.
        var others = (EntityUid?[]) Value("_outfitDolls")!;
        Assert.That(others.All(d => d != null && CEntMan.System<ClientBodyRigSystem>().IsWorn(d.Value)), Is.True);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Draw));
        Assert.That(others.All(d => d == null), Is.True);

        await Client.WaitAssertion(() =>
        {
            var body = StudioDocument.Copy(Doc.Body!);
            StudioBody.SetKind(body, leg, BodyRigKind.Arm);
            StudioBody.SetSide(body, leg, BodyRigSide.Right);
            Assert.That(body.Parts[leg].Wears, Is.EqualTo(new[] { BodyRigWear.RLeg, BodyRigWear.RArm, BodyRigWear.RArm, BodyRigWear.RArm }),
                "What was set by hand stays.");
            Assert.That(Doc.Body!.Parts[leg].Wears[1], Is.EqualTo(BodyRigWear.LLeg), "A copy doesn't share what it wears.");

            body.Parts[leg].Depth = new[] { BodyRigDepth.Front, BodyRigDepth.Front, BodyRigDepth.Behind, BodyRigDepth.Front };
            Assert.That(StudioBody.Dressing(body, leg, 1), Is.EqualTo(StudioDressing.Unreachable));
        });
    }

    /// <summary>A uniform and a hardsuit are wrapped around a segment, and a coat ends where it begins.</summary>
    [Test]
    public async Task LongGarmentsWrapSegments()
    {
        await Click("_customButton");
        await Pick(StudioPick.Part(0));
        await Click("_addPart");
        var segment = Doc.Body!.Parts.Count - 1;
        await Client.WaitPost(() =>
        {
            Invoke("EditBody", (Action<BodyRigData>) (body => StudioBody.SetKind(body, segment, BodyRigKind.Segment)));
            _window.SetMode(StudioMode.Clothing);
        });
        await RunTicks(15);
        Assert.That(Doc.Body!.Parts[segment].Wears, Has.All.EqualTo(BodyRigWear.Wrap), "A segment is wrapped unless told otherwise.");

        var others = (EntityUid?[]) Value("_outfitDolls")!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(Map(0, "jumpsuit"), Is.EqualTo("jumpsuit"), "uniform");
            Assert.That(Map(1, "outerClothing"), Is.EqualTo("outerClothing-short"), "armor");
            Assert.That(Map(2, "outerClothing"), Is.EqualTo("outerClothing"), "hardsuit");
            Assert.That(Map(3, "outerClothing"), Is.EqualTo("outerClothing-short"), "coat");
            Assert.That(Map(0, "shoes"), Is.EqualTo("shoes"));

            // What is wrapped has a map of the garment's own, and the rest the body's.
            Assert.That(Layer(2, "outerClothing").ActualRsi, Is.Not.EqualTo(Layer(0, "shoes").ActualRsi));
            Assert.That(Layer(2, "outerClothing").ActualRsi, Is.Not.EqualTo(Layer(0, "jumpsuit").ActualRsi));
            Assert.That(Layer(3, "outerClothing").ActualRsi, Is.EqualTo(Layer(0, "shoes").ActualRsi));
            Assert.That(Layer(0, "jumpsuit").ActualRsi, Is.Not.EqualTo(Layer(0, "shoes").ActualRsi));
            Assert.That(Layer(0, "jumpsuit").ActualRsi!.Size, Is.EqualTo(Layer(0, "shoes").ActualRsi!.Size));
        });

        string Map(int doll, string slot)
        {
            return Layer(doll, slot).State.Name;
        }

        SpriteComponent.Layer Layer(int doll, string slot)
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(others[doll]!.Value);
            var keys = CEntMan.GetComponent<InventorySlotsComponent>(others[doll]!.Value).VisualLayerKeys[slot];
            return (SpriteComponent.Layer) sprite[sprite.LayerMapGet(keys.First(key => key.EndsWith("-displacement")))];
        }
    }

    /// <summary>Helmet up puts a suit's helmet on the dolls instead of a hat, and takes it off again with the suit.</summary>
    [Test]
    public async Task HelmetsGoUp()
    {
        await Click("_customButton");
        await Client.WaitPost(() => _window.SetMode(StudioMode.Clothing));
        await RunTicks(10);
        var others = (EntityUid?[]) Value("_outfitDolls")!;
        Assert.That(await Head(2), Is.Null, "It starts down.");

        await Client.WaitPost(() => ((HashSet<string>) Value("_stripped")!).Add("head"));
        await Click("_raised");
        await RunTicks(10);
        Assert.That((HashSet<string>) Value("_stripped")!, Does.Not.Contain("head"), "The helmet goes where the hat is.");
        Assert.That(await Head(2), Is.EqualTo("ClothingHeadHelmetHardsuitEngineering"));
        Assert.That(await Head(0), Is.Null, "A uniform has no helmet.");
        await Client.WaitAssertion(() =>
        {
            var doll = others[2]!.Value;
            var sprite = CEntMan.GetComponent<SpriteComponent>(doll);
            var keys = CEntMan.GetComponent<InventorySlotsComponent>(doll).VisualLayerKeys["head"];
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            Assert.That(keys.All(key => sprite.LayerMapTryGet(key, out _)), Is.True);
        });

        await Client.WaitAssertion(() =>
        {
            // A modsuit is on the back, and a hat makes way for its helmet.
            var raise = typeof(CharacterStudioWindow).GetMethod("Raise", Private)!;
            var inventory = CEntMan.System<InventorySystem>();
            foreach (var (item, slot) in new[] { ("ClothingOuterHardsuitM86", "outerClothing"), ("ClothingModsuitRogue", "back") })
            {
                var doll = others[0]!.Value;
                inventory.TryUnequip(doll, "head", silent: true, force: true, reparent: false);
                var hat = CEntMan.Spawn("ClothingHeadHatBeret", Robust.Shared.Map.MapCoordinates.Nullspace);
                Assert.That(inventory.TryEquip(doll, hat, "head", true, true), Is.True);
                Assert.That(inventory.TryEquip(doll, CEntMan.Spawn(item, Robust.Shared.Map.MapCoordinates.Nullspace), slot, true, true), Is.True, item);
                raise.Invoke(_window, new object[] { doll, null });
                Assert.That(CEntMan.Deleted(hat), Is.True, item);
                Assert.That(inventory.TryGetSlotEntity(doll, "head", out _), Is.True, item);
                if (slot == "back")
                {
                    foreach (var part in new[] { "head", "gloves", "shoes", "outerClothing" })
                    {
                        Assert.That(inventory.TryGetSlotEntity(doll, part, out var worn), Is.True, part);
                        Assert.That(CEntMan.HasComponent<ModPartComponent>(worn), Is.True, part);
                        var keys = CEntMan.GetComponent<InventorySlotsComponent>(doll).VisualLayerKeys[part];
                        Assert.That(keys.Any(key => key.Contains("sealed")), Is.True, $"{part} is drawn sealed");
                    }
                }

                inventory.TryUnequip(doll, slot, silent: true, force: true, reparent: false);
            }
        });

        await Click("_raised");
        await RunTicks(10);
        Assert.That(await Head(2), Is.Null);

        async Task<string> Head(int doll)
        {
            string worn = null;
            await Client.WaitPost(() =>
            {
                if (CEntMan.System<InventorySystem>().TryGetSlotEntity(others[doll]!.Value, "head", out var item))
                    worn = CEntMan.GetComponent<MetaDataComponent>(item.Value).EntityPrototype?.ID;
            });
            return worn;
        }
    }

    /// <summary>What the preview lists doesn't overlap, and a layer's name is shown before the notes on it.</summary>
    [Test]
    public async Task TextIsNotCovered([Values] bool frames)
    {
        await Click("_customButton");
        await RunTicks(10);
        if (frames)
            await FillFrames();

        await OpenRoom(StudioRoom.Check);
        await Client.WaitAssertion(() =>
        {
            var rows = Control<Control>("_summaryPanel").Parent!.Children.Where(c => c.Visible).ToList();
            var bottom = float.MinValue;
            foreach (var row in rows)
            {
                Assert.That(row.Position.Y, Is.GreaterThanOrEqualTo(bottom), $"{row} is covered by what is above it.");
                // What is in it may reach below it.
                bottom = row.Children.Select(c => row.Position.Y + c.Position.Y + c.Height).Append(row.Position.Y + row.Height).Max() - 1;
            }

            var texts = Descendants(_window).OfType<StudioRowText>().ToList();
            Assert.That(texts, Has.Count.GreaterThan(10));
            foreach (var text in texts)
            {
                var name = (StudioText) text.GetChild(0);
                Assert.That(name.Width, Is.GreaterThanOrEqualTo(Math.Min(name.WholeWidth, text.Width) - 1), name.Text);
            }
        });
    }

    /// <summary>A gear mount starts in the middle of its part, dressed dolls wear gear on it, and the body's cap is kept.</summary>
    [Test]
    public async Task PartsHaveGearMounts()
    {
        const string type = "WGGearMountPack";
        await Click("_customButton");
        // The dolls wear their outfit there, and the gear that goes with it.
        await OpenRoom(StudioRoom.Dress, StudioTab.Items);
        await RunTicks(10);

        async Task Give(int part, string mount)
        {
            await Pick(StudioPick.Part(part));
            await Client.WaitPost(() => _window.SetMount(mount));
            await RunTicks(30);
        }

        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg);
        var mount = Control<OptionButton>("_mount");
        await Give(leg, type);
        var slot = WGGearMount.SlotName(leg, type);
        await Client.WaitAssertion(() =>
        {
            var inventory = CEntMan.System<InventorySystem>();
            Assert.Multiple(() =>
            {
                Assert.That(mount.SelectedId, Is.Not.Zero);
                Assert.That(Control<Button>("_placeMount").Visible, Is.True);
                Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Mount, leg)!.Y, Has.All.GreaterThan(0), "A leg is below the middle.");
                Assert.That(Control<Button>("_errorButton").Visible, Is.False);
                Assert.That(inventory.TryGetSlotEntity(Dolls[0]!.Value, slot, out _), Is.True, "The doll shows the gear.");
            });
        });

        await Click("_placeMount");
        Assert.That(Control<OptionButton>("_anchorSlot").ItemCount, Is.GreaterThan(1));

        await Give(0, "WGGearMountBand");
        await Pick(StudioPick.Part(1));
        Assert.That(mount.Disabled, Is.True, "The body has all the mounts it may.");

        await Give(leg, "");
        Assert.Multiple(() =>
        {
            Assert.That(mount.Disabled, Is.False);
            Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Mount, leg), Is.Null, "The anchor goes with the mount.");
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<InventorySystem>().HasSlot(Dolls[0]!.Value, slot), Is.False);
        });
    }

    /// <summary>
    /// The window's parts stay inside it, and it fits a 1280x720 screen, also at a UI scale of 1.25, whatever room is open and
    /// whatever is picked. Every layout settles instead of asking for another one each frame.
    /// </summary>
    [Test]
    public async Task FitsTheScreen([Values] bool frames, [Values] bool small)
    {
        var size = small ? new Vector2(1024, 576) : new Vector2(1264, 704);
        await Click("_customButton");
        await RunTicks(5);
        await Click("_addMarking");
        await OpenFolds();
        if (frames)
            await FillFrames();

        var marking = StudioPick.Marking(Doc.Markings[0].Key);
        foreach (var (pick, room, tab) in new[]
                 {
                     (StudioPick.Body, StudioRoom.Paint, StudioTab.None), (StudioPick.Part(5), StudioRoom.Paint, StudioTab.None),
                     (marking, StudioRoom.Paint, StudioTab.None), (StudioPick.Body, StudioRoom.Build, StudioTab.Shape),
                     (StudioPick.Part(5), StudioRoom.Build, StudioTab.Shape), (marking, StudioRoom.Build, StudioTab.Shape),
                     (StudioPick.Part(5), StudioRoom.Build, StudioTab.Abilities), (StudioPick.Part(5), StudioRoom.Dress, StudioTab.Items),
                     (StudioPick.Part(5), StudioRoom.Dress, StudioTab.Clothes), (StudioPick.Part(5), StudioRoom.Animate, StudioTab.None),
                     (marking, StudioRoom.Animate, StudioTab.None), (StudioPick.Body, StudioRoom.Check, StudioTab.None),
                 })
        {
            await Pick(pick);
            await Client.WaitPost(() =>
            {
                _window.SetRoom(room, tab);
                if (frames && (room is StudioRoom.Paint or StudioRoom.Animate || tab == StudioTab.Items))
                    _window.PickPose(3);

                _window.SetSize = size;
            });
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                var where = $"in {room} {tab} with {pick} picked";
                Assert.That((_window.Room, _window.Picked), Is.EqualTo((room, pick)));
                Assert.That(_window.Size, Is.EqualTo(size), $"The window asks for more {where}.");
                var canvas = Control<Control>("_canvas");
                var host = canvas.Parent!;
                Assert.That(canvas.Size.X, Is.EqualTo(canvas.Size.Y), "The canvas is square.");
                Assert.That(canvas.Size.X, Is.LessThanOrEqualTo(host.Size.X));
                Assert.That(canvas.Size.Y, Is.LessThanOrEqualTo(host.Size.Y));
                // Its pixels are whole ones of the screen, so at an odd scale it is a little smaller than its place.
                Assert.That(canvas.Size.X, Is.GreaterThanOrEqualTo(small ? 240 : 256), $"The canvas has room to draw in {where}: {host.Size}.");
                var dolls = (StudioDollView[]) Value("_views")!;
                Assert.That(dolls.Select(v => v.Size), Has.All.EqualTo(new Vector2(64, 64)), "The dolls are shown whole.");
                var hint = ((RichTextLabel[]) Value("_hints")!)[small ? 1 : 0];
                Assert.That(hint.VisibleInTree, Is.True);
                Assert.That(hint.Height, Is.LessThanOrEqualTo(hint.Parent!.Height + 0.5f), $"The hint has to be scrolled {where}.");
                if (!small)
                    Assert.That(hint.ToolTip, Is.Null, $"The hint is cut short {where}: {hint.ToolTip}");

                foreach (var label in Descendants(_window).OfType<Label>().Where(l => l.VisibleInTree && l.ClipText && !Above(l).Any(above => above is StudioLibraryWindow)))
                {
                    if (label is StudioText text)
                        Assert.That(text.Shown == text.Text || text.Shown.EndsWith('…') && text.Shown.Length > 1, Is.True, $"\"{text.Text}\" shows as \"{text.Shown}\" {where}.");
                    else
                        Assert.That(label.Text, Is.EqualTo(_window.Title), $"It is cut in the middle of a word {where}.");
                }

                Assert.That(Control<Control>("_remove").Width, Is.GreaterThanOrEqualTo(Control<Control>("_copyPart").Width - 4), $"The last button under the list is squeezed {where}.");
                foreach (var control in Descendants(_window).Where(c => c.VisibleInTree))
                {
                    // Names in the list give way, and are cut on purpose.
                    if (Above(control).Any(above => above is StudioLayerTree or StudioCanvasHost))
                        continue;

                    // What is scrolled is cut off by what it scrolls in, and only goes on below.
                    var scroll = Above(control).OfType<ScrollContainer>().FirstOrDefault();
                    var bounds = scroll == null
                        ? UIBox2.FromDimensions(_window.GlobalPosition, _window.Size)
                        : UIBox2.FromDimensions(scroll.GlobalPosition, scroll.Size);
                    var end = control.GlobalPosition + control.Size;
                    var what = $"{control} \"{(control as Button)?.Text ?? (control as Label)?.Text}\" {control.ToolTip} {where}";
                    Assert.That(end.X, Is.LessThanOrEqualTo(bounds.Right + 0.5f), $"{what} is cut off.");
                    if (scroll == null)
                        Assert.That(end.Y, Is.LessThanOrEqualTo(bounds.Bottom + 0.5f), $"{what} is cut off below.");

                    if (control is Button or CheckBox or LineEdit or OptionButton)
                        Assert.That(control.Size.X, Is.GreaterThanOrEqualTo(control.DesiredSize.X - 1), $"{what} is squeezed.");
                }

                Assert.That(Control<CustomMarkingCanvas>("_canvas").Parent!.IsMeasureValid, Is.True, "The canvas lays out again every frame.");
            });
        }

        await Client.WaitAssertion(() =>
        {
            var rules = Descendants(_window).OfType<StudioText>().Single(l => l.Text == Loc.GetString("wg-character-studio-rules"));
            Assert.That(rules.Shown == rules.Text || rules.ToolTip == rules.Text, Is.True, "They can be read whole.");
            if (small)
                return;

            Assert.That(rules.Shown, Is.EqualTo(rules.Text), "The rules are cut off.");
        });
    }

    private static IEnumerable<Control> Above(Control control)
    {
        for (var at = control.Parent; at != null; at = at.Parent)
        {
            yield return at;
        }
    }

    /// <summary>
    /// Every tool in the list is found by its name and its old one, and has a row in the window, which Find a Tool opens the
    /// way to and points at while something fitting is there.
    /// </summary>
    [Test]
    public async Task ToolsAreFound()
    {
        await Client.WaitIdleAsync();
        var controller = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<CharacterStudioUIController>();
        var reached = new HashSet<string>();
        await Client.WaitPost(() => controller.EditVisor = _ => { });
        try
        {
            await Reopen(HumanoidCharacterProfile.DefaultWithSpecies("Protogen").WithAge(30).WithGenitals(GenitalTestHelpers.FullProfile().WithVagina(null)));
            await Reach("make-custom", "wear", "save", "save-copy", "undo", "rules", "add-marking", "library-saved", "library-browse");
            await Client.WaitAssertion(() =>
            {
                Assert.That(_window.FindTools("anatomy"), Is.Empty, "It isn't told of while adult content is off.");
                foreach (var tool in StudioTools.All)
                {
                    Assert.That(tool.Name, Does.Not.Contain("wg-studio"), tool.Id);
                    Assert.That(tool.About, Does.Not.Contain("wg-studio").And.Not.Empty, tool.Id);
                    Assert.That(_window.ToolRows.Keys, Does.Contain(tool.Id), "It has no row.");
                    if (tool.Id is "item-draw" or "item-own")
                        continue;

                    Assert.That(_window.FindTools(tool.Name), Does.Contain(tool), $"{tool.Id} isn't found by its name.");
                    if (tool.Was is { } was)
                        Assert.That(_window.FindTools(was), Does.Contain(tool), $"{tool.Id} isn't found as {was}.");
                }

                Assert.That(_window.ToolRows.Keys, Is.SubsetOf(StudioTools.All.Select(tool => tool.Id)));
                foreach (var name in new[] { "underwear", "underpants" })
                {
                    Assert.That(_window.FindTools(name).Select(tool => tool.Id), Does.Contain("underwear"), name);
                }
            });

            // A body with something for each of them: a large one with a marking, gear, a visor, frames of every kind and a boxed cloak.
            await Click("_customButton");
            await Reach("make-frames");
            await Call("EditBody", (Action<BodyRigData>) (body =>
            {
                StudioBody.Resize(body, BodyRigRules.MaxCanvas);
                body.Parts[1].Mount = "WGGearMountPack";
                var fin = StudioBody.Add(body, 0, "Fin");
                body.Parts[fin].Pixels = (byte[]) body.Parts[0].Pixels.Clone();
                body.Parts[fin].WearAll(BodyRigWear.None);
                var patch = StudioBody.Add(body, 0, "Patch");
                (body.Parts[patch].Tint, body.Parts[patch].Pixels) = (BodyRigTint.None, (byte[]) body.Parts[0].Pixels.Clone());
                foreach (var name in new[] { "Wag", "Flick" })
                {
                    StudioBody.AddLoop(body, fin, name);
                }

                body.Animations.Add(new BodyRigAnimation { Frames = { new BodyRigFrame(), new BodyRigFrame() } });
                body.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Sit", Stays = true, Frames = { new BodyRigFrame() } });
                if (!body.Parts.Exists(part => part.Visor))
                    body.Parts[fin].Visor = true;

                var cloak = StudioBody.Anchor(body, BodyRigAnchorSlot.Neck, -1);
                cloak.Boxes[0] = new BodyRigBox(20, 20, 20, 20) { Stretch = BodyRigStretch.Drape };
            }));
            await Client.WaitPost(() =>
            {
                Invoke("EditBody", (Action<BodyRigData>) (body => StudioBody.Add(body, 0, "Blank")));
                Invoke("Answer", Tasks.FindIndex(task => !task.Blocks), true);
            });
            await Click("_addMarking");
            await Client.WaitPost(() => Invoke("SetMirror", true));
            await Call("PickAnchor", (BodyRigAnchorSlot.Neck, -1));
            await Reach(StudioTools.All.Select(tool => tool.Id).Where(id => id is not ("make-custom" or "make-frames" or "item-fit" or "item-carrier" or "item-draw" or "item-own")).ToArray());

            await Client.WaitPost(() => _window.PickPose(-1));
            await Call("PickAnchor", (BodyRigAnchorSlot.Undershirt, -1));
            await Call("ToggleGarmentFit");
            await Reach("item-fit", "item-carrier");

            await GenitalConsentTestHelpers.SetPlayerConsent(Pair, GenitalTestHelpers.MasterToggle);
            await Client.WaitPost(() => Invoke("RebuildDolls"));
            await RunTicks(5);
            await Call("PickAnchor", (BodyRigAnchorSlot.Penis, -1));
            await Reach("item-draw", "item-own");
            Assert.That(reached, Is.EquivalentTo(StudioTools.All.Select(tool => tool.Id)));
        }
        finally
        {
            await Client.WaitPost(() => controller.EditVisor = null);
            await GenitalConsentTestHelpers.SetPlayerConsent(Pair);
        }

        // The frame around what was found goes by itself.
        await Reach("depth");
        await Client.WaitPost(() => typeof(StudioHighlight).GetField("_shown", Private)!.SetValue(Value("_highlight"), 10f));
        await RunTicks(3);
        await Client.WaitAssertion(() => Assert.That(_window.Highlighted, Is.Null));

        // Each from a closed fold, on the body as it stands, and from another room.
        async Task Reach(params string[] ids)
        {
            foreach (var id in ids)
            {
                var body = Doc.Body;
                await Client.WaitPost(() =>
                {
                    ((List<StudioFold>) Value("_folds")!).ForEach(fold => fold.Open = false);
                    _window.PickPose(-1);
                    _window.SetRoom(StudioTools.Get(id).Room == StudioRoom.Check ? StudioRoom.Paint : StudioRoom.Check);
                    _window.GoToTool(StudioTools.Get(id));
                });
                await RunTicks(8);
                await Client.WaitAssertion(() =>
                {
                    var row = _window.ToolRows[id];
                    Assert.That(_window.Highlighted, Is.SameAs(row), $"{id} isn't pointed at, but {_window.Highlighted?.ToolTip ?? _window.Highlighted?.ToString()}.");
                    Assert.That(row.VisibleInTree, Is.True, id);
                    foreach (var scroll in Above(row).OfType<ScrollContainer>().Take(1))
                    {
                        var top = row.GlobalPosition.Y - scroll.GlobalPosition.Y;
                        Assert.That(top, Is.LessThan(scroll.Height), $"{id} is scrolled out of sight.");
                        Assert.That(top + row.Height, Is.Positive, $"{id} is scrolled out of sight.");
                    }

                    Assert.That(Doc.Body, Is.SameAs(body), $"Looking for {id} changed the body.");
                });
                reached.Add(id);
            }
        }
    }

    /// <summary>Whatever the character has and whatever is picked, each tool that is told of leads to something to point at.</summary>
    [Test]
    public async Task ToolsAlwaysPointAtSomething([Values] bool custom, [Values] bool marking)
    {
        if (custom)
            await Click("_customButton");

        await RunTicks(5);
        if (marking)
            await Click("_addMarking");

        await RunTicks(5);
        var pick = _window.Picked;
        Assert.That(pick.Kind == StudioPickKind.Marking, Is.EqualTo(marking));
        var body = Doc.Body;
        var lost = new List<string>();
        foreach (var tool in StudioTools.All)
        {
            foreach (var from in new[] { StudioRoom.Paint, StudioRoom.Check })
            {
                await Client.WaitAssertion(() =>
                {
                    if (!(bool) Invoke("Offers", tool)!)
                        return;

                    _window.Pick(pick);
                    _window.SetRoom(from);
                    typeof(CharacterStudioWindow).GetField("_revealed", Private)!.SetValue(_window, null);
                    _window.GoToTool(tool);
                    if (Value("_revealed") is not Control { VisibleInTree: true })
                        lost.Add($"{tool.Id} from {from}");

                    Assert.That(Doc.Body, Is.SameAs(body));
                });
            }
        }

        Assert.That(lost, Is.Empty, "They lead to nothing.");
    }

    /// <summary>The links from a tool to the one near it can go round, which must not hang the game.</summary>
    [Test]
    public async Task FindingFramesWithoutAnyEnds()
    {
        foreach (var id in new[] { "item-hide", "item-sight", "frames", "make-frames" })
        {
            await Client.WaitAssertion(() =>
            {
                _window.GoToTool(StudioTools.Get(id));
                Assert.That(Value("_revealed"), Is.SameAs(_window.ToolRows["make-custom"]), $"{id} needs a custom body first.");
                Assert.That(_window.Room, Is.EqualTo(StudioRoom.Build));
            });
        }

        // Frames are the body's, so the marking is let go of.
        await Click("_customButton");
        await RunTicks(5);
        await Click("_addMarking");
        await Client.WaitAssertion(() =>
        {
            _window.GoToTool(StudioTools.Get("make-frames"));
            Assert.That(Value("_revealed"), Is.SameAs(_window.ToolRows["make-frames"]));
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Body));
        });
    }

    /// <summary>What is done to an animation of the body isn't offered for a marking, whose own order is at once.</summary>
    [Test]
    public async Task MarkingsHaveTheirOwnFrameTools()
    {
        await Click("_customButton");
        await RunTicks(5);
        await Click("_addMarking");
        var key = Doc.Markings[0].Key;
        var art = new CustomMarkingArt { PingPong = true };
        art.AddFrame(0);
        art.AddFrame(0);
        Assert.That(art.Frames, Is.EqualTo(3));
        await Client.WaitPost(() => Doc.EditMarking(key, m => m with { Art = art }));
        await Pick(StudioPick.Body);
        await OpenRoom(StudioRoom.Animate);
        await OpenFolds();
        await Click("_newPose");
        await Click("_poseStays");
        string[] bodyRows = { "_dropRow", "_poseWalkRow", "_frameItems" };
        foreach (var row in bodyRows)
        {
            Assert.That(Control<Control>(row).Visible, Is.True, row);
        }

        Assert.That(Control<Control>("_markingOrder").Visible, Is.False);
        var fold = ((List<StudioFold>) Value("_folds")!).Single(f => f.Id == "animate");
        await Client.WaitAssertion(() =>
        {
            _window.Pick(StudioPick.Marking(key));
            foreach (var row in bodyRows.Append("_loopFollow").Append("_carryPanel"))
            {
                Assert.That(Control<Control>(row).Visible, Is.False, row);
            }

            Assert.That(Control<Control>("_markingOrder").Visible, Is.True, "It takes another look to be shown.");
            Assert.That(fold.Changed, Is.EqualTo(1), "Back and forth isn't counted.");
            _window.Pick(StudioPick.Body);
            Assert.That(Control<Control>("_markingOrder").Visible, Is.False);
            Assert.That(Control<Control>("_dropRow").Visible, Is.True);
        });
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Pose), Is.EqualTo(1));
    }

    /// <summary>The first press of Delete is about one entry, and doesn't count for the one that takes its place in the list.</summary>
    [Test]
    public async Task DeleteIsAboutOneEntry()
    {
        var system = CEntMan.System<CustomMarkingSystem>();
        for (var i = 0; i < 2; i++)
        {
            await Click("_addMarking");
            await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
            var key = Doc.Markings[i].Key;
            var name = $"Entry {i}";
            await Client.WaitPost(() => Doc.UpdateMarking(key, m => m with { Name = name }));
        }

        await Click("_saveButton");
        await WaitFor(() => Value("_saving") is false && Doc.Markings.All(m => !m.Unsaved), 1500);
        await RunTicks(5);
        var ids = Doc.Markings.Select(m => m.Entry!.Value.Id).ToArray();
        var delete = Control<WGWarnButton>("_deleteButton");
        var menu = Control<StudioMenu>("_libraryMenu");
        await Client.WaitPost(() =>
        {
            menu.Open();
            delete.ResetTime = TimeSpan.FromMinutes(5);
        });
        await RunTicks(3);
        var item = typeof(CharacterStudioWindow).GetProperty("SelectedItem", Private)!.GetValue(_window)!;
        var first = (int) item.GetType().GetProperty("Id")!.GetValue(item)!;
        await ClickControl(delete);
        await RunTicks(5);
        Assert.That(delete.IsArmed, Is.True);

        // It goes while the player still thinks about it.
        await Client.WaitPost(() => system.Delete(first));
        await WaitFor(() => system.Library!.All(entry => entry.Id != first));
        await RunTicks(3);
        Assert.That(delete.IsArmed, Is.False, "The next press deletes another one.");
        var left = ids.Single(id => id != first);
        Assert.That(system.Library!.Any(entry => entry.Id == left), Is.True);
        await Client.WaitPost(() =>
        {
            menu.Close();
            system.Delete(left);
        });
        await RunTicks(10);
    }

    /// <summary>The organs listed go by the part picked as it is after an edit, and by what was asked for after Show All.</summary>
    [Test]
    public async Task OrgansFollowThePart()
    {
        await Click("_customButton");
        await RunTicks(5);
        var tails = new int[2];
        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            for (var i = 0; i < tails.Length; i++)
            {
                tails[i] = StudioBody.Add(body, 0, $"Tail {i}");
                body.Parts[tails[i]].Pixels = (byte[]) body.Parts[0].Pixels.Clone();
                StudioBody.SetKind(body, tails[i], BodyRigKind.Tail);
            }
        }));
        await Pick(StudioPick.Part(tails[0]));
        await OpenRoom(StudioRoom.Build, StudioTab.Abilities);
        var place = Value("_organFilter");
        Assert.That(place, Is.Not.Null);

        // Its place goes to the other tail.
        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.SetKind(body, tails[0], BodyRigKind.None)));
        await OpenRoom(StudioRoom.Build, StudioTab.Abilities);
        Assert.That(Value("_organFilter"), Is.Null, "It lists what fits the other tail.");

        await Pick(StudioPick.Part(tails[1]));
        Assert.That(Value("_organFilter"), Is.EqualTo(place));
        await Client.WaitPost(() => typeof(CharacterStudioWindow).GetMethod("FilterOrgans", Private)!.Invoke(_window, new object[] { null }));
        Assert.That(Value("_organFilter"), Is.Null);
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.SetKind(body, tails[0], BodyRigKind.Tail)));
        Assert.That(Value("_organFilter"), Is.Null, "All were asked for.");
        await Pick(StudioPick.Part(0));
        await Pick(StudioPick.Part(tails[1]));
        Assert.That(Value("_organFilter"), Is.Not.Null, "Picking another part starts anew.");
    }

    /// <summary>A menu near the corner of the screen opens upward and is still all on it.</summary>
    [Test]
    public async Task MenusStayOnTheScreen()
    {
        StudioMenu menu = null;
        LayoutContainer place = null;
        await Client.WaitPost(() =>
        {
            menu = new StudioMenu("Corner") { SetSize = new Vector2(80, 30) };
            menu.Items.AddChild(new Control { MinSize = new Vector2(240, 160) });
            place = new LayoutContainer { SetSize = UiMan.WindowRoot.Size };
            place.AddChild(menu);
            LayoutContainer.SetPosition(menu, UiMan.WindowRoot.Size - new Vector2(90, 35));
            UiMan.WindowRoot.AddChild(place);
        });
        await RunTicks(3);
        await Client.WaitPost(() => menu!.Open());
        await RunTicks(3);
        await Client.WaitAssertion(() =>
        {
            var root = menu!.Root!;
            var end = menu.Items.GlobalPosition + menu.Items.Size;
            Assert.That(menu.IsOpen, Is.True);
            Assert.That(end.X, Is.LessThanOrEqualTo(root.Size.X), "It runs off to the right.");
            Assert.That(end.Y, Is.LessThanOrEqualTo(menu.GlobalPosition.Y), "It covers its button.");
            Assert.That(menu.Items.GlobalPosition.X, Is.GreaterThanOrEqualTo(0));
            menu.Close();
            place!.Orphan();
        });
    }

    /// <summary>The rooms' icons have the hues of the skin in use.</summary>
    [Test]
    public async Task RoomIconsFollowTheSkin()
    {
        await Client.WaitAssertion(() =>
        {
            var rooms = (Dictionary<StudioRoom, Button>) Value("_roomButtons")!;
            var hues = new List<Color>();
            foreach (var (room, button) in rooms)
            {
                var icon = Descendants(button).OfType<Label>().Single(label => label.StyleClasses.Any(style => style.StartsWith("Hue")));
                Assert.That(icon.FontColorOverride, Is.Null, room.ToString());
                Assert.That(icon.TryGetStyleProperty(Label.StylePropertyFontColor, out Color hue), Is.True);
                hues.Add(hue);
            }

            Assert.That(hues, Is.Unique);
            Assert.That(WolfgateSkins.All.Any(skin => hues.All(hue => skin.Spectrum.Contains(hue))), Is.True, "They are of no skin.");
        });
    }

    /// <summary>A tool says its old name in its tooltip, under what it says there anyway.</summary>
    [Test]
    public async Task OldNamesAreInTooltips()
    {
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            foreach (var (id, control, says) in new[]
                     {
                         ("standing-spot", (Control) Value("_frameSpot")!, "Frame, Frame X, Frame Y"),
                         ("kind", Control<Control>("_kind"), "Kind"),
                         ("item-angle", Control<SpinBox>("_anchorTurn").LineEditControl, null),
                         ("wear", Control<Control>("_wearButton"), "Save and Wear"),
                     })
            {
                var tool = StudioTools.Get(id);
                var text = CharacterStudioWindow.TipText(tool, _window.ToolRows[id], control);
                Assert.That(text, Is.Not.Empty.And.Not.Contain("wg-"), id);
                Assert.That(control.TooltipSupplier, Is.Not.Null, id);
                if (says == null)
                    Assert.That(text, Is.EqualTo(Loc.GetString("wg-character-studio-anchor-turn-tooltip")));
                else
                    Assert.That(text, Does.EndWith(Loc.GetString("wg-studio-tool-was", ("name", says))));
            }
        });
    }

    /// <summary>The tooltip of Find a Tool makes way for what is typed and for what that finds.</summary>
    [Test]
    public async Task FindIsNotCovered()
    {
        await Client.WaitAssertion(() =>
        {
            var find = Control<LineEdit>("_find");
            Assert.That(find.TooltipSupplier!(find), Is.Not.Null);
            find.Text = "tail";
            Invoke("ListFinds");
            Assert.That(Control<Popup>("_finds").Visible, Is.True);
            Assert.That(find.TooltipSupplier!(find), Is.Null, "It would hide what is typed.");
            find.Text = string.Empty;
            Invoke("ListFinds");
            Assert.That(find.TooltipSupplier!(find), Is.Not.Null);
        });
    }

    /// <summary>Shift and a number open the rooms, and the keys of before still lead to what they are for.</summary>
    [Test]
    public async Task ShortcutsOpenRooms()
    {
        await Click("_customButton");
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            foreach (var room in Enum.GetValues<StudioRoom>())
            {
                Assert.That(Invoke("Shortcut", (Keyboard.Key) ((int) Keyboard.Key.Num1 + (int) room), true), Is.True);
                Assert.That(_window.Room, Is.EqualTo(room));
                Assert.That(((Dictionary<StudioRoom, Button>) Value("_roomButtons")!)[room].Pressed, Is.True, "The rail says so.");
            }

            Invoke("Shortcut", Keyboard.Key.Num6, true);
            Assert.That((_window.Room, _window.Tab, Value("_mode")), Is.EqualTo((StudioRoom.Build, StudioTab.Abilities, (object) StudioMode.Organs)));
            Invoke("Shortcut", Keyboard.Key.E, false);
            Assert.That((_window.Room, Value("_mode")), Is.EqualTo((StudioRoom.Paint, (object) StudioMode.Draw)));
            Invoke("Shortcut", Keyboard.Key.M, false);
            Assert.That(Control<CheckBox>("_symmetry").Pressed, Is.True);
            Invoke("Shortcut", Keyboard.Key.T, false);
            Assert.That((_window.Room, Value("_movementOpen")), Is.EqualTo((StudioRoom.Animate, (object) true)));
            Invoke("Shortcut", Keyboard.Key.T, false);
            Assert.That(Value("_movementOpen"), Is.False);
        });

        // Space plays the walk in the room that it is drawn in too.
        await RunTicks(3);
        await Click("_makeMotion");
        await Client.WaitAssertion(() =>
        {
            Assert.That(_window.Room, Is.EqualTo(StudioRoom.Animate));
            _window.SetRoom(StudioRoom.Paint);
            Assert.That(Control<Control>("_frameRow").VisibleInTree, Is.True);
            Invoke("Shortcut", Keyboard.Key.Space, false);
            Assert.That(Value("_playingMotion"), Is.True);
            _window.SetRoom(StudioRoom.Build);
            Assert.That((Value("_playingMotion"), Value("_pose")), Is.EqualTo(((object) false, (object) -1)), "Build is about how the body stands.");
        });
    }

    /// <summary>The fine settings stay open or closed as they were left, and say how many of them were changed.</summary>
    [Test]
    public async Task FoldsAreRemembered()
    {
        await Click("_customButton");
        await OpenRoom(StudioRoom.Dress, StudioTab.Items);
        StudioFold Fold(string id) => ((List<StudioFold>) Value("_folds")!).Single(fold => fold.Id == id);
        Assert.That(Fold("items").VisibleInTree, Is.True);
        Assert.That(Fold("clothes").VisibleInTree, Is.False, "It is another tab's.");
        Assert.That((Fold("items").Open, Fold("items").Changed), Is.EqualTo((false, 0)));
        await ClickControl(Fold("items").Children.OfType<Button>().First());
        Assert.That(Fold("items").Open, Is.True);
        Assert.That(Client.CfgMan.GetCVar(CharacterStudioCVars.OpenFolds), Is.EqualTo("items"));

        await Call("PickAnchor", (BodyRigAnchorSlot.Head, -1));
        await Call("ScaleAnchor", 150);
        Assert.That(Fold("items").Changed, Is.EqualTo(1));
        await Click("_anchorHides");
        Assert.That(Fold("items").Changed, Is.EqualTo(2));
        await Click("_anchorReset");
        Assert.That(Fold("items").Changed, Is.Zero, "It is where the game has it.");

        await Client.WaitPost(() =>
        {
            CloseStudio(_window);
            _window = Open();
        });
        Assert.That((Fold("items").Open, Fold("paint").Open), Is.EqualTo((true, false)));

        await Click("_addMarking");
        await RunTicks(3);
        Assert.That(Fold("paint").VisibleInTree, Is.True);
        Assert.That(Fold("paint").Changed, Is.Zero, "Nothing is changed on a new marking.");
    }

    /// <summary>The dolls wear their outfit in the rooms that are about clothes, and elsewhere once told to.</summary>
    [Test]
    public async Task DollsDressForTheRoom()
    {
        await Click("_customButton");
        foreach (var (room, dressed) in new[]
                 {
                     (StudioRoom.Paint, false), (StudioRoom.Dress, true), (StudioRoom.Animate, false), (StudioRoom.Check, true), (StudioRoom.Build, false),
                 })
        {
            await OpenRoom(room);
            await AssertDressed(dressed, room);
        }

        await Click("_dressed");
        await RunTicks(2);
        await AssertDressed(true, StudioRoom.Build);
        await OpenRoom(StudioRoom.Animate);
        await AssertDressed(true, StudioRoom.Animate);

        async Task AssertDressed(bool dressed, StudioRoom room)
        {
            await Client.WaitAssertion(() =>
            {
                var worn = CEntMan.System<InventorySystem>().TryGetSlotEntity(Dolls[0]!.Value, "jumpsuit", out _);
                Assert.That(worn, Is.EqualTo(dressed), room.ToString());
            });
        }
    }

    /// <summary>Saving one thing after another waits out the server's cooldowns instead of failing on them.</summary>
    [Test]
    public async Task SavesOneAfterAnother()
    {
        for (var i = 0; i < 2; i++)
        {
            await Click("_addMarking");
            await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        }

        Assert.That(Doc.Markings, Has.Count.EqualTo(2));
        await Client.WaitPost(() => _window.Save(true, false));
        for (var i = 0; i < 60 && Doc.Markings.Any(m => m.Unsaved); i++)
        {
            await RunTicks(5);
            await Task.Delay(50);
        }

        Assert.That(Doc.Markings.Any(m => m.Unsaved), Is.False, Control<StudioText>("_status").Text);
        await RunTicks(5);
        // Both are drawn alike, so the character wears the one drawing once.
        Assert.That(_profile.CustomMarkings, Has.Count.EqualTo(1));
        Assert.That(_profile.BodyRig, Is.Null, "Drawing markings alone leaves the species' body.");
    }

    /// <summary>Once the creator moved on to another character, saving no longer puts anything on one.</summary>
    [Test]
    public async Task ReleasedSavesToTheLibraryOnly()
    {
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() => _window.Release());
        Assert.That(Control<Button>("_wearButton").Disabled, Is.True);
        await Click("_saveButton");
        await WaitFor(() => !Doc.Markings[0].Unsaved);
        Assert.That(Doc.Markings[0].Entry, Is.Not.Null, Control<StudioText>("_status").Text);
        Assert.That(_profile.CustomMarkings, Is.Empty);
    }

    /// <summary>
    /// A body saved for one character is the one another character goes on with, and is listed there while shared;
    /// what is saved new once the creator moved on is every character's.
    /// </summary>
    [Test]
    public async Task BodiesOfOtherCharactersAreReached()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Client.WaitPost(() =>
        {
            CloseStudio(_window);
            _window = Open(0);
        });
        await RunTicks(10);
        await Click("_customButton");
        await Client.WaitPost(() => _window.Save(true, false));
        await WaitFor(() => !Doc.BodyUnsaved && Value("_saving") is false, 400);
        var first = Doc.BodyEntry;
        Assert.That(first, Is.Not.Zero, Control<StudioText>("_status").Text);
        Assume.That(bodies.Library!.Single(e => e.Id == first).Slot, Is.Zero, "The test player has no character in slot 0.");

        await Client.WaitPost(() =>
        {
            CloseStudio(_window);
            _window = Open(1);
        });
        await WaitFor(() => Doc.BodyEntry != 0, 200);
        Assert.That(Doc.BodyEntry, Is.EqualTo(first), "Saving would make a copy rather than go over it.");

        await Client.WaitPost(() => bodies.Publish(first, true));
        await WaitFor(() => bodies.Library!.Single(e => e.Id == first).Published, 200);
        Assert.That(bodies.Library!.Single(e => e.Id == first).ListedFor(1), Is.True, "Shared, it can be stopped from here.");
        await Client.WaitPost(() => bodies.Publish(first, false));

        await Client.WaitPost(() => _window.Release());
        await Click("_saveNewButton");
        // The first save's cooldown may still be running; the studio waits it out on real time and tries again.
        await WaitForSeconds(() => Value("_saving") is false && Doc.BodyEntry != first, 15);
        Assert.That(Doc.BodyEntry, Is.Not.EqualTo(first), Control<StudioText>("_status").Text);
        var copy = bodies.Library!.SingleOrDefault(e => e.Id == Doc.BodyEntry);
        Assert.That(copy, Is.Not.Null, Control<StudioText>("_status").Text);
        Assert.That(copy!.Slot, Is.Null, "Saved after moving on, it is for every character.");

        await Client.WaitPost(() =>
        {
            bodies.Delete(first);
            bodies.Delete(copy.Id);
        });
        await RunTicks(10);
    }

    private async Task AssertStatus(string loc)
    {
        await Client.WaitAssertion(() => Assert.That(Control<StudioText>("_status").Text, Is.EqualTo(Loc.GetString(loc))));
    }

    /// <summary>A body that the server doesn't have neither holds up what is made in its place, nor comes off unasked.</summary>
    [Test]
    public async Task MissingBodiesHoldUpNothing()
    {
        var lost = new string('e', BodyRigRules.HashLength);
        await Client.WaitPost(() =>
        {
            CloseStudio(_window);
            _profile = _profile.WithBodyRig(lost);
            _window = Open();
        });
        Assert.That(Value("_loading"), Is.Not.Null);
        await WaitFor(() => Value("_loading") == null);
        await RunTicks(5);
        await AssertStatus("wg-body-rig-error-missing");

        await Click("_wearButton");
        await RunTicks(5);
        Assert.That(_profile.BodyRig, Is.EqualTo(lost), "It was taken off, though nobody chose so.");

        await Click("_customButton");
        await Click("_wearButton");
        await WaitFor(() => !Doc.BodyUnsaved && Value("_saving") is false, 400);
        Assert.That(_profile.BodyRig, Is.EqualTo(Doc.BodyHash).And.Not.EqualTo(lost), Control<StudioText>("_status").Text);
        await AssertStatus("wg-character-studio-worn");
        await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Delete(Doc.BodyEntry));
        await RunTicks(10);
    }

    /// <summary>What is put on only once the server has it isn't said to be worn when the creator has moved on meanwhile.</summary>
    [Test]
    public async Task LeftBehindIsNotWorn()
    {
        await Click("_customButton");
        await Client.WaitPost(() =>
        {
            _window.Save(true, false);
            _window.Release();
        });
        await WaitFor(() => Value("_saving") is false, 400);
        Assert.That(_profile.BodyRig, Is.Null);
        await AssertStatus("wg-character-studio-saved");
        await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Delete(Doc.BodyEntry));
        await RunTicks(10);
    }

    /// <summary>Switching fits is reversible, and drawing a garment twice reopens the same layer.</summary>
    [Test]
    public async Task UnderwearTools()
    {
        await Click("_customButton");
        await OpenRoom(StudioRoom.Dress, StudioTab.Items);
        await OpenFolds();
        await Call("PickAnchor", (BodyRigAnchorSlot.Bottoms, -1));
        await Click("_fitGarment");
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Bottoms)?.Part, Is.GreaterThanOrEqualTo(0));
        Assert.That(Control<CheckBox>("_fitGarment").Pressed, Is.True);
        Assert.That(Control<OptionButton>("_anchorPart").VisibleInTree, Is.True);
        await Click("_fitGarment");
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Bottoms), Is.Null);
        await Client.WaitAssertion(() =>
        {
            _window.OpenGarment(UnderwearSlot.Socks);
            _window.OpenGarment(UnderwearSlot.Socks);
            Assert.That(Doc.Markings, Has.Count.EqualTo(1));
            Assert.That(Doc.Markings[0].Placement, Is.EqualTo(CustomMarkingPlacement.UndergarmentSocks));
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Marking(Doc.Markings[0].Key)));
        });
    }

    /// <summary>With as many markings on as allowed, each underwear slot still takes a drawing and nothing else does.</summary>
    [Test]
    public async Task UnderwearFitsBesideAFullCharacter()
    {
        var max = Client.CfgMan.GetCVar(CustomMarkingCVars.MaxWorn);
        await Client.WaitAssertion(() =>
        {
            CloseStudio(_window);
            _profile = _profile.WithCustomMarkings(Enumerable.Range(0, max)
                .Select(i => new CustomMarking(i.ToString("x64"), CustomMarkingPlacement.Skin)));
            _window = Open();
            Assert.That(Doc.Markings, Has.Count.EqualTo(max));

            _window.OpenGarment(UnderwearSlot.Top);
            _window.OpenGarment(UnderwearSlot.Socks);
            Assert.That(Doc.Markings, Has.Count.EqualTo(max + 2));
            Assert.That(Control<BaseButton>("_addMarking").Disabled, Is.True);
            Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);
            var heading = Loc.GetString("wg-character-studio-markings", ("count", max), ("max", max));
            Assert.That(Descendants(Control<StudioLayerTree>("_tree")).OfType<Label>().Select(label => label.Text), Does.Contain(heading));

            // Moved to the skin, the last one is one too many once something is drawn in it. Until then it isn't saved.
            Doc.EditMarking(Doc.Markings[^1].Key, m => m with { Placement = CustomMarkingPlacement.Skin });
            Invoke("AfterEdit");
            Assert.That(Control<StudioText>("_errorText").Text, Is.Empty);
            var art = new CustomMarkingArt();
            art.SetPixel(0, 0, 10, 10, new SixLabors.ImageSharp.PixelFormats.Rgba32(255, 0, 0, 255));
            Doc.EditMarking(Doc.Markings[^1].Key, m => m with { Art = art });
            Invoke("AfterEdit");
            Assert.That(Control<StudioText>("_errorText").Text,
                Is.EqualTo(Loc.GetString("wg-character-studio-error-worn", ("max", max))));
        });
    }

    /// <summary>The underwear box takes underwear off the dolls and the canvas, but not the garment worked on, and saves nothing.</summary>
    [Test]
    public async Task UnderwearHides()
    {
        await Client.WaitPost(() =>
        {
            var designs = Client.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>().EnumeratePrototypes<MarkingPrototype>().Where(design => design.SpeciesRestrictions?.Contains("Human") != false).ToList();
            _profile = _profile.WithCharacterAppearance(_profile.Appearance.WithMarkings(new List<Marking>
            {
                designs.First(design => design.MarkingCategory == MarkingCategories.UndergarmentTop).AsMarking(),
                designs.First(design => design.MarkingCategory == MarkingCategories.UndergarmentBottom).AsMarking(),
            }));
            Invoke("RebuildDolls");
        });
        await Click("_customButton");
        await RunTicks(10);
        await AssertWorn(true, true);

        await Click("_underwear");
        await RunTicks(10);
        await AssertWorn(false, false);
        Assert.That(_profile.HiddenUnderwear, Is.EqualTo(UnderwearSlot.None), "It changed the character.");

        // Fitting a garment puts it back on, and only it.
        await Client.WaitPost(() =>
        {
            _window.SetMode(StudioMode.Anchors);
            Invoke("PickAnchor", (BodyRigAnchorSlot.Bottoms, -1));
        });
        await RunTicks(10);
        await AssertWorn(false, true);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Draw));
        await RunTicks(10);
        await AssertWorn(false, false);

        // Hidden in one room it is hidden in all, and the Show menu has the box in each.
        await Call("PickAnchor", (BodyRigAnchorSlot.Head, -1));
        foreach (var room in Enum.GetValues<StudioRoom>())
        {
            await OpenRoom(room);
            await RunTicks(5);
            await AssertWorn(false, false);
            await Client.WaitAssertion(() =>
            {
                Control<StudioMenu>("_showMenu").Open();
                Assert.That(Control<CheckBox>("_showUnderwear").VisibleInTree, Is.True, $"{room}");
                Assert.That(Control<CheckBox>("_showUnderwear").Pressed, Is.False);
                Control<StudioMenu>("_showMenu").Close();
            });
        }

        await Client.WaitPost(() => Invoke("ShowUnderwear", true));
        await RunTicks(10);
        Assert.That((Control<CheckBox>("_underwear").Pressed, Control<CheckBox>("_showUnderwear").Pressed), Is.EqualTo((true, true)), "They are one switch.");
        await AssertWorn(true, true);

        // The box shows whole in its room.
        await OpenRoom(StudioRoom.Dress);
        await Client.WaitAssertion(() =>
        {
            var box = Control<BaseButton>("_underwear");
            Assert.That(box.VisibleInTree, Is.True);
            Assert.That(box.GlobalPosition.X + box.Width, Is.LessThanOrEqualTo(_window.GlobalPosition.X + _window.Width), "The row is clipped.");
        });

        async Task AssertWorn(bool top, bool bottom)
        {
            await Client.WaitAssertion(() =>
            {
                foreach (var doll in Dolls.Append((EntityUid?) Value("_body")))
                {
                    var worn = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll!.Value).MarkingSet.Markings;
                    Assert.That(worn[MarkingCategories.UndergarmentTop].All(marking => marking.Visible == top), Is.True, "top");
                    Assert.That(worn[MarkingCategories.UndergarmentBottom].All(marking => marking.Visible == bottom), Is.True, "bottom");
                }
            });
        }
    }

    /// <summary>Anchors stay within the canvas, however far off they are typed, so that the draft can be opened again.</summary>
    [Test]
    public async Task TypedNumbersStayInBounds()
    {
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            _window.SetMode(StudioMode.Anchors);
            foreach (var field in new[] { "_anchorX", "_anchorY" })
            {
                Control<SpinBox>(field).Value = BodyRigRules.MaxCanvas;
                Control<SpinBox>(field).Value = -BodyRigRules.MaxCanvas - 1;
            }

            var anchor = Doc.Body!.Anchors.Single();
            Assert.That((anchor.X[0], anchor.Y[0]), Is.EqualTo((Doc.Body.Canvas, Doc.Body.Canvas)));

            _window.SetMode(StudioMode.Draw);
            _window.Pick(StudioPick.Part(1));
            var order = Doc.Body.Parts[1].Order[0];
            var box = ((SpinBox[]) Value("_order")!)[0];
            foreach (var value in new[] { -1, 256, 1000 })
            {
                box.Value = value;
            }

            Assert.That(Doc.Body.Parts[1].Order[0], Is.EqualTo(order));
            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(Doc.Body), BodyRigRules.Limits.Default), Is.Null);
            Assert.That(StudioDraft.Decode(StudioDraft.Of(Doc, "").Encode())?.Body, Is.Not.Null);
        });
    }

    /// <summary>A drawing taken back to what it was before it was saved isn't saved as it is, and is open only once.</summary>
    [Test]
    public async Task UndoneSavesAreUnsaved()
    {
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Name = "Undone" }));
        await Click("_saveButton");
        await WaitFor(() => Value("_saving") is false && !Doc.Markings[0].Unsaved, 400);
        var entry = Doc.Markings[0].Entry!.Value;
        await Client.WaitAssertion(() =>
        {
            // Drawn on, and saved over what it was.
            var key = Doc.Markings[0].Key;
            var later = entry with { Hash = new string('a', CustomMarkingRules.HashLength) };
            var art = Doc.Markings[0].Art!.Clone();
            Doc.EditMarking(key, m => m with { Art = art, Hash = later.Hash });
            Doc.UpdateMarking(key, m => m with { Entry = later });
            Assert.That(Doc.Markings[0].Unsaved, Is.False);
            Doc.Undo();
            Assert.That(Doc.Markings[0].Hash, Is.EqualTo(entry.Hash));
            Assert.That(Doc.Markings[0].Unsaved, Is.True, "The library has the later drawing.");
            Doc.UpdateMarking(key, m => m with { Entry = entry });

            // Drawn on since, it is open all the same.
            Doc.EditMarking(key, m => m with { Art = art, Hash = null, Worn = null });
            _window.OpenMarking(entry, art, "Again");
            Assert.That(Doc.Markings, Has.Count.EqualTo(1));
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Marking(key)));
        });
        await Client.WaitPost(() => CEntMan.System<CustomMarkingSystem>().Delete(entry.Id));
        await RunTicks(10);
    }

    /// <summary>A body saved as new leaves the one it was opened from in the library as it was.</summary>
    [Test]
    public async Task SavesAsNew()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await Client.WaitPost(() => Doc.BodyName = "Kept");
        await Click("_saveButton");
        await WaitFor(() => Value("_saving") is false, 400);
        var (first, hash) = (Doc.BodyEntry, Doc.BodyHash);
        Assert.That(first, Is.Not.Zero, Control<StudioText>("_status").Text);

        await Client.WaitPost(() =>
        {
            Doc.EditBody(body => body.Parts[1].Name = "Changed");
            Control<StudioMenu>("_saveMenu").Open();
            Press(Control<Button>("_saveNewButton"));
            Assert.That(Control<StudioMenu>("_saveMenu").IsOpen, Is.False, "What was picked closes its menu.");
        });
        await WaitFor(() => Value("_saving") is false && Doc.BodyEntry != first, 1500);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Doc.BodyEntry, Is.Not.EqualTo(first).And.Not.Zero, Control<StudioText>("_status").Text);
            Assert.That(Doc.BodyUnsaved, Is.False);
            var kept = bodies.Library!.Single(entry => entry.Id == first);
            var made = bodies.Library!.Single(entry => entry.Id == Doc.BodyEntry);
            Assert.That((kept.Name, kept.Hash), Is.EqualTo(("Kept", hash)));
            Assert.That(made.Name, Is.Not.EqualTo("Kept"));
            Assert.That(made.Hash, Is.EqualTo(Doc.BodyHash).And.Not.EqualTo(hash));
            bodies.Delete(first);
            bodies.Delete(Doc.BodyEntry);
        });
        await RunTicks(10);
    }

    /// <summary>A copy that the server refuses doesn't rename what it was to be a copy of.</summary>
    [Test]
    public async Task RefusedCopiesRenameNothing()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        var limit = Server.CfgMan.GetCVar(BodyRigCVars.LibraryLimit);
        await Click("_customButton");
        await Client.WaitPost(() => Doc.BodyName = "Copied");
        await Click("_saveButton");
        await WaitFor(() => Value("_saving") is false, 400);
        Assert.That(Doc.BodyEntry, Is.Not.Zero, Control<StudioText>("_status").Text);
        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(BodyRigCVars.LibraryLimit, 1));
            await RunTicks(5);
            await Client.WaitPost(() =>
            {
                Control<StudioMenu>("_saveMenu").Open();
                Press(Control<Button>("_saveNewButton"));
            });
            await WaitFor(() => Value("_saving") is false, 1500);
            Assert.That(Doc.BodyName, Is.EqualTo("Copied"));
            Assert.That(Doc.BodyUnsaved, Is.False);
            await AssertStatus("wg-body-rig-error-full");
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(BodyRigCVars.LibraryLimit, limit));
            await Client.WaitPost(() => bodies.Delete(Doc.BodyEntry));
            await RunTicks(10);
        }
    }

    /// <summary>A marking put on in the creator while it is open here is swapped for what it is saved as.</summary>
    [Test]
    public async Task SavesWhatWasPutOnSince()
    {
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Click("_saveButton");
        await WaitFor(() => Value("_saving") is false && !Doc.Markings[0].Unsaved, 400);
        var entry = Doc.Markings[0].Entry!.Value;
        await Client.WaitPost(() =>
        {
            _profile = _profile.WithCustomMarkings(new List<CustomMarking> { new(entry.Hash, entry.Placement) });
            Doc.EditMarking(Doc.Markings[0].Key, m => m with { Placement = CustomMarkingPlacement.Front });
            _window.Save(true, false);
        });
        await WaitFor(() => Value("_saving") is false, 1500);
        Assert.That(_profile.CustomMarkings, Is.EqualTo(new[] { new CustomMarking(entry.Hash, CustomMarkingPlacement.Front) }));
        await Client.WaitPost(() => CEntMan.System<CustomMarkingSystem>().Delete(entry.Id));
        await RunTicks(10);
    }

    /// <summary>A save that is refused goes to the part at fault, and errors give this server's limits.</summary>
    [Test]
    public async Task RefusedSavesGoToTheFault()
    {
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            var torso = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
            Doc.EditBody(body =>
            {
                body.Parts[torso].Tint = BodyRigTint.Skin;
                for (var i = 0; i < 3; i++)
                {
                    var tail = StudioBody.Add(body, torso, $"Tail {i}");
                    Assert.That(body.Parts[tail].Tint, Is.EqualTo(BodyRigTint.Skin), "A new part is of the skin it grows out of.");
                    body.Parts[tail].Pixels = (byte[]) body.Parts[torso].Pixels.Clone();
                    StudioBody.SetKind(body, tail, BodyRigKind.Tail);
                    StudioBody.SetAbility(body, tail, BodyRigAbility.Holds, true);
                }
            });
            _window.Pick(StudioPick.Body);
            _window.Save(false, false);
            Assert.That(Value("_saving"), Is.False);
            Assert.That(_window.Picked, Is.EqualTo(StudioPick.Part(Doc.Body!.Parts.Count - 1)));
            Assert.That(Control<StudioText>("_status").Text, Does.Contain("Tail 2").And.Contain("4"));
            Assert.That(Control<RichTextLabel>("_summary").GetMessage(), Does.Contain($"{Doc.Body.Parts.Count} of 24"));

            var bodies = CEntMan.System<ClientBodyRigSystem>();
            foreach (var error in new[] { "parts", "holders", "segments", "movers", "budget", "crowded", "small", "small-core",
                         "small-frame", "total-frames", "total-loop-frames", "loop-sheets", "small-loop", "redrawn" })
            {
                Assert.That(bodies.ErrorText($"wg-body-rig-error-{error}"), Does.Not.Contain("{").And.Not.Contain("wg-body-rig"), error);
            }

            // Only the server finds a body too large, and its answer carries the size.
            Assert.That(bodies.ErrorText(new BodyRigSaveResultEvent(0, null, "wg-body-rig-error-size", 900 * 1024)),
                Does.Contain("900").And.Not.Contain("{").And.Not.Contain("wg-body-rig"));
        });
    }

    /// <summary>A part fades as a marking does, in the frames that draw it again too, and a drag of the slider is one step.</summary>
    [Test]
    public async Task PartsFade()
    {
        await Click("_customButton");
        var part = Doc.Body!.Parts.FindIndex(p => Opaque(p) > 0);
        var before = Doc.Body.Parts[part].Pixels;
        var solid = Enumerable.Range(0, before.Length / 4).First(i => before[i * 4 + 3] == 255) * 4 + 3;
        await Client.WaitPost(() => Doc.EditBody(body => body.Animations.Add(new BodyRigAnimation
        {
            Frames = { new BodyRigFrame { Parts = { new BodyRigFramePart { Part = part, Pixels = body.Parts[part].Pixels } } } },
        })));
        await OpenRoom(StudioRoom.Paint);
        await OpenFolds();
        await Pick(StudioPick.Part(part));

        var slider = Descendants(_window).OfType<Slider>().Single(control => control.Name == "LayerFade");
        Assert.That(slider.VisibleInTree, Is.True);
        await Client.WaitPost(() =>
        {
            foreach (var percent in new[] { 80, 40 })
            {
                slider.Value = percent;
                Invoke("FlushFade");
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(Doc.Body!.Parts[part].Pixels[solid], Is.EqualTo(102));
            Assert.That(Doc.Body.Frames(BodyRigTrigger.Walk)![0].Get(part)!.Pixels![solid], Is.EqualTo(102), "the frame is faded too");
            Assert.That(before[solid], Is.EqualTo(255), "the art it was faded from is left as it was");
        });

        // The slider says how opaque the part is, so after another edit and another pick it is where it was left, and
        // can go back up.
        await Client.WaitPost(() => Doc.EditBody(_ => { }));
        await Pick(StudioPick.Body);
        await Pick(StudioPick.Part(part));
        Assert.That(slider.Value, Is.EqualTo(40));
        await Client.WaitPost(() =>
        {
            slider.Value = 100;
            Invoke("FlushFade");
        });
        Assert.That(Doc.Body!.Parts[part].Pixels[solid], Is.EqualTo(255));

        await Client.WaitPost(() =>
        {
            Doc.Undo();
            Doc.Undo();
            Doc.Undo();
        });
        Assert.That(Doc.Body!.Parts[part].Pixels, Is.SameAs(before), "each fading of a part is one step");
    }

    /// <summary>A part has a colour of its own on the dolls too, and colours picked in a row are one step.</summary>
    [Test]
    public async Task PartsHaveTheirOwnColour()
    {
        await Click("_customButton");
        await Pick(StudioPick.Part(0));
        Assert.That(Control<Control>("_tintColourRow").VisibleInTree, Is.False);
        await Client.WaitPost(() => Doc.EditBody(body => body.Parts[0].Tint = BodyRigTint.Custom));
        await Pick(StudioPick.Part(0));
        Assert.That(Control<Control>("_tintColourRow").VisibleInTree, Is.True);

        var picker = Control<WolfgateColorPicker>("_tintColour");
        await Client.WaitPost(() =>
        {
            foreach (var colour in new[] { Color.Lime, Color.Blue, Color.Red })
            {
                picker.OnColorChanged!.Invoke(colour);
                Invoke("FlushColour");
            }
        });

        Assert.That(Doc.Body!.Parts[0].Colour, Is.EqualTo(0xFF0000));
        Assert.That(picker.Color, Is.EqualTo(Color.Red));
        Assert.That(Control<CustomMarkingCanvas>("_canvas").ArtTint, Is.EqualTo(Color.Red));

        // The dolls are drawn with it: no green is left in what only this part shows.
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await WaitFor(() => Value("_localBody") == Doc.Body);
        await Client.WaitAssertion(() =>
        {
            var alone = Doc.Body!.Clone();
            alone.Parts.RemoveRange(1, alone.Parts.Count - 1);
            alone.Anchors.Clear();
            alone.Animations.Clear();
            alone.Parts[0].Parent = -1;
            var before = BodyRigRules.Tint(alone, Color.White, Color.White).Parts[0].Pixels;
            Assert.That(Enumerable.Range(0, before.Length / 4).All(i => before[i * 4 + 1] == 0));
            Assert.That(Enumerable.Range(0, before.Length / 4).Any(i => before[i * 4] > 0));
            Assert.That(bodies.TryGetVariant((string) Value("_localKey")!, ulong.MaxValue, Color.White, Color.White, out var variant));
            Assert.That(variant!.Rig.Parts[0].Pixels.Where((_, i) => i % 4 == 1), Has.All.Zero);
        });

        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts[0].Colour, Is.EqualTo(BodyRigRules.White));
        Assert.That(Doc.Body.Parts[0].Tint, Is.EqualTo(BodyRigTint.Custom));
        await Click("_redoButton");
        Assert.That(Doc.Body!.Parts[0].Colour, Is.EqualTo(0xFF0000));

        // One dragged about is taken after a moment, or at once by whatever else is done.
        await Client.WaitPost(() => picker.OnColorChanged!.Invoke(Color.Lime));
        await Pick(StudioPick.Body);
        Assert.That(Doc.Body!.Parts[0].Colour, Is.EqualTo(0x00FF00));
        Assert.That(StudioBody.Add(StudioDocument.Copy(Doc.Body), 0, "Part"), Is.EqualTo(Doc.Body.Parts.Count));
        var kept = StudioBody.Extract(Doc.Body, 0);
        Assert.That(kept.Parts[0].Colour, Is.EqualTo(0x00FF00), "A part takes its colour along.");
    }

    /// <summary>Saving the creator loads its character again, which the studio open on it outlives; another character doesn't keep it.</summary>
    [Test]
    public async Task StudioOutlivesTheCreatorsSave()
    {
        await Client.WaitAssertion(() =>
        {
            var controller = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<CharacterStudioUIController>();
            controller.OpenBody(() => _profile, _ => { }, _ => { }, 0);
            Assert.That(controller.IsOn(0), Is.True);
            Assert.That(controller.IsOn(1), Is.False);
            Assert.That(controller.IsOn(null), Is.False);
            controller.Studio!.Release();
            Assert.That(controller.IsOn(0), Is.False);
            controller.Close();
            Assert.That(controller.Studio, Is.Null);
        });
    }

    /// <summary>Whatever the species, a new custom body is what the character looked like, and nothing is left to do on it.</summary>
    [Test]
    public async Task TemplateKeepsLooks()
    {
        var limits = CEntMan.System<ClientBodyRigSystem>().Limits;
        var eyed = 0;
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in Client.ProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart))
                {
                    _profile = HumanoidCharacterProfile.DefaultWithSpecies(species.ID);
                    var body = (BodyRigData) Invoke("MakeTemplate");
                    Assert.That(body, Is.Not.Null, $"{species.ID} has no body to start from.");
                    if (body == null)
                        continue;

                    var tasks = StudioChecklist.Of(body, limits)
                        .ConvertAll(task => $"{task.Loc} on {(task.Part < 0 ? "the body" : body.Parts[task.Part].Name)}");
                    Assert.That(tasks, Is.Empty, $"{species.ID}: a new body has something left to do.");
                    Assert.That(BodyRigRules.Validate(StudioDocument.Copy(body), limits), Is.Null, species.ID);
                    if (EyesLayer(species.ID) is not { } eyes)
                        continue;

                    eyed++;
                    var part = body.Parts.Find(p => p.Tint == BodyRigTint.Eyes);
                    Assert.That(part, Is.Not.Null, $"{species.ID}: the eyes ({eyes}) are gone.");
                    Assert.That(part == null || Opaque(part) > 0, Is.True, $"{species.ID}: the eyes ({eyes}) are blank.");
                    Assert.That(part == null || part.Wears.All(wear => wear == BodyRigWear.Under), Is.True,
                        $"{species.ID}: clothing isn't drawn over the eyes.");
                }
            });
        });
        Assert.That(eyed, Is.GreaterThan(5), "Hardly a species has eyes to check.");
        _profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
    }

    /// <summary>The state a species' eyes are drawn with, or null when it has none.</summary>
    private string EyesLayer(string species)
    {
        var sprites = Client.ProtoMan.Index<SpeciesPrototype>(species).SpriteSet;
        var layers = Client.ProtoMan.Index<HumanoidSpeciesBaseSpritesPrototype>(sprites).Sprites;
        return layers.TryGetValue(HumanoidVisualLayers.Eyes, out var id)
            ? (Client.ProtoMan.Index<HumanoidSpeciesSpriteLayer>(id).BaseSprite as SpriteSpecifier.Rsi)?.RsiState
            : null;
    }

    /// <summary>A species marking stays on the new body, where and how it was drawn.</summary>
    [Test]
    public async Task TemplateKeepsMarkings()
    {
        var plain = HumanoidCharacterProfile.DefaultWithSpecies("Reptilian");
        await Reopen(plain.WithCharacterAppearance(plain.Appearance.WithMarkings(new List<Marking>())));
        await Click("_customButton");
        var without = Doc.Body!;

        var tail = Client.ProtoMan.EnumeratePrototypes<MarkingPrototype>()
            .First(m => m.BodyPart == HumanoidVisualLayers.Tail && m.SpeciesRestrictions?.Contains("Reptilian") == true);
        var marking = new Marking(tail.ID, Enumerable.Repeat(Color.Red, tail.Sprites.Count).ToList());
        await Reopen(plain.WithCharacterAppearance(plain.Appearance.WithMarkings(new List<Marking> { marking })));
        await Click("_customButton");
        var with = Doc.Body!;
        Assert.That(with.Parts, Has.Count.GreaterThan(without.Parts.Count), "The tail is gone.");
        var name = with.Parts.Select(p => p.Name).Except(without.Parts.Select(p => p.Name)).First();
        var part = with.Parts.Find(p => p.Name == name)!;
        Assert.Multiple(() =>
        {
            Assert.That(Opaque(part), Is.Positive);
            Assert.That(part.Kind, Is.EqualTo(BodyRigKind.None), "A marking is decoration.");
            Assert.That(part.Tint, Is.EqualTo(BodyRigTint.None), "It has the marking's own colour.");
            var red = Enumerable.Range(0, part.Pixels.Length / 4).Where(i => part.Pixels[i * 4 + 3] != 0);
            Assert.That(red.All(i => part.Pixels[i * 4 + 1] == 0 && part.Pixels[i * 4 + 2] == 0), Is.True, "It is drawn in red.");
        });
    }

    /// <summary>A custom body shows no species markings, so the studio adds one as decoration where its limb is.</summary>
    [Test]
    public async Task RegularMarkingsBecomeParts()
    {
        var tail = Client.ProtoMan.EnumeratePrototypes<MarkingPrototype>()
            .First(m => m.BodyPart == HumanoidVisualLayers.Tail && m.SpeciesRestrictions?.Contains("Reptilian") == true);
        var plain = HumanoidCharacterProfile.DefaultWithSpecies("Reptilian");
        var none = plain.WithCharacterAppearance(plain.Appearance.WithMarkings(new List<Marking>()));
        var tailed = plain.WithCharacterAppearance(plain.Appearance.WithMarkings(new List<Marking>
        {
            new(tail.ID, Enumerable.Repeat(Color.Red, tail.Sprites.Count).ToList()),
        }));

        async Task Add()
        {
            await Client.WaitPost(() => Invoke("AddRegular", tail));
            await RunTicks(5);
        }

        await Reopen(tailed);
        await Click("_customButton");
        var template = Doc.Body!;

        await Reopen(none);
        Assert.That(Control<OptionButton>("_regular").Visible, Is.False, "A species' body shows them already.");
        await Click("_customButton");
        var bare = Doc.Body!;
        Assert.That(Control<OptionButton>("_regular").Visible, Is.True);
        Assert.That(Control<OptionButton>("_regular").Disabled, Is.True, "There are none to add.");

        _profile = tailed;
        await RunTicks(5);
        Assert.That(Control<OptionButton>("_regular").Disabled, Is.False, "The character was given one while the studio is open.");
        Assert.That(Control<OptionButton>("_regular").ItemCount, Is.EqualTo(2));

        await Add();
        var body = Doc.Body!;
        var part = body.Parts[^1];
        var name = template.Parts.Select(p => p.Name).Except(bare.Parts.Select(p => p.Name)).First();
        var like = template.Parts.FindLast(p => p.Name == name)!;
        Assert.Multiple(() =>
        {
            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(body), Client.System<ClientBodyRigSystem>().Limits), Is.Null);
            Assert.That(body.Parts, Has.Count.EqualTo(template.Parts.Count));
            Assert.That(body.Parts[part.Parent].Kind, Is.EqualTo(BodyRigKind.Torso), "A tail is on the torso.");
            Assert.That(part.Name, Is.EqualTo(name));
            Assert.That(part.Kind, Is.EqualTo(BodyRigKind.None));
            Assert.That(part.Tint, Is.EqualTo(like.Tint));
            Assert.That(part.Wears, Is.EqualTo(like.Wears));
            Assert.That(part.Depth, Is.EqualTo(like.Depth));
            Assert.That(body.Canvas, Is.EqualTo(template.Canvas));
            Assert.That(part.Pixels, Is.EqualTo(like.Pixels), "It looks as it does on the species' body.");
        });

        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(bare.Parts.Count));
        await Client.WaitPost(() => Invoke("EditBody", (Action<BodyRigData>) (edited =>
        {
            StudioBody.Resize(edited, BodyRigRules.MaxCanvas);
            StudioBody.Move(edited, new List<int> { 0 }, Enumerable.Repeat(new Vector2i(0, -3), BodyRigRules.Facings).ToArray());
        })));
        await RunTicks(5);
        var torso = Doc.Body!;
        await Add();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (StudioBody.Centre(body, body.Parts.Count - 1, f) is not { } was)
                continue;

            var frame = new Vector2(torso.FrameX - body.FrameX, torso.FrameY - body.FrameY);
            var now = StudioBody.Centre(Doc.Body!, Doc.Body!.Parts.Count - 1, f);
            Assert.That((now!.Value - was - frame - new Vector2(0, -3)).Length(), Is.LessThan(0.01f), $"It moved with the torso, facing {f}.");
        }
    }

    /// <summary>Closes the studio and opens it on another character.</summary>
    private async Task Reopen(HumanoidCharacterProfile profile)
    {
        await CloseStudio();
        _profile = profile;
        await Client.WaitPost(() => _window = Open());
        await RunTicks(10);
    }

    /// <summary>Moving art moves the other facings as they would see it, with what hangs from the part, as one step.</summary>
    [Test]
    public async Task ArrangeMovesEveryFacing()
    {
        await Click("_customButton");
        var arm = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Right);
        var hand = Doc.Body!.Parts.FindIndex(p => p.Parent == arm && p.Kind == BodyRigKind.Hand);
        await Pick(StudioPick.Part(arm));
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        await RunTicks(5);
        Assert.That(Control<Control>("_arrangePanel").Visible, Is.True);
        var before = Doc.Body!;

        await Call("Arrow", -1, 0);
        await Call("Arrow", 0, -1);
        foreach (var part in new[] { arm, hand })
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                var moved = StudioBody.Centre(Doc.Body!, part, f);
                var was = StudioBody.Centre(before, part, f);
                Assert.That(moved == null, Is.EqualTo(was == null));
                if (was is not { } from)
                    continue;

                var by = f switch { 0 => new Vector2(-1, -1), 1 => new Vector2(1, -1), _ => new Vector2(0, -1) };
                Assert.That((moved!.Value - from - by).Length(), Is.LessThan(0.01f), $"Part {part}, facing {f}");
            }
        }

        await Click("_undoButton");
        await Click("_undoButton");
        Assert.That(Doc.Body!.Parts[hand].Pixels, Is.EqualTo(before.Parts[hand].Pixels));

        await Client.WaitPost(() => Control<CheckBox>("_allFacings").Pressed = false);
        await Client.WaitPost(() => Control<CheckBox>("_withAttached").Pressed = false);
        await Call("Arrow", 0, -1);
        Assert.That(StudioBody.Centre(Doc.Body!, arm, 0)!.Value.Y, Is.EqualTo(StudioBody.Centre(before, arm, 0)!.Value.Y - 1).Within(0.01f));
        Assert.That(StudioBody.Centre(Doc.Body!, arm, 1), Is.EqualTo(StudioBody.Centre(before, arm, 1)));
        Assert.That(StudioBody.Centre(Doc.Body!, hand, 0), Is.EqualTo(StudioBody.Centre(before, hand, 0)));
    }

    /// <summary>Gives the body a pose with as many frames as it may have, and picks one of them.</summary>
    private async Task FillFrames()
    {
        await Click("_newPose");
        for (var i = 1; i < BodyRigRules.MaxFramesCap; i++)
        {
            await Client.WaitPost(() => Invoke("AddPose"));
        }

        await Client.WaitPost(() => _window.PickPose(3));
        await RunTicks(10);
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Pose), Has.Count.EqualTo(BodyRigRules.MaxFramesCap));
    }

    /// <summary>A player makes a walking animation: frames with parts moved and drawn anew, which the dolls show and play.</summary>
    [Test]
    public async Task MakesAWalk()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        Assert.That(Control<Control>("_posePanel").Visible, Is.False, "A species' body has none.");
        await Click("_customButton");
        await RunTicks(10);
        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Right);
        var foot = Doc.Body!.Parts.FindIndex(p => p.Parent == leg && p.Kind == BodyRigKind.Foot);
        await Pick(StudioPick.Part(leg));
        Assert.That(Control<Control>("_poseControls").Visible, Is.False);
        var still = Doc.Body!;
        await Click("_makeMotion");
        await Click("_addPose");
        Assert.That(Frames(), Has.Count.EqualTo(2));
        Assert.That(Picked(), Is.EqualTo(1));

        List<BodyRigFrame> Frames() => Doc.Body!.Frames(BodyRigTrigger.Walk)!;
        int Picked() => (int) Value("_pose")!;
        byte[] Canvas() => ((CustomMarkingArt) typeof(CharacterStudioWindow).GetProperty("Art", Private)!.GetValue(_window)!).Pixels;

        // Arranged in a frame, the leg takes the foot along there and nowhere else.
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        await Call("Arrow", 0, -1);
        await Call("Arrow", 1, 0);
        var moves = BodyRigPose.Moves(Doc.Body!, Frames()[1]);
        Assert.Multiple(() =>
        {
            Assert.That(moves[foot][0], Is.EqualTo(new Vector2i(1, -1)));
            Assert.That(moves[foot][1], Is.EqualTo(new Vector2i(-1, -1)), "Seen from the back.");
            Assert.That(moves[foot][2], Is.EqualTo(new Vector2i(0, -1)));
            Assert.That(Frames()[0].Parts, Is.Empty);
            Assert.That(Doc.Body!.Parts[leg].Pixels, Is.EqualTo(still.Parts[leg].Pixels), "The body stands as it did.");
            Assert.That(Canvas(), Is.EqualTo(BodyRigPose.Apply(Doc.Body, Frames()[1]).Parts[leg].Pixels), "The canvas shows the frame.");
        });

        // The modes that set what all frames share aren't open in one.
        Assert.That(Control<Button>("_makeMotion").Visible, Is.False);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Clothing));
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Arrange));

        // Drawn on in a frame, a part gets art of its own there.
        await Client.WaitPost(() => _window.SetMode(StudioMode.Draw));
        await RunTicks(2);
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        Assert.That(Frames()[1].Get(leg)!.Pixels, Is.Not.Null);
        Assert.That(Frames()[1].Get(leg)!.Pixels, Is.EqualTo(Canvas()));
        Assert.That(Doc.Body!.Parts[leg].Pixels, Is.EqualTo(still.Parts[leg].Pixels));
        await Click("_undoButton");
        Assert.That(Frames()[1].Get(leg)!.Pixels, Is.Null);
        Assert.That(Picked(), Is.EqualTo(1));
        await Click("_redoButton");
        await Call("Nudge", 0, -1);
        Assert.That(Frames()[1].Get(leg)!.Y[0], Is.EqualTo(-2), "A nudge is a move too.");
        await Click("_undoButton");
        await Click("_resetPose");
        Assert.That(Frames()[1].Parts, Is.Empty);
        await Click("_undoButton");

        // The dolls show the frame picked, and play all of them when told to.
        await RunTicks(40);
        await Client.WaitAssertion(() =>
        {
            foreach (var doll in Dolls)
            {
                Assert.That(bodies.PoseOf(doll!.Value)?.Index, Is.EqualTo(1));
            }
        });
        await Click("_playMotion");
        var seen = new HashSet<int>();
        for (var i = 0; i < 60; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => seen.Add(bodies.PoseOf(Dolls[0]!.Value)?.Index ?? -1));
        }

        Assert.That(seen, Does.Contain(0).And.Contain(1));

        // Moved off the canvas, the leg can be moved back, where it isn't drawn again.
        await Client.WaitPost(() => _window.PickPose(0));
        var kept = (byte[]) Canvas().Clone();
        await Call("ArrangeBy", new Vector2i(0, 32));
        Assert.That(Canvas(), Has.All.Zero);
        await Call("ArrangeBy", new Vector2i(0, -32));
        Assert.That(Canvas(), Is.EqualTo(kept));
        await Client.WaitPost(() => _window.PickPose(1));

        // Standing again, and with the frames moved about and taken out.
        await Click("_poseEarlier");
        Assert.That(Picked(), Is.Zero);
        Assert.That(Frames()[0].Parts, Is.Not.Empty);
        await Client.WaitPost(() => Control<FloatSpinBox>("_poseTime").Value = 0.2f);
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((_, frame) => frame.Time = 200));
        await Click("_poseTimeAll");
        Assert.That(Frames().All(frame => frame.Time == 200), Is.True);
        await Client.WaitPost(() => _window.PickPose(-1));
        await RunTicks(40);
        await Client.WaitAssertion(() => Assert.That(bodies.PoseOf(Dolls[0]!.Value), Is.Null));
        Assert.That(Canvas(), Is.EqualTo(still.Parts[leg].Pixels));
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        // Kept as unsaved work and as a file, the frames come back.
        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Walker").Encode());
        Assert.That(draft?.Body?.Frames(BodyRigTrigger.Walk), Has.Count.EqualTo(2));
        await Client.WaitPost(() => _window.PickPose(0));
        await Click("_removePose");
        await Click("_removePose");
        Assert.That(Doc.Body!.Animations, Is.Empty);
        Assert.That(Picked(), Is.EqualTo(-1));
        Assert.That(Control<Control>("_poseControls").Visible, Is.False);
    }

    /// <summary>A player turns an item about its middle and hides it in one facing, and does more to it in a frame.</summary>
    [Test]
    public async Task TurnsItems()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Pick(StudioPick.Body);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        var pin = await PinNow();
        foreach (var degrees in new[] { 90, 180, 10, 33, 77, -120, 0 })
        {
            await Call("TurnAnchor", degrees);
            Assert.That((await PinNow() - pin).Length(), Is.LessThan(0.72f), $"Its middle stays at {degrees}.");
        }

        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back)!.IsEmpty, Is.True, "Turned back it is where it was.");
        await Call("TurnAnchor", -90);
        var standing = Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back)!;
        Assert.That(standing.Turn, Is.EqualTo(new[] { 270, 0, 0, 0 }));
        Assert.That(Control<SpinBox>("_anchorTurn").Value, Is.EqualTo(-90));
        Assert.That(Control<Button>("_anchorReset").Disabled, Is.False, "It can go back to where the game has it.");

        // What a frame does comes on top, in that frame only.
        await Click("_newPose");
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Anchors), "Items are placed in frames too.");
        Assert.That(Control<Control>("_frameRow").VisibleInTree, Is.True, "It says which frame.");
        Assert.That(Control<SpinBox>("_anchorTurn").Value, Is.Zero);
        pin = await PinNow();
        await Call("TurnAnchor", 45);
        Assert.That((await PinNow() - pin).Length(), Is.LessThan(0.72f));
        await Call("Arrow", 3, -2);
        await Call("EditAnchor", (Action<BodyRigAnchor>) (anchor => anchor.Hides[1] = true));
        var added = Frame().GetAnchor(BodyRigAnchorSlot.Back)!;
        Assert.That(added.Turn[0], Is.EqualTo(45));
        Assert.That(added.Hides, Is.EqualTo(new[] { false, true, false, false }));
        Assert.That((await PinNow() - pin - new Vector2(3, -2)).Length(), Is.LessThan(0.72f));
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back)!.Turn, Is.EqualTo(standing.Turn));

        // It moves along with its part besides, and a copied frame keeps it.
        var before = await PinNow();
        var torso = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((_, frame) => frame.Ensure(torso).Y[0] = 4));
        Assert.That(await PinNow() - before, Is.EqualTo(new Vector2(0, 4)));
        await Click("_addPose");
        Assert.That(Frame().GetAnchor(BodyRigAnchorSlot.Back)!.Turn[0], Is.EqualTo(45));
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);
        Assert.That(BodyRigRules.Validate(StudioDocument.Copy(Doc.Body!), BodyRigRules.Limits.Default), Is.Null);
        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Turner").Encode());
        Assert.That(draft?.Body?.Frames(BodyRigTrigger.Pose)?[0].GetAnchor(BodyRigAnchorSlot.Back)?.Turn[0], Is.EqualTo(45));
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((_, frame) => frame.Anchors.Clear()));
        Assert.That(Frame().Anchors, Is.Empty);

        BodyRigFrame Frame() => Doc.Body!.Frames(BodyRigTrigger.Pose)![(int) Value("_pose")!];
        // On the client's thread, since the sprite may have to load.
        async Task<Vector2> PinNow()
        {
            Vector2 at = default;
            await Client.WaitPost(() => at = (Vector2) Invoke("PinOf", Doc.Body!, BodyRigAnchorSlot.Back, -1)!);
            return at;
        }
    }

    /// <summary>A player puts a kind of item in a box and under a part, another way in a pose, and has a limb wear another side of clothing.</summary>
    [Test]
    public async Task FitsItems()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Pick(StudioPick.Body);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
        await Call("PickAnchor", (BodyRigAnchorSlot.Head, -1));
        Assert.That(Control<Control>("_kindRow").Visible, Is.False, "Hats are all alike.");
        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        Assert.That(Control<OptionButton>("_anchorKindPick").ItemCount, Is.EqualTo(5), "All, and four kinds.");
        Assert.That(Control<Control>("_anchorBoxed").VisibleInTree, Is.False, "The rare ones are put away.");
        await Client.WaitPost(() => _window.PickKind(BodyRigItemKind.Satchel));
        Assert.That(Doc.Body!.Anchors, Is.Empty, "Looking changes nothing.");

        // Boxed, the item stays where it was, and so when it is let out.
        var pin = await PinNow();
        await Call("SetBoxed", true);
        BodyRigAnchor Satchel() => Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!;
        Assert.That(Satchel().Boxes[0].IsSet, Is.True, "It has a box.");
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back), Is.Null, "Other bags have none.");
        Assert.That((await PinNow() - pin).Length(), Is.LessThan(1.1f), "It is where it was.");
        await Call("EditBox", (Func<BodyRigBox, BodyRigBox>) (box => box with { Left = 0, Hold = BodyRigHold.Left }));
        Assert.That((await PinNow()).X, Is.LessThan(pin.X), "It goes with its box.");
        await Call("SetBoxed", false);
        Assert.That(Satchel().Boxes[0].IsSet, Is.False, "It has none any more.");
        Assert.That((await PinNow()).X, Is.LessThan(pin.X), "It stays there.");

        // Under a part, and over the body again in a pose.
        await Call("SetOrder", BodyRigOrder.Under);
        Assert.That(Satchel().Beside[0], Is.GreaterThanOrEqualTo(0), "It is under a part.");
        Assert.That(Control<Control>("_anchorBesideRow").Visible, Is.True, "The part can be picked.");
        await Click("_newPose");
        await Call("SetOrder", BodyRigOrder.Top);
        var frame = Doc.Body!.Frames(BodyRigTrigger.Pose)![0];
        Assert.That(frame.GetAnchor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!.Orders[0], Is.EqualTo(BodyRigOrder.Top), "The pose has its own.");
        await Call("SetSight", 2);
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Pose)![0].Anchors[0].Shows[0], Is.True, "It is shown.");
        Assert.That(BodyRigRules.Validate(StudioDocument.Copy(Doc.Body!), BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Fitter").Encode());
        Assert.That(draft?.Body?.GetAnchor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)?.Orders[0], Is.EqualTo(BodyRigOrder.Under), "A draft keeps it.");

        // A pose can take the item out of the box it stands in, where it stays, and its own box starts from that one.
        await Client.WaitPost(() => _window.PickPose(-1));
        await Call("SetBoxed", true);
        await Client.WaitPost(() => _window.PickPose(0));
        BodyRigAnchor Posed() => Doc.Body!.Frames(BodyRigTrigger.Pose)![0].GetAnchor(BodyRigAnchorSlot.Back, -1, BodyRigItemKind.Satchel)!;
        Assert.That(Control<CheckBox>("_anchorBoxed").Pressed, Is.True, "It is in the standing body's box.");
        pin = await PinNow();
        await Call("SetBoxed", false);
        Assert.That(Posed().Boxes[0].IsNoBox, Is.True, "The pose has no box.");
        Assert.That(Control<CheckBox>("_anchorBoxed").Pressed, Is.False, "It shows.");
        Assert.That((await PinNow() - pin).Length(), Is.LessThan(1.1f), "It is where it was.");
        await Call("SetBoxed", true);
        Assert.That(Posed().Boxes[0].IsSet, Is.True, "It has a box of its own.");
        Assert.That((await PinNow() - pin).Length(), Is.LessThan(1.1f), "It is still there.");

        // Hands tell weapons by how they are held.
        var hand = Doc.Body!.Parts.FindIndex(part => part.Kind == BodyRigKind.Hand);
        await Client.WaitPost(() => _window.PickPose(-1));
        await Call("PickAnchor", (BodyRigAnchorSlot.Hand, hand));
        Assert.That(Control<OptionButton>("_anchorKindPick").ItemCount, Is.EqualTo(4), "All, and three kinds.");
        await Client.WaitPost(() => _window.PickKind(BodyRigItemKind.WieldedWeapon));
        await Call("SetBoxed", true);
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Hand, hand, BodyRigItemKind.WieldedWeapon)?.Boxes[0].IsSet, Is.True, "Its box is as large as the weapon shown.");
        await RunTicks(5);
        await Click("_anchorReset");
        Assert.That(Doc.Body!.Anchors.Select(anchor => (anchor.Slot, anchor.Kind)), Is.EqualTo(new[] { (BodyRigAnchorSlot.Back, BodyRigItemKind.Satchel) }), "It goes like all held items.");
        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        await Client.WaitPost(() => _window.PickKind(BodyRigItemKind.Satchel));
        await RunTicks(5);

        // Back with the others.
        await Client.WaitPost(() => _window.PickPose(-1));
        Assert.That(Control<Button>("_anchorReset").Visible, Is.True, "A kind can be let go.");
        await Click("_anchorReset");
        Assert.That(Doc.Body!.Anchors, Is.Empty, "It goes like all bags.");

        // A cloak can be split at the tail, where that is found or where it is put.
        await Call("PickAnchor", (BodyRigAnchorSlot.Neck, -1));
        await Client.WaitPost(() => _window.PickKind(BodyRigItemKind.Cloak));
        await Call("SetBoxed", true);
        BodyRigBox Cloak() => Doc.Body!.GetAnchor(BodyRigAnchorSlot.Neck, -1, BodyRigItemKind.Cloak)!.Boxes[0];
        Assert.That(Control<Control>("_rootRows").Visible, Is.False, "It isn't split.");
        await Call("EditBox", (Func<BodyRigBox, BodyRigBox>) (box => box with { Stretch = BodyRigStretch.Split }));
        Assert.That(Control<Control>("_rootRows").Visible, Is.True, "Now it is.");
        Assert.That(Control<Control>("_boxPlace").Visible, Is.False, "It stays where it is.");
        await Call("SetRootFound", false);
        Assert.That(Cloak().HasRoot, Is.True, "Its place can be moved.");
        await Call("SetRootFound", true);
        Assert.That(Cloak().HasRoot, Is.False, "It is found again.");
        await Click("_anchorReset");
        Assert.That(Doc.Body!.Anchors, Is.Empty, "It goes like all neckwear.");

        // The torso wears the front of clothing here.
        await Pick(StudioPick.Part(0));
        await Client.WaitPost(() => _window.SetMode(StudioMode.Clothing));
        var sides = Control<StudioClothSides>("_clothSides");
        Assert.That(sides.Visible, Is.True, "It wears cloth.");
        await Client.WaitPost(() => _window.SetPerGarment(true));
        await Client.WaitPost(() => _window.SetGarment(1));
        await Call("EditPart", (Action<BodyRigPart>) (part => part.Cloth.Set(1, 0, 3, 0)));
        Assert.That(sides.From.SelectedId, Is.EqualTo(3), "It is shown.");
        await Client.WaitPost(() => _window.SetGarment(0));
        Assert.That(sides.From.SelectedId, Is.Zero, "The uniform has its own.");

        // In a pose the torso wears it another way, and turns what is on it.
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        Assert.That(Control<Control>("_carryPanel").Visible, Is.False, "The standing body has nothing to turn from.");
        await Client.WaitPost(() => _window.PickPose(0));
        Assert.That(Control<Control>("_carryPanel").Visible, Is.True, "A frame has.");
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((body, posed) => StudioBody.TurnCarried(body, posed, 0, 0, 30)));
        Assert.That(Control<Control>("_carryPivot").Visible, Is.True, "The point can be moved.");
        await Call("EditCarry", (Action<BodyRigFramePart>) (part => (part.Cloth ??= new BodyRigClothSides()).Set(1, 0, 1, 0)));
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Pose)![0].Get(0)!.Cloth!.Of(1, 0), Is.EqualTo((0, 0)), "It wears its own side there.");

        // Picking a garment changes nothing, so what was undone can still be done again.
        await Click("_undoButton");
        Assert.That(Control<BaseButton>("_redoButton").Disabled, Is.False, "It can be done again.");
        var undone = Doc.Body;
        var garments = Control<StudioClothSides>("_carrySides").Garment;
        await Client.WaitPost(() => Choose(garments, 2));
        await RunTicks(2);
        Assert.That(garments.SelectedId, Is.EqualTo(2), "It is picked.");
        Assert.That(Doc.Body, Is.SameAs(undone), "The body is as it was.");
        await Click("_redoButton");
        Assert.That(Control<StudioClothSides>("_carrySides").From.SelectedId, Is.EqualTo(1), "Its side is shown.");
        await Call("EditCarry", (Action<BodyRigFramePart>) (part => part.Cloth = null));
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((body, posed) => StudioBody.TurnCarried(body, posed, 0, 0, 0)));
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Pose)![0].Parts, Is.Empty, "Nothing is left of it.");
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        async Task<Vector2> PinNow()
        {
            Vector2 at = default;
            await Client.WaitPost(() => at = (Vector2) Invoke("PinOf", Doc.Body!, BodyRigAnchorSlot.Back, -1)!);
            return at;
        }
    }

    /// <summary>#2860: the item picked is drawn over the other samples, which a toggle in Anchors mode fades.</summary>
    [Test]
    public async Task PickedItemIsOnTop()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Pick(StudioPick.Body);
        Assert.That(Control<CheckBox>("_fadeItems").Visible, Is.False);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
        Assert.That(Control<CheckBox>("_fadeItems").Visible, Is.True);
        Assert.That(Control<CheckBox>("_fadeItems").Pressed, Is.False, "Nothing fades until asked to.");

        var slots = new[] { BodyRigAnchorSlot.Eyes, BodyRigAnchorSlot.Mask, BodyRigAnchorSlot.Back };
        foreach (var slot in slots)
        {
            await Call("PickAnchor", (slot, -1));
            var shown = Shown();
            Assert.That(shown[^1].Anchor, Is.EqualTo((slot, -1)), "The item picked is drawn last.");
            Assert.That(shown.Select(item => item.Anchor), Is.Unique.And.SupersetOf(slots.Select(s => (s, -1))));
            Assert.That(shown.Select(item => item.Alpha).Distinct().Count(), Is.EqualTo(1));
        }

        await Click("_fadeItems");
        var faded = Shown();
        Assert.That(faded[^1].Alpha, Is.EqualTo(0.85f));
        Assert.That(faded.SkipLast(1).Select(item => item.Alpha), Is.All.EqualTo(0.25f));

        List<((BodyRigAnchorSlot Slot, int Part) Anchor, float Alpha)> Shown() =>
            (List<((BodyRigAnchorSlot, int), float)>) Invoke("ShownItems")!;
    }

    /// <summary>A player places the anatomy their character has, and only with adult content on.</summary>
    [Test]
    public async Task PlacesAnatomy()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Pick(StudioPick.Body);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
        Assert.That(Slots(), Has.None.EqualTo(BodyRigAnchorSlot.Penis));

        _profile = _profile.WithAge(30).WithGenitals(GenitalTestHelpers.FullProfile().WithVagina(null));
        await Rebuild();
        Assert.That(Slots(), Has.None.EqualTo(BodyRigAnchorSlot.Penis), "Adult content is off.");
        await GenitalConsentTestHelpers.SetPlayerConsent(Pair, GenitalTestHelpers.MasterToggle);
        await Rebuild();
        Assert.That(Slots(), Does.Contain(BodyRigAnchorSlot.Penis).And.Contain(BodyRigAnchorSlot.Breasts));
        Assert.That(Slots(), Has.None.EqualTo(BodyRigAnchorSlot.Vagina), "The character has none.");

        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        Assert.That(Control<Control>("_anatomy").Visible, Is.False);
        await Call("PickAnchor", (BodyRigAnchorSlot.Penis, -1));
        Assert.That(Control<Control>("_anatomy").Visible, Is.True);
        Assert.That(Control<Button>("_anchorOwn").Disabled, Is.True);
        var own = BodyRigAnatomy.Default(Doc.Body!, BodyRigAnchorSlot.Penis);
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Penis), Is.Null);

        // Seen from another side or flipped, its middle stays.
        var pin = await PinNow();
        foreach (var view in new[] { 3, 4, 1 })
        {
            await Call("Repivot", (Action<BodyRigAnchor>) (anchor => anchor.View[0] = view));
            Assert.That((await PinNow() - pin).Length(), Is.LessThan(1.5f), $"From side {view}.");
        }

        await Call("Repivot", (Action<BodyRigAnchor>) (anchor => anchor.Flips[0] = true));
        Assert.That((await PinNow() - pin).Length(), Is.LessThan(1.5f));
        Assert.That(Control<CheckBox>("_anchorFlips").Pressed, Is.True);
        Assert.That(Control<OptionButton>("_anchorView").SelectedId, Is.EqualTo(1));
        var anchor = Doc.Body!.GetAnchor(BodyRigAnchorSlot.Penis)!;
        Assert.That((anchor.Part, anchor.X[2], anchor.Y[2]), Is.EqualTo((own.Part, own.X[2], own.Y[2])), "It starts from where it was.");
        await Call("EditAnchor", (Action<BodyRigAnchor>) (edited => edited.Part = 1));
        Assert.That(Control<OptionButton>("_anchorPart").SelectedId, Is.EqualTo(1));
        Assert.That(BodyRigRules.Validate(StudioDocument.Copy(Doc.Body!), BodyRigRules.Limits.Default), Is.Null);
        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Placer").Encode());
        Assert.That(draft?.Body?.GetAnchor(BodyRigAnchorSlot.Penis)?.Part, Is.EqualTo(1));

        // It moves with its part, when that is arranged and in a frame.
        pin = await PinNow();
        await Call("EditBody", (Action<BodyRigData>) (body =>
            StudioBody.Move(body, new List<int> { 1 }, new[] { new Vector2i(2, 1), default, default, default })));
        Assert.That(await PinNow() - pin, Is.EqualTo(new Vector2(2, 1)));
        await Click("_newPose");
        Assert.That(Control<OptionButton>("_anchorPart").Disabled, Is.True);
        Assert.That(Control<Button>("_anchorOwn").Visible, Is.False);
        pin = await PinNow();
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((_, frame) => frame.Ensure(1).Y[0] = 4));
        await Call("Arrow", 3, 0);
        Assert.That(await PinNow() - pin, Is.EqualTo(new Vector2(3, 4)));

        IEnumerable<BodyRigAnchorSlot> Slots() => ((List<(BodyRigAnchorSlot Slot, int Part)>) Value("_anchorChoices")!).Select(choice => choice.Slot);
        // On the client's thread, since the sprite may have to load.
        async Task<Vector2> PinNow()
        {
            Vector2 at = default;
            await Client.WaitPost(() => at = (Vector2) Invoke("PinOf", Doc.Body!, BodyRigAnchorSlot.Penis, -1)!);
            return at;
        }

        async Task Rebuild()
        {
            await Client.WaitPost(() => Invoke("RebuildDolls"));
            await RunTicks(5);
        }
    }

    /// <summary>Items aren't placed on the standing body by a player who has a marking picked while a frame is worked on.</summary>
    [Test]
    public async Task ItemsArePlacedInTheFrameAfterAMarking([Values] bool byRoom)
    {
        await Click("_customButton");
        await RunTicks(10);
        await Pick(StudioPick.Body);
        await Click("_newPose");
        await Click("_addMarking");
        await RunTicks(5);
        var marking = StudioPick.Marking(Doc.Markings[0].Key);
        Assert.That(_window.Picked, Is.EqualTo(marking));

        if (byRoom)
        {
            // As the rail and the shortcuts open it, on the tab that was open last.
            await OpenRoom(StudioRoom.Dress);
            Assert.That(_window.Tab, Is.EqualTo(StudioTab.Items));
        }
        else
        {
            await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
            await RunTicks(2);
        }

        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Body));
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Anchors));
        Assert.That(Control<Control>("_frameRow").VisibleInTree, Is.True);
        var standing = Doc.Body!.GetAnchor(BodyRigAnchorSlot.Hair)?.X[0] ?? 0;
        await Client.WaitPost(() =>
        {
            Invoke("PickAnchor", (BodyRigAnchorSlot.Hair, -1));
            Invoke("Arrow", 3, 0);
        });
        await RunTicks(2);
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Pose)![0].GetAnchor(BodyRigAnchorSlot.Hair)?.X[0], Is.EqualTo(3));
        Assert.That(Doc.Body!.GetAnchor(BodyRigAnchorSlot.Hair)?.X[0] ?? 0, Is.EqualTo(standing));

        // A marking picked meanwhile is drawn on.
        await Pick(marking);
        Assert.That(_window.Picked, Is.EqualTo(marking));
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Draw));

        // The body is still in the frame that was picked.
        await Pick(StudioPick.Body);
        Assert.That((int) Value("_pose")!, Is.Zero);
    }

    /// <summary>What a frame does to an item a part carries goes along when parts are copied, mirrored, moved and taken away.</summary>
    [Test]
    public async Task FrameAnchorsFollowTheirParts()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var body = StudioDocument.Copy(Doc.Body!);
            var hand = body.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand && p.Side == BodyRigSide.Right);
            var frame = new BodyRigFrame();
            frame.EnsureAnchor(BodyRigAnchorSlot.Hand, hand).Turn[2] = 30;
            body.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Wave", Frames = { frame } });

            var twin = StudioBody.Mirror(body, hand, name => name + " 2");
            Assert.That(frame.GetAnchor(BodyRigAnchorSlot.Hand, twin)!.Turn, Is.EqualTo(new[] { 0, 0, 0, 330 }));
            var moved = StudioBody.Reorder(body, twin, 0);
            Assert.That(frame.GetAnchor(BodyRigAnchorSlot.Hand, moved)!.Turn[3], Is.EqualTo(330));
            StudioBody.Remove(body, moved);
            Assert.That(frame.Anchors, Has.Count.EqualTo(1));
            Assert.That(frame.Anchors[0].Part, Is.EqualTo(hand));
            StudioBody.SetKind(body, hand, BodyRigKind.None);
            Assert.That(frame.Anchors, Is.Empty, "It holds nothing any more.");
        });
    }

    /// <summary>A player gives a part a loop: frames that change nothing but that part, played when they want.</summary>
    [Test]
    public async Task MakesLoops()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await RunTicks(10);
        var head = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Head);
        var eyes = Doc.Body!.Parts.FindIndex(p => p.Tint == BodyRigTint.Eyes);
        Assert.That(eyes, Is.GreaterThanOrEqualTo(0));
        await Pick(StudioPick.Body);
        Assert.That(Control<Button>("_newLoop").Disabled, Is.True, "No part is picked.");
        await Pick(StudioPick.Part(head));
        Assert.That(Control<Button>("_newLoop").Disabled, Is.True, "The head wears clothing.");
        Assert.That(Control<Button>("_newLoop").ToolTip, Does.Contain("clothing"));
        await Pick(StudioPick.Part(eyes));
        Assert.That(Control<Button>("_newLoop").Disabled, Is.False);
        await Click("_newLoop");

        BodyRigAnimation Loop() => Doc.Body!.Animation(BodyRigTrigger.Loop)!;

        Assert.That(Loop().Part, Is.EqualTo(eyes));
        Assert.That(Loop().Name, Is.Not.Empty);
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(100));
        Assert.That(Control<Control>("_loopRow").VisibleInTree, Is.True);

        // Nothing of the panel is covered or cut off, with the most settings a loop has and its frames shown.
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => loop.When = BodyRigWhen.Button));
        await Client.WaitAssertion(() =>
        {
            _window.SetSize = new Vector2(1240, 690);
            _window.Measure(new Vector2(1240, 690));
            _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1240, 690)));
            var panel = Control<Control>("_posePanel");
            var bottom = float.MinValue;
            foreach (var row in panel.Children.Where(c => c.Visible).SelectMany(c => c.Children).Where(c => c.VisibleInTree))
            {
                Assert.That(row.Position.X + row.Width, Is.LessThanOrEqualTo(panel.Width + 1), $"{row} is cut off.");
                bottom = MathF.Max(bottom, row.Height);
            }

            Assert.That(bottom, Is.GreaterThan(0));
            Assert.That(Control<Control>("_canvas").Size.X, Is.GreaterThanOrEqualTo(256), "The canvas has room to draw in.");
        });
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => loop.When = BodyRigWhen.Always));
        Assert.That(Control<CheckBox>("_poseStays").Visible, Is.False);
        Assert.That(Control<Control>("_poseEnd").Visible, Is.False, "It always plays.");
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => loop.When = BodyRigWhen.Button));
        Assert.That(Control<Control>("_poseEnd").Visible, Is.True);
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => loop.When = BodyRigWhen.Always));

        // The eyes move, and nothing else can be changed in its frames.
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        await Call("Arrow", 0, 1);
        Assert.That(Loop().Frames[0].Get(eyes)!.Y[0], Is.EqualTo(1));
        await Pick(StudioPick.Part(head));
        var before = BodyRigCodec.Encode(Doc.Body!, false);
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Call("Arrow", 0, 1);
        await Call("Nudge", 1, 0);
        Assert.That(BodyRigCodec.Encode(Doc.Body!, false), Is.EqualTo(before));
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Loop, 0));
        Assert.That(Control<Button>("_newLoop").Disabled, Is.False, "Picking a loop picks its part, which may have another.");
        await Click("_addPose");
        await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((_, frame) => frame.Get(eyes)!.Y = new[] { 2, 2, 2, 2 }));
        Assert.That(Loop().Frames.ConvertAll(frame => frame.Get(eyes)!.Y[0]), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        // The dolls show the frame picked, rest while the body stands, and play.
        await RunTicks(40);
        await Client.WaitAssertion(() => Assert.That(bodies.StepOf(Dolls[0]!.Value, 0), Is.EqualTo(2)));
        await Client.WaitPost(() => _window.PickPose(-1));
        await RunTicks(5);
        await Client.WaitAssertion(() => Assert.That(bodies.StepOf(((EntityUid?) Value("_body"))!.Value, 0), Is.LessThanOrEqualTo(0), "The canvas' own stays still."));
        await Click("_playMotion");
        var seen = new HashSet<int>();
        for (var i = 0; i < 60; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => seen.Add(bodies.StepOf(Dolls[0]!.Value, 0)));
        }

        Assert.That(seen, Is.SupersetOf(new[] { 1, 2 }));
        Assert.That(seen.Max(), Is.EqualTo(2));
        Assert.That(StudioDraft.Decode(StudioDraft.Of(Doc, "Blinker").Encode())?.Body?.Animation(BodyRigTrigger.Loop)?.Part, Is.EqualTo(eyes));

        // Clothing given to the part afterwards is a fault that is told and doesn't stop the work.
        await Call("EditBody", (Action<BodyRigData>) (body => body.Parts[eyes].WearAll(BodyRigWear.Head)));
        await RunTicks(10);
        Assert.That(Control<Button>("_errorButton").Visible, Is.True);
        Assert.That(StudioDraft.Decode(StudioDraft.Of(Doc, "Blinker").Encode()), Is.Not.Null);
        await Click("_undoButton");
        Assert.That(Control<Button>("_errorButton").Visible, Is.False);

        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Loop, 0));
        while (Doc.Body!.Count(BodyRigTrigger.Loop) < BodyRigRules.MaxLoopsCap)
        {
            await Call("NewLoop");
        }

        Assert.That(Control<Button>("_newLoop").Disabled, Is.True);
        await Call("NewLoop");
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Loop), Is.EqualTo(BodyRigRules.MaxLoopsCap));
        await Click("_dropPose");
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Loop), Is.EqualTo(BodyRigRules.MaxLoopsCap - 1));
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(100 + BodyRigRules.MaxLoopsCap - 2));
    }

    /// <summary>An animation with the most frames that chosen accounts may have shows a button for each, and what is drawn anew is told by their limit.</summary>
    [Test]
    public async Task LongAnimationsFit()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        var raised = typeof(ClientBodyRigSystem).GetField("_raised", Private)!;
        await Click("_customButton");
        await RunTicks(10);
        try
        {
            await Client.WaitPost(() => raised.SetValue(bodies, true));
            var eyes = Doc.Body!.Parts.FindIndex(p => p.Tint == BodyRigTint.Eyes);
            await Pick(StudioPick.Part(eyes));
            await Click("_newLoop");
            await Call("EditFrame", (Action<BodyRigData, BodyRigFrame>) ((body, frame) => frame.Ensure(eyes).Pixels = (byte[]) body.Parts[eyes].Pixels.Clone()));
            while (Doc.Body!.Frames(BodyRigTrigger.Loop)!.Count < BodyRigCaps.Raised.Frames)
            {
                var before = Doc.Body!.Frames(BodyRigTrigger.Loop)!.Count;
                await Call("AddPose");
                Assert.That(Doc.Body!.Frames(BodyRigTrigger.Loop)!, Has.Count.EqualTo(before + 1), "There is room for one more.");
            }

            await Client.WaitAssertion(() =>
            {
                _window.SetSize = new Vector2(1240, 690);
                _window.Measure(new Vector2(1240, 690));
                _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1240, 690)));
                var panel = Control<Control>("_posePanel");
                var buttons = (List<Button>) Value("_poseButtons")!;
                Assert.That(buttons, Has.Count.EqualTo(BodyRigCaps.Raised.Frames + 1), "One for each, and one for the standing body.");
                foreach (var button in buttons)
                {
                    Assert.That(button.Width, Is.GreaterThan(0), $"{button.Text} is there.");
                    Assert.That(button.GlobalPosition.X + button.Width, Is.LessThanOrEqualTo(panel.GlobalPosition.X + panel.Width + 1), $"{button.Text} isn't cut off.");
                }

                Assert.That(Control<RichTextLabel>("_summary").GetMessage(), Does.Contain($"{BodyRigCaps.Raised.Frames} of {BodyRigCaps.Raised.Redrawn} "), "It is told by the raised limit.");
            });
        }
        finally
        {
            await Client.WaitPost(() => raised.SetValue(bodies, false));
        }
    }

    /// <summary>A player has a loop wait a random time between plays, and another play with it.</summary>
    [Test]
    public async Task SetsWaitsAndFollowers()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await RunTicks(10);
        var eyes = Doc.Body!.Parts.FindIndex(p => p.Tint == BodyRigTint.Eyes);
        await Pick(StudioPick.Part(eyes));
        await Click("_newLoop");
        BodyRigAnimation Loop(int number = 0) => Doc.Body!.Animation(BodyRigTrigger.Loop, number)!;
        (int, int) Waits() => (Loop().ShortestWait, Loop().LongestWait);
        bool Shows(string field) => Control<Control>(field).Visible;

        Assert.That(Shows("_loopWait"), Is.True, "It always plays.");
        Assert.That(Shows("_loopFollow"), Is.False, "There is no other loop.");
        Assert.That(Waits(), Is.EqualTo((0, 0)), "Without a break.");
        await Enter("_shortestWait", "2.5");
        Assert.That(Waits(), Is.EqualTo((2500, 2500)), "The longest goes along.");
        await Enter("_longestWait", "8");
        Assert.That(Waits(), Is.EqualTo((2500, 8000)), "It is set by itself.");
        await Enter("_longestWait", "1.2");
        Assert.That(Waits(), Is.EqualTo((1200, 1200)), "The shortest goes along.");
        Assert.That(Control<FloatSpinBox>("_shortestWait").Value, Is.EqualTo(1.2f).Within(0.01f), "And shows it.");
        await Enter("_longestWait", "301");
        Assert.That(Waits(), Is.EqualTo((1200, 1200)), "It is too long.");
        await Click("_undoButton");
        Assert.That(Waits(), Is.EqualTo((2500, 8000)), "It is undone.");
        // What a file has to the millisecond isn't rounded by looking at it.
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => (loop.ShortestWait, loop.LongestWait) = (1250, 1333)));
        await Enter("_shortestWait", null);
        await Enter("_longestWait", null);
        Assert.That(Waits(), Is.EqualTo((1250, 1333)), "Nothing was changed.");

        // Waits are for loops that start over.
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => (loop.When, loop.Play) = (BodyRigWhen.Standing, BodyRigPlay.Once)));
        Assert.That(Shows("_loopWait"), Is.False, "It ends.");
        Assert.That(Waits(), Is.EqualTo((0, 0)), "They are cleared.");
        await Click("_undoButton");
        Assert.That(Shows("_loopWait"), Is.True, "It starts over again.");
        Assert.That(Waits(), Is.EqualTo((1250, 1333)), "They are back.");

        // A second loop on the same part plays with the first.
        await Click("_newLoop");
        Assert.That(Shows("_loopFollow"), Is.True, "There is one to follow.");
        Assert.That(Control<OptionButton>("_loopLeader").ItemCount, Is.EqualTo(2), "None, and that one.");
        await Client.WaitAssertion(() =>
        {
            var panel = Control<Control>("_posePanel");
            _window.Measure(new Vector2(1240, 690));
            _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1240, 690)));
            foreach (var row in new[] { Control<Control>("_loopWait"), Control<Control>("_loopFollow") })
            {
                Assert.That(row.Width, Is.LessThanOrEqualTo(panel.Width + 1), "It isn't cut off.");
            }
        });
        await Client.WaitPost(() => Choose(Control<OptionButton>("_loopLeader"), 1));
        await RunTicks(2);
        Assert.That(Loop(1).Follows, Is.Zero, "It follows the first.");
        Assert.That(Control<OptionButton>("_loopLeader").SelectedId, Is.EqualTo(1), "The list says so.");
        Assert.That(Shows("_loopWait"), Is.False, "It has no waits of its own.");
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Loop, 0));
        Assert.That(Shows("_loopFollow"), Is.False, "One that is followed follows none.");
        Assert.That(Shows("_loopWait"), Is.True, "It waits.");
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => loop.When = BodyRigWhen.Button));
        Assert.That(Loop(1).Follows, Is.EqualTo(-1), "One with a button isn't followed.");
        await Click("_undoButton");
        Assert.That(Loop(1).Follows, Is.Zero, "It is again.");
        await Click("_dropPose");
        Assert.That(Loop().Follows, Is.EqualTo(-1), "The one it followed is gone.");
        await Click("_undoButton");
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        // Played by itself it doesn't wait; a doll that stands does.
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Loop, 0));
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => (loop.ShortestWait, loop.LongestWait) = (300000, 300000)));
        await Click("_playMotion");
        await RunTicks(30);
        await Client.WaitAssertion(() => Assert.That(bodies.StepOf(Dolls[0]!.Value, 0), Is.EqualTo(1), "It plays."));
        for (var i = 0; i < 20; i++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() => Assert.That(bodies.StepOf(Dolls[0]!.Value, 0), Is.EqualTo(1), "Without a wait."));
        }

        await Client.WaitPost(() => _window.PickPose(-1));
        // Its first wait may be next to nothing once, but not each time.
        var rested = new HashSet<int>();
        for (var i = 0; i < 3; i++)
        {
            await Client.WaitPost(() => _window.PickPose(0));
            await Client.WaitPost(() => _window.PickPose(-1));
            await RunTicks(5);
            await Client.WaitPost(() => rested.Add(bodies.StepOf(Dolls[0]!.Value, 0)));
        }

        Assert.That(rested, Does.Contain(0), "It waits, for minutes.");
        await Call("EditPose", (Action<BodyRigAnimation>) (loop => (loop.ShortestWait, loop.LongestWait) = (0, 0)));
        await Client.WaitPost(() => _window.PickPose(-1));
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(bodies.StepOf(Dolls[0]!.Value, 0), Is.Not.Zero, "The doll at rest plays its loops."));
    }

    /// <summary>Picks from a list as clicking on an item does.</summary>
    private static void Choose(OptionButton list, int id)
    {
        var picked = (Action<OptionButton.ItemSelectedEventArgs>) typeof(OptionButton).GetField("OnItemSelected", Private)!.GetValue(list);
        picked!.Invoke(new OptionButton.ItemSelectedEventArgs(id, list));
    }

    /// <summary>Types a number in a box and leaves it, or only leaves it for null.</summary>
    private async Task Enter(string field, string text)
    {
        await Client.WaitPost(() =>
        {
            var line = Control<FloatSpinBox>(field).Children.OfType<LineEdit>().Single();
            var left = (Action<LineEdit.LineEditEventArgs>) typeof(LineEdit).GetField("OnFocusExit", Private)!.GetValue(line);
            left!.Invoke(new LineEdit.LineEditEventArgs(line, text ?? line.Text));
        });
        await RunTicks(2);
    }

    /// <summary>A player makes poses of their own: named, with frames, and with what comes after the last of them.</summary>
    [Test]
    public async Task MakesPoses()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await RunTicks(10);
        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Right);
        await Pick(StudioPick.Part(leg));
        Assert.That(Control<Control>("_poseSettings").Visible, Is.False, "The walk has no name.");
        await Click("_newPose");
        await Click("_newPose");
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Pose), Is.EqualTo(2));
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Pose, 1)!.Name, Is.Not.EqualTo(Doc.Body!.Animation(BodyRigTrigger.Pose)!.Name));
        Assert.That(Control<OptionButton>("_motionPick").ItemCount, Is.EqualTo(5), "The walk, the run, the talk and both poses.");
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(2));
        Assert.That(Control<Control>("_poseSettings").VisibleInTree, Is.True);

        async Task Rename(string name)
        {
            await Client.WaitPost(() => Control<LineEdit>("_poseName").Text = name);
            await Call("RenamePose");
        }

        BodyRigAnimation Pose(int number) => Doc.Body!.Animation(BodyRigTrigger.Pose, number)!;

        await Rename("Bow");
        Assert.That(Pose(1).Name, Is.EqualTo("Bow"));
        await Rename(" ");
        Assert.That(Pose(1).Name, Is.EqualTo("Bow"));
        await Rename(Pose(0).Name.ToUpperInvariant());
        Assert.That(Pose(1).Name, Is.EqualTo("Bow"), "Another pose has that name.");
        Assert.That(Control<LineEdit>("_poseName").Text, Is.EqualTo("Bow"));
        await Click("_poseStays");
        Assert.That(Pose(1).Stays, Is.True);
        Assert.That(Pose(0).Stays, Is.False);
        await Call("EditPose", (Action<BodyRigAnimation>) (pose => pose.Play = BodyRigPlay.Once));

        // What is moved in one pose moves in no other and not in the standing body.
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        await Call("Arrow", 0, -1);
        Assert.That(BodyRigPose.Moves(Doc.Body!, Pose(1).Frames[0])[leg][0], Is.EqualTo(new Vector2i(0, -1)));
        Assert.That(Pose(0).Frames[0].Parts, Is.Empty);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Draw));
        await RunTicks(2);
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        Assert.That(Pose(1).Frames[0].Get(leg)!.Pixels, Is.Not.Null);
        await Click("_addPose");
        Assert.That(Pose(1).Frames, Has.Count.EqualTo(2));
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        // The dolls show the pose picked; played, one that ends is played again.
        await RunTicks(40);
        await Client.WaitAssertion(() =>
        {
            Assert.That(bodies.PoseOf(Dolls[0]!.Value)?.Number, Is.EqualTo(1));
            Assert.That(bodies.PoseOf(Dolls[0]!.Value)?.Index, Is.EqualTo(1));
        });
        await Click("_playMotion");
        var seen = new HashSet<int>();
        for (var i = 0; i < 120; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => seen.Add(bodies.PoseOf(Dolls[0]!.Value)?.Index ?? -1));
        }

        Assert.That(seen, Is.EquivalentTo(new[] { 0, 1, -1 }));

        // Kept as unsaved work, poses come back; undone, they go.
        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Poser").Encode());
        Assert.That(draft?.Body?.Animation(BodyRigTrigger.Pose, 1)?.Name, Is.EqualTo("Bow"));
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Walk, 0));
        Assert.That(Control<Control>("_makeMotion").Visible, Is.True);
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Pose, 1));
        await Click("_dropPose");
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Pose), Is.EqualTo(1));
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(1));
        await Click("_dropPose");
        Assert.That(Doc.Body!.Animations, Is.Empty);
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.Zero);
        await Click("_undoButton");
        await Click("_undoButton");
        Assert.That(Pose(1).Name, Is.EqualTo("Bow"));
        while (Doc.Body!.Count(BodyRigTrigger.Pose) < BodyRigRules.MaxPosesCap)
        {
            await Call("NewPose");
        }

        Assert.That(Control<Button>("_newPose").Disabled, Is.True);
        await Call("NewPose");
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Pose), Is.EqualTo(BodyRigRules.MaxPosesCap));
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);
    }

    /// <summary>A player has poses start from others, and gives a walk and a run their strides. The dolls go from pose to pose, over ground.</summary>
    [Test]
    public async Task MakesTheFlow()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await RunTicks(10);
        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Right);
        await Pick(StudioPick.Part(leg));
        BodyRigAnimation Pose(int number) => Doc.Body!.Animation(BodyRigTrigger.Pose, number)!;

        // Three poses of two frames, held.
        for (var pose = 0; pose < 3; pose++)
        {
            await Click("_newPose");
            await Call("EditPose", (Action<BodyRigAnimation>) (made => made.Play = BodyRigPlay.Hold));
            await Click("_addPose");
        }

        var from = Control<OptionButton>("_poseFrom");
        Assert.That((from.ItemCount, from.SelectedId), Is.EqualTo((3, 0)), "Standing, and the other two.");
        await Client.WaitPost(() => Choose(from, 2));
        Assert.That(Pose(2).From, Is.EqualTo(1), "The third starts from the second.");
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Pose, 1));
        await RunTicks(2);
        Assert.That((from.ItemCount, from.SelectedId), Is.EqualTo((2, 0)), "Not from what starts from it.");
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        // Played, the doll goes in through the pose before, and from one to the next.
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Pose, 2));
        await RunTicks(20);
        await Client.WaitPost(() => Invoke("SetPlayingMotion", true));
        var seen = await Watch(60);
        Assert.That(seen.SkipWhile(shown => shown is null or (2, _)).Take(4), Is.EqualTo(new (int, int)?[] { (1, 0), (1, 1), (2, 0), (2, 1) }), "In through the second.");
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Pose, 0));
        seen = await Watch(60);
        Assert.That(Control<BaseButton>("_playMotion").Pressed, Is.True, "It plays on.");
        Assert.That(seen.SkipWhile(shown => shown?.Item1 == 2 || shown == (1, 1)).Take(4), Is.EqualTo(new (int, int)?[] { (1, 0), null, (0, 0), (0, 1) }), "Out of them and into the first.");

        // One that ends has nothing start from it.
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Pose, 1));
        await Client.WaitPost(() => Choose(Control<OptionButton>("_posePlay"), (int) BodyRigPlay.Once));
        Assert.That((Pose(1).Play, Pose(2).From), Is.EqualTo((BodyRigPlay.Once, -1)), "The third starts from standing.");

        // The leg goes back by 4 pixels between two frames, and forward through the air.
        await Client.WaitPost(() => Choose(Control<OptionButton>("_motionPick"), 98));
        await RunTicks(2);
        Assert.That(Control<Control>("_strideRow").Visible, Is.False, "There is no run yet.");
        await Click("_makeMotion");
        await Click("_addPose");
        await Click("_addPose");
        var run = BodyRigData.WalkOf(-1, BodyRigGait.Run);
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk, run)?.Frames, Has.Count.EqualTo(3), "The run is made.");
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk), Is.Null, "And no walk.");
        Assert.That(Control<Control>("_strideRow").VisibleInTree, Is.True, "It can have a stride.");
        await Call("SuggestStride");
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk, run)!.Stride, Is.Zero, "Nothing moves yet.");
        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            var frames = body.Animation(BodyRigTrigger.Walk, run)!.Frames;
            (frames[0].Ensure(leg).X, frames[2].Ensure(leg).X) = (new[] { 0, 0, 4, -4 }, new[] { 0, 0, 2, -2 });
            frames[2].Ensure(leg).Y = new[] { -4, -4, -4, -4 };
        }));
        await Call("SuggestStride");
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk, run)!.Stride, Is.EqualTo(12), "It goes on in the air.");
        Assert.That(Control<FloatSpinBox>("_stride").Value, Is.EqualTo(12), "It is shown.");
        await Enter("_stride", "30");
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk, run)!.Stride, Is.EqualTo(30), "It can be set.");
        await Enter("_stride", null);
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk, run)!.Stride, Is.EqualTo(30), "It isn't lost.");
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        async Task<List<(int, int)?>> Watch(int ticks)
        {
            var shown = new List<(int, int)?>();
            for (var i = 0; i < ticks; i++)
            {
                await RunTicks(1);
                await Client.WaitPost(() =>
                {
                    (int, int)? now = bodies.PoseOf(Dolls[0]!.Value) is { } posed ? (posed.Number, posed.Index) : null;
                    if (shown.Count == 0 || shown[^1] != now)
                        shown.Add(now);
                });
            }

            return shown;
        }
    }

    private StudioMovement Choices => Client.ResolveDependency<IUserInterfaceManager>().GetUIController<CharacterStudioUIController>().Movement;

    private string Text(string key, params (string, object)[] arguments)
    {
        return Client.ResolveDependency<ILocalizationManager>().GetString(key, arguments);
    }

    private StudioMovementView Movement => Control<StudioMovementView>("_movement");

    /// <summary>Has the open body walk and run with feet that go back by as much as the stride says, and opens the view of it moving.</summary>
    private async Task TryMovement(StudioPath path, float speed)
    {
        await Click("_customButton");
        await RunTicks(5);
        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            foreach (var (gait, by) in new[] { (BodyRigGait.Walk, 3), (BodyRigGait.Run, 5) })
            {
                var walk = new BodyRigAnimation { Gait = gait, Stride = by * 4 };
                for (var i = 0; i < 4; i++)
                {
                    var frame = new BodyRigFrame();
                    // Three frames on the ground and one through the air, the other leg two frames later.
                    foreach (var (side, late) in new[] { (BodyRigSide.Left, 0), (BodyRigSide.Right, 2) })
                    {
                        var at = (i + late) % 4;
                        var x = at == 3 ? 0 : by - at * by;
                        var y = at == 3 ? -4 : 0;
                        var leg = frame.Ensure(body.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == side));
                        (leg.X, leg.Y) = (new[] { 0, 0, x, -x }, new[] { y, y, y, y });
                    }

                    walk.Frames.Add(frame);
                }

                body.Animations.Add(walk);
            }
        }));
        await RunTicks(20);
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);
        // It goes only as far as the test has it.
        (Choices.Path, Choices.Speed, Choices.Plays, Choices.Pose, Choices.Rate) = (path, speed, false, -1, 1);
        await Call("ShowMovement", true);
        await RunTicks(5);
        await Client.WaitPost(() => Movement.Go(0));
        Assert.That(Movement.VisibleInTree, Is.True);
    }

    [TearDown]
    public async Task ForgetMovement()
    {
        await Client.WaitPost(() =>
            (Choices.Path, Choices.Speed, Choices.Plays, Choices.Pose, Choices.Rate) = (StudioPath.East, StudioMovement.RunSpeed, true, -1, 1));
    }

    /// <summary>Has the body go on for some sixtieths of a second.</summary>
    private async Task Go(int steps, Action each = null)
    {
        for (var i = 0; i < steps; i++)
        {
            await Client.WaitPost(() => Movement.Go(1 / 60f));
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                Movement.Go(0);
                each?.Invoke();
            });
        }
    }

    /// <summary>The floor goes by under the body as fast as it moves, against the way it goes, and edits don't start it over.</summary>
    [Test]
    public async Task FloorGoesBy()
    {
        await TryMovement(StudioPath.East, StudioMovement.RunSpeed);
        await Go(60);
        Assert.That(Movement.Floor.X * 32, Is.EqualTo(-4.5 * 32).Within(0.1), "In a second it goes by as many pixels as the speed says.");
        Assert.That(Movement.Floor.Y, Is.Zero);
        Assert.That(Movement.Facing, Is.EqualTo(Direction.East));
        Assert.That(Movement.Feet.Length(), Is.LessThan(0.001f), "The feet are in the middle.");

        await Call("EditBody", (Action<BodyRigData>) (body => body.Parts[0].Name = "Another"));
        await RunTicks(20);
        await Go(1);
        Assert.That(Movement.Floor.X, Is.EqualTo(-4.5 * 61 / 60).Within(0.01), "It goes on from there.");
        await Client.WaitPost(() => Invoke("RebuildDolls"));
        await Go(1);
        Assert.That(Movement.Floor.X, Is.EqualTo(-4.5 * 62 / 60).Within(0.01), "With another doll, too.");

        foreach (var (path, x, y) in new[] { (StudioPath.West, 1, 0), (StudioPath.North, 0, 1), (StudioPath.South, 0, -1) })
        {
            Choices.Path = path;
            await Client.WaitPost(() => Movement.Restart());
            await Go(20);
            Assert.That(Movement.Floor.X, Is.EqualTo(x * 1.5).Within(0.01), $"{path}");
            Assert.That(Movement.Floor.Y, Is.EqualTo(y * 1.5).Within(0.01), $"{path}");
            Assert.That(Movement.Facing.ToString(), Is.EqualTo(path.ToString()));
        }
    }

    /// <summary>In a circle the body goes round clockwise over the floor that stands still, and faces the way it goes.</summary>
    [Test]
    public async Task CirclesOnTheFloor()
    {
        await TryMovement(StudioPath.Circle, StudioMovement.RunSpeed);
        var start = Movement.Feet;
        var faced = new List<Direction> { Movement.Facing };
        var last = Movement.Feet;
        var sides = 0f;
        var round = 0;
        await Go(150, () =>
        {
            var feet = Movement.Feet;
            var by = feet - last;
            last = feet;
            Assert.That(Movement.Floor, Is.EqualTo((0d, 0d)), "The floor stands still.");
            Assert.That(Math.Max(Math.Abs(feet.X), Math.Abs(feet.Y)), Is.LessThan(1.5f), "The feet are on it.");
            sides = Math.Max(sides, feet.Length());
            // Where it is clear which way that is.
            if (Math.Abs(by.X) > Math.Abs(by.Y) * 1.5f)
                Assert.That(Movement.Facing, Is.EqualTo(by.X > 0 ? Direction.East : Direction.West), $"At {feet}.");
            else if (Math.Abs(by.Y) > Math.Abs(by.X) * 1.5f)
                Assert.That(Movement.Facing, Is.EqualTo(by.Y > 0 ? Direction.South : Direction.North), $"At {feet}.");

            if (faced[^1] != Movement.Facing)
                faced.Add(Movement.Facing);

            if (Movement.Gone > MathF.Tau * sides * (round + 1))
            {
                round++;
                Assert.That((feet - start).Length(), Is.LessThan(0.15f), "It is back where it began.");
            }
        });
        Assert.That(round, Is.GreaterThanOrEqualTo(1));
        Assert.That(sides, Is.GreaterThan(0.5f));
        Assert.That(faced.Take(5), Is.EqualTo(new[] { Direction.East, Direction.South, Direction.West, Direction.North, Direction.East }), "Clockwise from the top.");
    }

    /// <summary>The body goes over from its walk to its run by its speed, and in a pose with the pose's own.</summary>
    [Test]
    public async Task GaitGoesBySpeed()
    {
        await TryMovement(StudioPath.East, StudioMovement.WalkSpeed);
        await Go(30);
        Assert.That(Movement.Walk, Is.EqualTo(BodyRigData.WalkOf(-1)));
        Assert.That(Control<Label>("_movementGait").Text, Is.EqualTo(Text("wg-character-studio-motion-walk")));
        await Call("SetMovementSpeed", StudioMovement.RunSpeed);
        await Go(60);
        Assert.That(Movement.Walk, Is.EqualTo(BodyRigData.WalkOf(-1, BodyRigGait.Run)));
        Assert.That(Control<Label>("_movementGait").Text, Is.EqualTo(Text("wg-character-studio-motion-run")));
        await Call("SetMovementSpeed", 3.2f);
        await Go(60);
        Assert.That(Movement.Walk, Is.EqualTo(BodyRigData.WalkOf(-1, BodyRigGait.Run)), "In between it goes on as it did.");
        await Call("SetMovementSpeed", 20f);
        Assert.That(Choices.Speed, Is.EqualTo(3.2f), "Nothing goes that fast.");

        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Crouch", Play = BodyRigPlay.Hold, Stays = true };
            pose.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 0, Y = new[] { 1, 1, 1, 1 } } } });
            body.Animations.Add(pose);
            var crawl = new BodyRigAnimation { Pose = 0 };
            crawl.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 0, Y = new[] { 2, 2, 2, 2 } } } });
            body.Animations.Add(crawl);
        }));
        await RunTicks(20);
        var stance = Control<OptionButton>("_movementStance");
        Assert.That(stance.ItemCount, Is.EqualTo(2));
        await Client.WaitPost(() => Choose(stance, 1));
        await Go(60);
        Assert.That(Movement.Walk, Is.EqualTo(BodyRigData.WalkOf(0)), "It crawls.");
        await Call("EditBody", (Action<BodyRigData>) (body => body.RemoveAnimations(animation => animation.Trigger == BodyRigTrigger.Pose)));
        await RunTicks(20);
        await Go(30);
        Assert.That((Choices.Pose, stance.SelectedId), Is.EqualTo((-1, 0)), "Without the pose it stands up.");
        Assert.That(Movement.Walk, Is.EqualTo(BodyRigData.WalkOf(-1, BodyRigGait.Run)));
    }

    /// <summary>Feet leave one spot for each step with the right stride, and a streak with a wrong one. The view says which it is.</summary>
    [Test]
    public async Task FootMarksShowSlides()
    {
        await TryMovement(StudioPath.East, StudioMovement.RunSpeed);
        await Go(90);
        Assert.That(Spread(), Is.LessThanOrEqualTo(1), "The feet keep still.");
        Assert.That(Says(), Is.EqualTo(Text("wg-character-studio-movement-still")));
        Assert.That(Movement.Marks.Max(mark => mark.Round) - Movement.Marks.Min(mark => mark.Round), Is.LessThanOrEqualTo(2), "Old ones fade.");

        await Stride(40);
        await Go(90);
        Assert.That(Spread(), Is.GreaterThan(4), "They slide.");
        Assert.That(Says(), Is.EqualTo(Text("wg-character-studio-movement-slides", ("pixels", 20), ("stride", 20))));

        await Call("SetMovementStride", 21);
        await RunTicks(20);
        Assert.That(Doc.Body!.Animation(BodyRigTrigger.Walk, BodyRigData.WalkOf(-1, BodyRigGait.Run))!.Stride, Is.EqualTo(21), "The view sets the stride of what it shows.");
        Assert.That(Control<FloatSpinBox>("_movementStride").Value, Is.EqualTo(21));

        // Beside the panel, it only sets the stride of a walk that the panel doesn't.
        await Client.WaitAssertion(() =>
        {
            _window.PickMotion(BodyRigTrigger.Walk, BodyRigData.WalkOf(-1, BodyRigGait.Run));
            Assert.That(Control<FloatSpinBox>("_stride").Value, Is.EqualTo(21), "The panel says the same.");
            Assert.That(Control<Control>("_movementStrideRow").Visible, Is.True, "It has the place of the panel.");
            LayoutContainer.SetPosition(_window, new Vector2(_window.Parent!.Width - _window.SetSize.X, 0));
            var size = _window.SetSize;
            Invoke("Widen", true, new Vector2(40, 0));
            Assert.That(_window.SetSize.X, Is.EqualTo(size.X + 40));
            Assert.That(_window.Position.X + _window.SetSize.X, Is.LessThanOrEqualTo(Math.Max(_window.Parent!.Width, _window.SetSize.X) + 0.5f), "It grew off the screen.");
            Invoke("Widen", false, new Vector2(40, 0));
            var beside = typeof(CharacterStudioWindow).GetField("_movementBeside", Private)!;
            beside.SetValue(_window, true);
            Invoke("SayMovement");
            Assert.That(Control<Control>("_movementStrideRow").Visible, Is.False);
            _window.PickMotion(BodyRigTrigger.Talk, 0);
            Assert.That(Control<Control>("_movementStrideRow").Visible, Is.True, "Neither has the stride of the walk that is shown.");
            _window.PickMotion(BodyRigTrigger.Walk, BodyRigData.WalkOf(-1, BodyRigGait.Run));
            Assert.That(Control<Control>("_movementStrideRow").Visible, Is.False);
            _window.SetRoom(StudioRoom.Paint);
            Assert.That(Control<Control>("_movementStrideRow").Visible, Is.True, "The panel is of another room.");
            _window.SetRoom(StudioRoom.Animate);
            Assert.That(Control<Control>("_movementStrideRow").Visible, Is.False);
            beside.SetValue(_window, false);

            // One made as wide as the screen stays on it, and is as wide as it was after.
            var wide = _window.Parent!.Width - 10;
            _window.SetSize = new Vector2(wide, size.Y);
            Invoke("Widen", true, new Vector2(40, 0));
            Assert.That(_window.SetSize.X, Is.EqualTo(_window.Parent!.Width).Within(0.01f));
            Invoke("Widen", false, new Vector2(40, 0));
            Assert.That(_window.SetSize.X, Is.EqualTo(wide).Within(0.01f));
            _window.SetSize = size;
        });

        await Stride(0);
        await Go(10);
        Assert.That(Says(), Is.EqualTo(Text("wg-character-studio-movement-timed", ("stride", 20))));

        string Says() => Control<RichTextLabel>("_movementSays").GetMessage();

        async Task Stride(int stride)
        {
            await Call("EditBody", (Action<BodyRigData>) (body => body.Animation(BodyRigTrigger.Walk, BodyRigData.WalkOf(-1, BodyRigGait.Run))!.Stride = stride));
            await RunTicks(20);
        }

        // How far apart the marks of one step are at most, in pixels.
        double Spread()
        {
            var steps = Movement.Marks.GroupBy(mark => (mark.Foot, mark.Stand)).Where(step => step.Count() > 1).ToList();
            Assert.That(steps.Select(step => step.Key.Foot).Distinct().Count(), Is.EqualTo(2), "Both feet leave marks.");
            return steps.Max(step => Math.Max(step.Max(mark => mark.X) - step.Min(mark => mark.X), step.Max(mark => mark.Y) - step.Min(mark => mark.Y))) * 32;
        }
    }

    /// <summary>A foot that stands as seen from one side may be in the air from the other, and leaves no mark there.</summary>
    [Test]
    public async Task FeetStandBySide()
    {
        await Click("_customButton");
        await RunTicks(5);
        var walk = new BodyRigAnimation();
        // On the ground in the first two frames facing east, and in the last two facing west.
        foreach (var (x, east, west) in new[] { (2, 0, -4), (-2, 0, -4), (2, -4, 0), (-2, -4, 0) })
        {
            var frame = new BodyRigFrame();
            foreach (var part in Enumerable.Range(0, Doc.Body!.Parts.Count).Where(part => Doc.Body.Parts[part].Kind == BodyRigKind.Leg))
            {
                var leg = frame.Ensure(part);
                (leg.X, leg.Y) = (new[] { 0, 0, x, -x }, new[] { 0, 0, east, west });
            }

            walk.Frames.Add(frame);
        }

        var steps = StudioBody.StepsOf(Doc.Body!, walk);
        Assert.That(steps.Feet, Is.EqualTo(2));
        for (var foot = 0; foot < steps.Feet; foot++)
        {
            for (var frame = 0; frame < 4; frame++)
            {
                Assert.That(steps.StandsAt(foot, frame, 2) != null, Is.EqualTo(frame < 2), $"Foot {foot} in frame {frame}, facing east.");
                Assert.That(steps.StandsAt(foot, frame, 3) != null, Is.EqualTo(frame >= 2), $"Foot {foot} in frame {frame}, facing west.");
                Assert.That(steps.StandsAt(foot, frame, 0), Is.Not.Null, "From the front it stands while it does from either side.");
                Assert.That(steps.StandsAt(foot, frame, 1), Is.Not.Null, "From behind, too.");
            }
        }
    }

    /// <summary>The marks are at the feet of a body that is taller than it is wide, also once only its height changes.</summary>
    [Test]
    public async Task FootMarksFollowTheHeight()
    {
        await TryMovement(StudioPath.East, StudioMovement.RunSpeed);
        var place = Movement.Place;
        Assert.That(place.Y, Is.LessThan(-0.2f), "The feet are below the middle of the body.");
        await Client.WaitPost(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var mover = (EntityUid) Value("_mover")!;
            var scale = CEntMan.GetComponent<SpriteComponent>(mover).Scale;
            sprites.SetScale(mover, new Vector2(scale.X, scale.Y * 1.2f));
            Movement.Go(0);
        });
        Assert.That(Movement.Place.Y, Is.EqualTo(place.Y * 1.2f).Within(0.001f), "The body stands higher over its feet.");
        Assert.That(Movement.Place.X, Is.EqualTo(place.X).Within(0.001f), "It is no wider.");
        await Go(30);
        Assert.That(Movement.Marks, Is.Not.Empty);
        Assert.That(Movement.Marks.Select(mark => Math.Abs(mark.Y) * 32), Is.All.LessThanOrEqualTo(2), "The marks are where the feet are.");
    }

    /// <summary>The body that moves is there only while the view is open, and stops when it is paused.</summary>
    [Test]
    public async Task MovementLeavesNoDoll()
    {
        await TryMovement(StudioPath.East, StudioMovement.RunSpeed);
        var first = (EntityUid) Value("_mover")!;
        Assert.That(CEntMan.EntityExists(first), Is.True);
        await RunTicks(20);
        Assert.That(Movement.Gone, Is.Zero, "It is paused.");
        Choices.Plays = true;
        await RunTicks(20);
        Assert.That(Movement.Gone, Is.GreaterThan(0), "It goes by itself.");

        await Call("ShowMovement", false);
        Assert.That(CEntMan.EntityExists(first), Is.False);
        Assert.That(Value("_mover"), Is.Null);
        var gone = Movement.Gone;
        await RunTicks(10);
        Assert.That(Movement.Gone, Is.EqualTo(gone), "Nothing moves while it is closed.");

        await Call("ShowMovement", true);
        var second = (EntityUid) Value("_mover")!;
        await Client.WaitPost(() => CloseStudio(_window));
        await RunTicks(2);
        Assert.That(CEntMan.EntityExists(second), Is.False, "It goes with the window.");
    }

    /// <summary>The view opens among the animations without anything of them cut off or pushed out, on the smallest screen.</summary>
    [Test]
    public async Task MovementFitsTheScreen()
    {
        await TryMovement(StudioPath.Circle, StudioMovement.RunSpeed);
        await Client.WaitAssertion(() =>
        {
            var size = new Vector2(1240, 690);
            Assert.That(Value("_movementBeside"), Is.False, "A test's screen has no room for a column.");
            var canvas = Control<Control>("_canvas");
            _window.SetSize = size;
            _window.Measure(size);
            _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
            var before = canvas.Size;
            Assert.That(before.X, Is.GreaterThanOrEqualTo(256));
            var panel = Control<Control>("_movementPanel");
            foreach (var control in Descendants(panel).Where(c => c.VisibleInTree))
            {
                var end = control.GlobalPosition - panel.GlobalPosition + control.Size;
                Assert.That(end.X, Is.LessThanOrEqualTo(panel.Size.X + 0.5f), $"{control} {control.ToolTip} is cut off.");
                Assert.That(end.Y, Is.LessThanOrEqualTo(panel.Size.Y + 0.5f), $"{control} {control.ToolTip} is cut off.");
                Assert.That(control.Size.X, Is.GreaterThanOrEqualTo(control.DesiredSize.X - 1), $"{control} {control.ToolTip} is squeezed.");
            }

            var low = panel.GlobalPosition - _window.GlobalPosition + panel.Size;
            Assert.That(low.Y, Is.LessThanOrEqualTo(size.Y), "All of it is on the screen.");
            Assert.That(Movement.Size.X, Is.GreaterThanOrEqualTo(192), "The floor is shown at twice its size.");
            Assert.That(Movement.Size.Y, Is.GreaterThanOrEqualTo(192), "The floor is shown at twice its size.");
            Assert.That(Control<Control>("_inspector").Visible, Is.False);
            Invoke("ShowMovement", false);
            _window.Measure(size);
            _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
            Assert.That(canvas.Size, Is.EqualTo(before), "The canvas is as large as without it.");
            Assert.That(Control<Control>("_inspector").Visible, Is.True);
            Invoke("ShowMovement", true);
            _window.SetRoom(StudioRoom.Check);
            Assert.That((Value("_movementOpen"), panel.Visible), Is.EqualTo((false, false)), "Another room takes its place.");
            Assert.That(Control<Control>("_inspector").Visible, Is.True);
        });
    }

    /// <summary>A player gives a kept pose a walk of its own, which starts from the pose.</summary>
    [Test]
    public async Task MakesTheWalkOfAPose()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await RunTicks(10);
        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Right);
        await Pick(StudioPick.Part(leg));
        await Click("_newPose");
        await Click("_newPose");
        var walk = BodyRigData.WalkOf(1);
        Assert.That(Control<Control>("_poseWalkRow").Visible, Is.False, "The pose isn't kept.");
        await OpenFolds();
        await Click("_poseStays");
        Assert.That(Control<Control>("_poseWalkRow").VisibleInTree, Is.True, "A kept pose can have a walk.");
        Assert.That(Control<Control>("_dropWalk").Visible, Is.False, "It has none yet.");
        Assert.That(Control<OptionButton>("_motionPick").ItemCount, Is.EqualTo(7), "The walk, the run, the talk, both poses and the walk and the run of one.");

        // The most rows the panel has for a pose leave the canvas its room.
        await Client.WaitAssertion(() =>
        {
            _window.SetSize = new Vector2(1240, 690);
            _window.Measure(new Vector2(1240, 690));
            _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1240, 690)));
            var panel = Control<Control>("_posePanel");
            foreach (var row in panel.Children.Where(c => c.Visible).SelectMany(c => c.Children).Where(c => c.VisibleInTree))
            {
                Assert.That(row.Position.X + row.Width, Is.LessThanOrEqualTo(panel.Width + 1), $"{row} is cut off.");
            }

            Assert.That(Control<Control>("_canvas").Size.X, Is.GreaterThanOrEqualTo(256), "The canvas has room to draw in.");
        });

        // Its first frame is the pose's last, redrawn art included.
        await Client.WaitPost(() => _window.SetMode(StudioMode.Draw));
        await RunTicks(2);
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        var drawn = Doc.Body!.Frames(BodyRigTrigger.Pose, 1)![0].Get(leg)?.Pixels;
        Assert.That(drawn, Is.Not.Null, "The leg is drawn anew in the pose.");
        await Click("_poseWalk");
        List<BodyRigFrame> Frames() => Doc.Body!.Frames(BodyRigTrigger.Walk, walk)!;
        Assert.That(Frames(), Has.Count.EqualTo(1), "It has its first frame.");
        Assert.That(Frames()[0].Get(leg)!.Pixels, Is.EqualTo(drawn), "It starts as the pose ends.");
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Walk), Is.Null, "The standing body has no walk.");
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(201), "The walk is picked.");
        Assert.That(Control<Control>("_poseSettings").Visible, Is.False, "A walk has no name.");
        await Click("_addPose");
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        await Call("Arrow", 0, -1);
        Assert.That(Frames()[1].Get(leg)!.Y[0], Is.EqualTo(-1), "The second frame is worked on.");
        Assert.That(Frames()[0].Get(leg)!.Y[0], Is.Zero, "The first isn't.");
        Assert.That(Control<Button>("_errorButton").Visible, Is.False, Control<StudioText>("_errorText").Text);

        // The dolls show it and play it.
        await RunTicks(40);
        await Client.WaitAssertion(() =>
        {
            var posed = bodies.PoseOf(Dolls[0]!.Value);
            Assert.That((posed?.Trigger, posed?.Number, posed?.Index), Is.EqualTo(((BodyRigTrigger?) BodyRigTrigger.Walk, (int?) walk, (int?) 1)), "The frame picked.");
        });
        await Click("_playMotion");
        var seen = new HashSet<(int, int)>();
        for (var i = 0; i < 60; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                if (bodies.PoseOf(Dolls[0]!.Value) is { } posed)
                    seen.Add((posed.Number, posed.Index));
            });
        }

        Assert.That(seen, Is.EquivalentTo(new[] { (walk, 0), (walk, 1) }), "It plays all of its frames and no other's.");

        // Kept as unsaved work and as a file.
        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Rearer").Encode());
        Assert.That(draft?.Body?.Frames(BodyRigTrigger.Walk, walk), Has.Count.EqualTo(2), "A draft keeps it.");
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(Doc.Body!, true), Content.Client._WG.BodyRig.BodyRigPixels.Read)?.Frames(BodyRigTrigger.Walk, walk),
            Has.Count.EqualTo(2), "A file keeps it.");

        // While it has a walk the pose stays a kept one.
        await Click("_poseWalk");
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(2), "Back at the pose.");
        Assert.That(Control<CheckBox>("_poseStays").Disabled, Is.True, "Its walk would be lost.");
        await Click("_poseWalk");
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(201), "And at the walk again.");
        Assert.That(Frames(), Has.Count.EqualTo(2), "Nothing was added.");

        // Deleted and brought back.
        await Click("_dropWalk");
        Assert.That(Doc.Body!.Count(BodyRigTrigger.Walk), Is.Zero, "The walk is gone.");
        Assert.That(Control<OptionButton>("_motionPick").SelectedId, Is.EqualTo(2), "The pose is picked.");
        Assert.That(Control<CheckBox>("_poseStays").Disabled, Is.False, "Nothing is lost now.");
        await Click("_undoButton");
        Assert.That(Frames(), Has.Count.EqualTo(2), "It is back.");

        // It stays with its pose when the one before goes, and goes with its own.
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Pose, 0));
        await RunTicks(2);
        await Click("_dropPose");
        Assert.That(Doc.Body!.Frames(BodyRigTrigger.Walk, BodyRigData.WalkOf(0)), Has.Count.EqualTo(2), "The pose is the first now.");
        await Client.WaitPost(() => _window.PickMotion(BodyRigTrigger.Walk, BodyRigData.WalkOf(0)));
        await Call("EditBody", (Action<BodyRigData>) (body => body.RemoveAnimations(animation => animation.Trigger == BodyRigTrigger.Pose)));
        Assert.That(Doc.Body!.Animations, Is.Empty, "The walk went with its pose.");
        Assert.That(Control<Control>("_posePanel").VisibleInTree, Is.True, "The panel is still there.");
    }

    /// <summary>A part taken out of a body, added to another and mirrored there keeps its art, tree and order.</summary>
    [Test]
    public async Task PartsMoveBetweenBodies()
    {
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            var body = Doc.Body!;
            var arm = body.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Left);
            var limits = CEntMan.System<ClientBodyRigSystem>().Limits;
            var loose = StudioBody.Extract(body, arm);
            Assert.That(loose.Parts.Select(p => p.Kind), Is.EqualTo(new[] { BodyRigKind.Arm, BodyRigKind.Hand }));
            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(loose), limits), Is.Not.Null, "It isn't a body.");
            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(loose), limits with { Loose = true }), Is.Null, "It is a part.");

            var copy = StudioDocument.Copy(body);
            var first = StudioBody.Graft(copy, loose, 0);
            Assert.That(first, Is.EqualTo(body.Parts.Count));
            Assert.That(copy.Parts[first].Parent, Is.Zero);
            Assert.That(copy.Parts[first + 1].Parent, Is.EqualTo(first));
            Assert.That(copy.Parts[first].Pixels, Is.EqualTo(body.Parts[arm].Pixels));
            Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(body.Parts.Count), "The body it came from is as it was.");
            Assert.That(BodyRigRules.Validate(copy, limits), Is.Null);

            // Mirrored twice, it lies where it was.
            var twins = StudioDocument.Copy(body);
            var twin = StudioBody.Mirror(twins, arm, name => name);
            Assert.That(twins.Parts[twin].Side, Is.EqualTo(BodyRigSide.Right));
            var back = StudioBody.Mirror(twins, twin, name => name);
            Assert.That(twins.Parts[back].Pixels, Is.EqualTo(body.Parts[arm].Pixels));

            // A copy shows: it isn't under what it copies in every pixel.
            var doubled = StudioDocument.Copy(body);
            var second = StudioBody.Duplicate(doubled, arm, name => name);
            Assert.That(doubled.Parts[second].Pixels, Is.Not.EqualTo(body.Parts[arm].Pixels));
            Assert.That(doubled.Parts[second].Parent, Is.EqualTo(body.Parts[arm].Parent));

            var large = StudioDocument.Copy(body);
            StudioBody.Resize(large, BodyRigRules.MaxCanvas);
            Assert.That(StudioBody.Outgrows(body, large), Is.False, "Its art lies inside the frame.");
            var torso = large.Parts[0].Pixels = (byte[]) large.Parts[0].Pixels.Clone();
            torso[BodyRigRules.PixelIndex(large.Canvas, 0, 0, 0) + 3] = 255;
            Assert.That(StudioBody.Outgrows(body, large), Is.True);
        });
    }

    /// <summary>A part is kept, added to another body, and shared with and kept by other players, like a body.</summary>
    [Test]
    public async Task PartsAreKeptAndShared()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        var arm = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Left);
        await Client.WaitPost(() =>
        {
            // Its own name, as other tests leave entries behind.
            Doc.EditBody(body => body.Parts[arm].Name = "Kept arm");
            _window.Pick(StudioPick.Part(arm));
        });
        await Click("_keepPart");
        await WaitFor(() => bodies.Library?.Any(e => e.Part && e.Name == "Kept arm") == true);
        var entry = bodies.Library!.FirstOrDefault(e => e.Part && e.Name == "Kept arm");
        Assert.That(entry, Is.Not.Null, Control<StudioText>("_status").Text);
        Assert.That(Control<OptionButton>("_library").ItemCount, Is.EqualTo(bodies.Library!.Count(e => !e.Part && e.ListedFor(null))
            + CEntMan.System<CustomMarkingSystem>().Library!.Count(m => m.OfferedTo(null))),
            "A part isn't a body to open.");

        // A profile can't wear a part.
        var server = SEntMan.System<ServerBodyRigSystem>();
        Task<BodyRigData> loading = default!;
        await Server.WaitPost(() => loading = server.GetBody(entry!.Hash));
        await WaitFor(() => loading.IsCompleted);
        Assert.That(await loading, Is.Null, "A part is no body.");

        await Client.WaitPost(() => _window.OpenBrowser());
        await RunTicks(5);
        var browser = _window.Browser!;
        await Client.WaitPost(() => browser.Show(StudioLibraryTab.MyParts));
        await RunTicks(10);
        Assert.That(browser.Count, Is.Positive);
        var count = Doc.Body!.Parts.Count;
        await Client.WaitAssertion(() =>
        {
            Assert.That(bodies.TryGetLoose(entry!.Hash, out var loose), Is.True);
            _window.AddLoose(loose!, entry.Name);
        });
        Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(count + 2));
        Assert.That(Doc.Body!.Parts[^1].Parent, Is.EqualTo(count));

        await Client.WaitPost(() => bodies.Publish(entry!.Id, true));
        await WaitFor(() => bodies.Library!.Any(e => e.Id == entry!.Id && e.Published));
        BodyRigSharedEvent shared = null;
        void OnShared(BodyRigSharedEvent ev) => shared = ev;
        await Client.WaitPost(() =>
        {
            bodies.SharedReceived += OnShared;
            bodies.RequestShared(true, "KEPT", 0);
        });
        await WaitFor(() => shared != null);
        Assert.That(shared!.Entries.Select(e => e.Hash), Does.Contain(entry!.Hash), "The search ignores case.");
        Assert.That(shared.Entries[0].Author, Is.EqualTo(ServerSession.Name));

        shared = null;
        await Client.WaitPost(() => bodies.RequestShared(false, "KEPT", 0));
        await WaitFor(() => shared != null);
        Assert.That(shared!.Entries, Is.Empty, "A part isn't listed with the bodies.");

        // Other players' parts show in the window, and an admin's block takes them off the list.
        await Client.WaitPost(() => browser.Show(StudioLibraryTab.Parts));
        await WaitFor(() => browser.Count > 0);
        Assert.That(browser.Count, Is.Positive);
        var block = Descendants(browser).OfType<Content.Client.UserInterface.Controls.ConfirmButton>()
            .Where(b => b.Text == Client.ResolveDependency<ILocalizationManager>().GetString("wg-character-studio-browser-block")).ToList();
        Assert.That(block, Has.Count.EqualTo(browser.Count), "Blocking asks to be sure.");
        Task<bool> blocking = default!;
        await Server.WaitPost(() => blocking = server.SetBlocked(entry.Hash, true, "test"));
        await WaitFor(() => blocking.IsCompleted);
        shared = null;
        await Client.WaitPost(() => bodies.RequestShared(true, "KEPT", 0));
        await WaitFor(() => shared != null);
        Assert.That(shared!.Entries, Is.Empty);
        await Server.WaitPost(() => blocking = server.SetBlocked(entry.Hash, false, "test"));
        await WaitFor(() => blocking.IsCompleted);
        await Client.WaitPost(() =>
        {
            bodies.SharedReceived -= OnShared;
            bodies.Delete(entry.Id);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(browser.IsOpen, Is.True));
    }

    /// <summary>
    /// What keeps the character from being saved is told apart from guesses, and only guesses can be on purpose. One that is
    /// isn't counted on the rail, whatever its part is called and wherever it is, until it is taken back.
    /// </summary>
    [Test]
    public async Task TasksAreSplit()
    {
        await Click("_customButton");
        await RunTicks(5);
        Assert.That((Lines("_mustFix"), Lines("_worthLook")), Is.EqualTo((new List<string>(), new List<string>())), "Nothing is left to do on a new body.");
        Assert.That(Control<Label>("_taskBadge").Text, Is.Empty);

        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            StudioBody.Add(body, 0, "First");
            StudioBody.Add(body, 0, "Second");
        }));
        await OpenRoom(StudioRoom.Check);
        var said = Text("wg-character-studio-task-empty", ("part", "Second"));
        Assert.That(Lines("_worthLook"), Has.Count.EqualTo(2).And.Contain(said));
        Assert.That((Control<Label>("_taskBadge").Text, Control<Label>("_taskBadge").FontColorOverride), Is.EqualTo(("2", (Color?) null)));

        await Client.WaitPost(() => Press(Control<Control>("_worthLook").Children.OfType<StudioTaskRow>().Single(row => row.Text == said).Answer!));
        Assert.That(Lines("_onPurpose"), Is.EqualTo(new[] { said }));
        Assert.That(Lines("_worthLook"), Has.Count.EqualTo(1));
        Assert.That(Control<Label>("_taskBadge").Text, Is.EqualTo("1"));

        // It goes with its part, also when one before it is gone or comes back.
        await Call("EditBody", (Action<BodyRigData>) (body => body.Parts[^1].Name = "Renamed"));
        Assert.That(Lines("_onPurpose"), Is.EqualTo(new[] { Text("wg-character-studio-task-empty", ("part", "Renamed")) }));
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.Remove(body, body.Parts.Count - 2)));
        Assert.That((Lines("_onPurpose").Count, Lines("_worthLook").Count), Is.EqualTo((1, 0)));
        Assert.That(Control<Label>("_taskBadge").Text, Is.Empty);
        await Click("_undoButton");
        Assert.That(Lines("_worthLook"), Is.EqualTo(new[] { Text("wg-character-studio-task-empty", ("part", "First")) }));
        Assert.That(Lines("_onPurpose"), Has.Count.EqualTo(1));

        // Nor does it matter where in the list it is moved, or what is merged into it.
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.Reorder(body, body.Parts.Count - 1, body.Parts.Count - 2)));
        Assert.That(Lines("_onPurpose"), Is.EqualTo(new[] { Text("wg-character-studio-task-empty", ("part", "Renamed")) }), "The answer went to another part.");
        await Client.WaitAssertion(() =>
        {
            var doc = new StudioDocument();
            var made = StudioDocument.Copy(Doc.Body!);
            var parent = StudioBody.Add(made, 0, "Parent");
            var patch = StudioBody.Add(made, parent, "Patch");
            made.Parts[patch].Pixels = (byte[]) made.Parts[0].Pixels.Clone();
            // The one merged comes before the one it goes in.
            StudioBody.Reorder(made, patch, parent);
            doc.NewBody(made, "Merged");
            int At(string name) => doc.Body!.Parts.FindIndex(p => p.Name == name);
            StudioTask On(string name) => new("about", false, At(name));
            doc.SetOnPurpose(On("Parent"), true);
            doc.EditBody(body => StudioBody.Merge(body, At("Patch"), Color.White, Color.White));
            Assert.That(At("Patch"), Is.EqualTo(-1));
            Assert.That(doc.IsOnPurpose(On("Parent")), Is.True, "The parent lost its answer to what was merged into it.");
            Assert.That(Enumerable.Range(0, doc.Body!.Parts.Count).Count(i => doc.IsOnPurpose(new StudioTask("about", false, i))), Is.EqualTo(1));
        });
        await Click("_undoButton");

        // A fault is told first, in red, and there is no saying that it is meant.
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.SetKind(body, body.Parts.Count - 1, BodyRigKind.Torso)));
        Assert.That(Lines("_mustFix"), Is.Not.Empty);
        Assert.That(Control<Control>("_mustFix").Children.OfType<StudioTaskRow>().All(row => row.Answer == null), Is.True);
        Assert.That(Control<Label>("_taskBadge").FontColorOverride, Is.Not.Null);
        Assert.That(Control<StudioText>("_errorText").Text, Is.EqualTo(Lines("_mustFix")[0]));
        await Client.WaitPost(() => Press(Control<Control>("_mustFix").Children.OfType<StudioTaskRow>().First().Go));
        Assert.That((_window.Room, _window.Picked), Is.EqualTo((StudioRoom.Build, StudioPick.Part(Doc.Body!.Parts.Count - 1))), "A line goes to its part.");
        await RunTicks(20);
        Assert.That(Value("_stale"), Is.True);
        await Click("_undoButton");
        await RunTicks(20);
        Assert.That(Value("_stale"), Is.False, "The dolls show the body again.");

        await OpenRoom(StudioRoom.Check);
        await Client.WaitPost(() => ((StudioFold) Value("_purposeFold")!).Open = true);
        await RunTicks(2);
        await Client.WaitPost(() => Press(Control<Control>("_onPurpose").Children.OfType<StudioTaskRow>().Single().Answer!));
        Assert.That((Lines("_onPurpose").Count, Lines("_worthLook").Count), Is.EqualTo((0, 2)), "It was taken back.");
    }

    /// <summary>What is on purpose is remembered for the body as it is saved, and in the draft of one that isn't. The body doesn't know.</summary>
    [Test]
    public async Task OnPurposeIsRemembered()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.Add(body, 0, "Blank")));
        await OpenRoom(StudioRoom.Check);
        var before = BodyRigCodec.Encode(Doc.Body!, true);
        await Call("Answer", 0, true);
        Assert.That(Lines("_onPurpose"), Has.Count.EqualTo(1));
        Assert.That(BodyRigCodec.Encode(Doc.Body!, true), Is.EqualTo(before));
        Assert.That(Client.CfgMan.GetCVar(CharacterStudioCVars.OnPurpose), Is.Empty, "The body isn't saved yet.");

        var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "Keeper").Encode())!;
        Assert.That(draft.Notes, Is.EqualTo(Doc.WriteNotes(false)).And.Count.EqualTo(1));
        Assert.That(draft.Character, Is.EqualTo("Keeper"));

        await Client.WaitPost(() => _window.Save(true, false));
        await WaitFor(() => _profile.BodyRig != null && Value("_saving") is false, 400);
        var entry = Doc.BodyEntry;
        Assert.That(entry, Is.Not.Zero, Control<StudioText>("_status").Text);
        Assert.That(Client.CfgMan.GetCVar(CharacterStudioCVars.OnPurpose), Does.StartWith(_profile.BodyRig![..16]));

        await Client.WaitPost(() =>
        {
            CloseStudio(_window);
            _window = Open();
        });
        await WaitFor(() => Doc.Body != null, 200);
        await OpenRoom(StudioRoom.Check);
        Assert.That((Lines("_onPurpose").Count, Lines("_worthLook").Count), Is.EqualTo((1, 0)));

        await Call("Answer", Tasks.FindIndex(task => !task.Blocks), false);
        Assert.That(Client.CfgMan.GetCVar(CharacterStudioCVars.OnPurpose), Is.Empty);
        await Client.WaitPost(() => bodies.Delete(entry));
        await RunTicks(10);
    }

    /// <summary>Answers go with the body as it is saved, also when it is changed on the way there or undone to it.</summary>
    [Test]
    public async Task OnPurposeGoesWithWhatIsSaved()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        string Kept() => Client.CfgMan.GetCVar(CharacterStudioCVars.OnPurpose);
        await Click("_customButton");
        await Call("EditBody", (Action<BodyRigData>) (body => StudioBody.Add(body, 0, "Blank")));
        await Call("Answer", 0, true);
        await Client.WaitPost(() =>
        {
            _window.Save(true, false);
            // Changed before the server answers.
            Invoke("EditBody", (Action<BodyRigData>) (body => body.Parts[0].Name = "Later"));
        });
        await WaitFor(() => _profile.BodyRig != null && Value("_saving") is false, 400);
        var entry = Doc.BodyEntry;
        Assert.That(Doc.BodyHash, Is.Null, "It was changed since.");
        Assert.That(Kept(), Does.StartWith(_profile.BodyRig![..16]), "What was saved has no answers.");

        // Taken back while it was changed, and then the change is undone.
        await Call("Answer", Tasks.FindIndex(task => !task.Blocks), false);
        Assert.That(Kept(), Is.Not.Empty, "It isn't the saved one that was answered for.");
        await Click("_undoButton");
        Assert.That(Doc.BodyHash, Is.EqualTo(_profile.BodyRig));
        Assert.That(Kept(), Is.Empty);
        await Client.WaitPost(() => bodies.Delete(entry));
        await RunTicks(10);
    }

    /// <summary>An answer about a marking is that marking's, is kept with it, and goes with its character.</summary>
    [Test]
    public async Task OnPurposeIsForOneMarking()
    {
        const string about = "wg-custom-marking-editor-erase-too-much";
        var controller = UiMan.GetUIController<CharacterStudioUIController>();
        await Client.WaitAssertion(() =>
        {
            var doc = new StudioDocument();
            var (first, second) = (doc.AddMarking(Marked('a')), doc.AddMarking(Marked('b')));
            doc.SetOnPurpose(new StudioTask(about, false, Marking: first), true);
            Assert.That(doc.IsOnPurpose(new StudioTask(about, false, Marking: first)), Is.True);
            Assert.That(doc.IsOnPurpose(new StudioTask(about, false, Marking: second)), Is.False, "It was answered for another marking.");
            var kept = doc.WriteNotes(true);
            Assert.That(kept, Has.Count.EqualTo(1));

            // The other one is open again first, and the notes on the one that isn't are left alone.
            var later = new StudioDocument();
            second = later.AddMarking(Marked('b'));
            later.ReadNotes(kept, true);
            Assert.That(later.IsOnPurpose(new StudioTask(about, false, Marking: second)), Is.False);
            Assert.That(later.WriteNotes(true), Is.EqualTo(kept));
            first = later.AddMarking(Marked('a'));
            Assert.That(later.IsOnPurpose(new StudioTask(about, false, Marking: first)), Is.True);
            later.SetOnPurpose(new StudioTask(about, false, Marking: first), false);
            Assert.That(later.WriteNotes(true), Is.Empty);

            // The slot is given to somebody new.
            var net = Client.ResolveDependency<Robust.Shared.Network.IClientNetManager>();
            CharacterStudioWindow.WriteNotes(Client.CfgMan, CharacterStudioWindow.DraftName(net, 3), kept);
            CharacterStudioWindow.WriteNotes(Client.CfgMan, CharacterStudioWindow.DraftName(net, 4), kept);
            controller.ForgetCharacter(3);
            Assert.That(StudioNotes.Read(Client.CfgMan.GetCVar(CharacterStudioCVars.OnPurpose), CharacterStudioWindow.DraftName(net, 3)), Is.Empty);
            Assert.That(StudioNotes.Read(Client.CfgMan.GetCVar(CharacterStudioCVars.OnPurpose), CharacterStudioWindow.DraftName(net, 4)), Is.EqualTo(kept));
        });

        static StudioMarking Marked(char hash) => new() { Hash = new string(hash, CustomMarkingRules.HashLength), Art = new CustomMarkingArt() };
    }

    /// <summary>Must Fix lists what saving refuses: art that isn't here, and not a drawing that nothing was drawn in yet.</summary>
    [Test]
    public async Task MustFixIsWhatSavingRefuses()
    {
        await RunTicks(5);
        await Client.WaitPost(() =>
        {
            // As many as fit, and one more that is still empty.
            while ((bool) Invoke("HasRoom", CustomMarkingPlacement.Skin)!)
            {
                var art = new CustomMarkingArt();
                art.SetPixel(0, 0, 10, 10, new SixLabors.ImageSharp.PixelFormats.Rgba32(255, 0, 0, 255));
                Doc.AddMarking(new StudioMarking { Art = art, Placement = CustomMarkingPlacement.Skin });
            }

            Doc.AddMarking(new StudioMarking { Art = new CustomMarkingArt(), Placement = CustomMarkingPlacement.Skin });
            Invoke("AfterEdit");
        });
        Assert.That(Lines("_mustFix"), Is.Empty, "Saving leaves out what is empty.");

        var hash = new string('c', CustomMarkingRules.HashLength);
        await Client.WaitPost(() =>
        {
            var worn = new CustomMarking(hash, CustomMarkingPlacement.Skin);
            Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Art = null, Hash = hash, Worn = worn, Placement = CustomMarkingPlacement.Hair });
            Invoke("AfterEdit");
        });
        Assert.That(Tasks.Count(task => task.Blocks), Is.EqualTo(1));
        var task = Tasks.Single(task => task.Blocks);
        Assert.That((task.Loc, task.Marking), Is.EqualTo(("wg-character-studio-error-art", (int?) Doc.Markings[0].Key)));
        await Client.WaitPost(() => _window.Save(true, false));
        Assert.That(Control<StudioText>("_status").Text, Is.EqualTo(Lines("_mustFix")[0]), "Saving says something else.");
    }

    /// <summary>The checklist doesn't ask about what is often meant, and still does about what is likely forgotten.</summary>
    [Test]
    public async Task GuessesSpareWhatIsNormal()
    {
        await Click("_customButton");
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var limits = CEntMan.System<ClientBodyRigSystem>().Limits;
            var plain = Doc.Body!;
            var arm = plain.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm);
            var leg = plain.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg);
            Assert.Multiple(() =>
            {
                Says("a tail whose front hangs from its back", body =>
                {
                    var back = Tail(body, 0, "Back", 1);
                    Tail(body, back, "Front", 0, 2, 3);
                });
                Says("an arm in two layers", body =>
                {
                    var layer = StudioBody.Duplicate(body, arm, name => $"{name} front");
                    Blank(body, layer, 1);
                    Blank(body, arm, 0);
                });
                Says("an arm behind the back", body =>
                {
                    // All of it is within the torso, as seen from behind.
                    Blank(body, arm, 0, 1, 2, 3);
                    var (x, y) = InTorso(body, 0);
                    Dot(body, arm, 1, 2 * body.FrameX + BodyRigRules.FrameSize - 1 - x, y);
                    Dot(body, arm, 2, x, y);
                });
                Says("a joint without art", body =>
                {
                    var joint = StudioBody.Add(body, 0, "Joint");
                    body.Parts[StudioBody.Add(body, joint, "Fin")].Pixels = (byte[]) body.Parts[0].Pixels.Clone();
                });
                Says("a joint with nothing drawn on it", body => StudioBody.Add(body, StudioBody.Add(body, 0, "Joint"), "Fin"), "empty", "empty");
                Says("a place for gear", body => body.Parts[StudioBody.Add(body, 0, "Strap")].Mount = "WGGearMountPack");
                Says("a halo on nothing", body =>
                {
                    var halo = StudioBody.Add(body, 0, "Halo");
                    (body.Parts[halo].Parent, body.Parts[halo].Pixels) = (-1, (byte[]) body.Parts[0].Pixels.Clone());
                });
                Says("a bare arm", body => body.Parts[arm].WearAll(BodyRigWear.None));
                Says("a bare arm before the clothes", body =>
                {
                    body.Parts[arm].WearAll(BodyRigWear.None);
                    Array.Fill(body.Parts[arm].Depth, BodyRigDepth.Front);
                });

                Says("a blank part", body => StudioBody.Add(body, 0, "Blank"), "empty");
                Says("a leg without a back", body => Blank(body, leg, 1), "empty-north");
                Says("a tail without a back", body => Tail(body, 0, "Tail", 0, 2, 3), "empty-north");
                Says("an arm before its clothes", body => Array.Fill(body.Parts[arm].Depth, BodyRigDepth.Front), "unreachable");
            });

            void Says(string what, Action<BodyRigData> change, params string[] expected)
            {
                var body = plain.Clone();
                change(body);
                Assert.That(StudioChecklist.Of(body, limits).Where(task => !task.Blocks).Select(task => task.Loc),
                    Is.EquivalentTo(expected.Select(name => $"wg-character-studio-task-{name}")), what);
            }

            // A tail that sticks out beside the body, in some of the facings.
            int Tail(BodyRigData body, int parent, string name, params int[] facings)
            {
                var tail = StudioBody.Add(body, parent, name);
                StudioBody.SetKind(body, tail, BodyRigKind.Tail);
                foreach (var facing in facings)
                {
                    for (var x = 0; x < 4; x++)
                    {
                        Dot(body, tail, facing, body.FrameX + x, body.FrameY + 20);
                    }
                }

                return tail;
            }

            void Blank(BodyRigData body, int part, params int[] facings)
            {
                foreach (var facing in facings)
                {
                    for (var i = 0; i < body.Canvas * body.Canvas; i++)
                    {
                        body.Parts[part].Pixels[BodyRigRules.PixelIndex(body.Canvas, facing, i % body.Canvas, i / body.Canvas) + 3] = 0;
                    }
                }
            }

            void Dot(BodyRigData body, int part, int facing, int x, int y)
            {
                body.Parts[part].Pixels[BodyRigRules.PixelIndex(body.Canvas, facing, x, y) + 3] = 255;
            }

            (int X, int Y) InTorso(BodyRigData body, int facing)
            {
                var at = StudioBody.Centre(body, 0, facing)!.Value;
                return ((int) at.X, (int) at.Y);
            }
        });
    }

    /// <summary>The boxes say what is on of the outfit picked. Taking something off makes it a custom one, and another outfit is whole again.</summary>
    [Test]
    public async Task OutfitsMatchTheirGarments()
    {
        await Click("_customButton");
        await OpenRoom(StudioRoom.Dress, StudioTab.Items);
        await RunTicks(5);
        var boxes = (Dictionary<string, CheckBox>) Value("_slotBoxes")!;
        var outfit = Control<OptionButton>("_outfit");
        var count = outfit.ItemCount;
        await AssertMatches();
        Assert.That(boxes["jumpsuit"].Pressed, Is.True);
        Assert.That((boxes["head"].Pressed, boxes["head"].Disabled), Is.EqualTo((false, true)), "Plain clothes have no hat.");

        await ClickSlot("jumpsuit");
        await AssertMatches();
        Assert.That(boxes["jumpsuit"].Pressed, Is.False);
        Assert.That((outfit.SelectedId, outfit.ItemCount), Is.EqualTo((10000, count + 1)), "It is a custom outfit now.");
        await ClickSlot("jumpsuit");
        await AssertMatches();
        Assert.That((outfit.SelectedId, outfit.ItemCount), Is.EqualTo((1, count)));

        await ClickSlot("shoes");
        for (var id = count - 1; id >= 0; id -= Math.Max(1, count / 6))
        {
            var picked = id;
            await Client.WaitPost(() => Choose(outfit, picked));
            await RunTicks(3);
            Assert.That((outfit.SelectedId, outfit.ItemCount), Is.EqualTo((picked, count)));
            Assert.That((HashSet<string>) Value("_stripped")!, Is.Empty);
            await AssertMatches();
        }

        async Task ClickSlot(string slot)
        {
            await Client.WaitPost(() =>
            {
                Control<StudioFold>("_garmentFold").Open = true;
            });
            await RunTicks(2);
            await ClickControl(boxes[slot]);
            await RunTicks(3);
        }

        async Task AssertMatches()
        {
            await Client.WaitAssertion(() =>
            {
                var inventory = CEntMan.System<InventorySystem>();
                foreach (var (slot, box) in boxes)
                {
                    Assert.That(inventory.TryGetSlotEntity(Dolls[0]!.Value, slot, out _), Is.EqualTo(box.Pressed), slot);
                }
            });
        }
    }

    /// <summary>Names as long as they get end in an ellipsis, say all of themselves when pointed at, and push nothing out of the panel.</summary>
    [Test]
    public async Task LongNamesFit([Values] bool small)
    {
        var name = new string('W', BodyRigRules.MaxNameLength);
        await Click("_customButton");
        await FillFrames();
        await Click("_addMarking");
        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            body.Parts.ForEach(part => part.Name = name);
            foreach (var animation in body.Animations.Where(animation => animation.Trigger is BodyRigTrigger.Pose or BodyRigTrigger.Loop))
            {
                animation.Name = name;
            }

            StudioBody.Add(body, 0, name);
        }));
        await OpenFolds();
        foreach (var (room, tab) in new[]
                 {
                     (StudioRoom.Paint, StudioTab.None), (StudioRoom.Build, StudioTab.Shape), (StudioRoom.Build, StudioTab.Abilities), (StudioRoom.Dress, StudioTab.Items),
                     (StudioRoom.Dress, StudioTab.Clothes), (StudioRoom.Animate, StudioTab.None), (StudioRoom.Check, StudioTab.None),
                 })
        {
            await Pick(StudioPick.Part(3));
            await Client.WaitPost(() =>
            {
                _window.SetRoom(room, tab);
                _window.SetSize = small ? new Vector2(1024, 576) : new Vector2(1264, 704);
            });
            await RunTicks(4);
            await Client.WaitAssertion(() =>
            {
                foreach (var scroll in Descendants(_window).OfType<ScrollContainer>().Where(s => s.VisibleInTree))
                {
                    foreach (var control in Descendants(scroll).Where(c => c.VisibleInTree && c is Button or OptionButton or RichTextLabel or StudioText))
                    {
                        Assert.That(control.GlobalPosition.X + control.Width, Is.LessThanOrEqualTo(scroll.GlobalPosition.X + scroll.Width + 0.5f), $"{control} {(control as StudioText)?.Text} in {room} {tab}");
                    }
                }

                var row = Control<StudioLayerTree>("_tree").Rows.First(r => r.Layer == StudioPick.Part(3));
                var shown = Descendants(row).OfType<StudioText>().First();
                Assert.That(shown.Shown, Does.EndWith("…"));
                Assert.That(row.ToolTip, Does.Contain(name));
            });
        }

        await OpenRoom(StudioRoom.Build, StudioTab.Shape);
        await Client.WaitPost(() => _window.Pick(StudioPick.Part(Doc.Body!.Parts.FindIndex(part => part.Parent >= 0))));
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            var attached = Control<StudioNames>("_attached");
            Assert.That(attached.Cut, Is.EqualTo(name));
            // Opened, it has all of each, to tell apart those that start the same.
            var entries = Descendants(attached.OptionsScroll).OfType<Button>().ToList();
            Assert.That(entries.Count(entry => entry.Text == name), Is.GreaterThan(1));
            Assert.That(entries.Select(entry => entry.Text), Has.None.Matches<string>(text => text.EndsWith('…')));
            Assert.That(CharacterStudioWindow.TipText(StudioTools.Get("attached"), _window.ToolRows["attached"], attached), Does.StartWith(name));
        });
    }

    /// <summary>The checklist goes to the body as it stands, as a frame has neither the modes nor the art a task is about.</summary>
    [Test]
    public async Task TasksLeaveTheFrame()
    {
        await Click("_customButton");
        await RunTicks(10);
        var leg = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg);
        await Pick(StudioPick.Part(leg));
        await Click("_makeMotion");
        foreach (var mode in new[] { StudioMode.Draw, StudioMode.Clothing, StudioMode.Anchors })
        {
            await Client.WaitAssertion(() =>
            {
                _window.PickPose(0);
                _window.SetMode(StudioMode.Arrange);
                Assert.That(Value("_pose"), Is.Zero);
                Invoke("GoTo", new StudioTask("wg-character-studio-task-empty", false, leg, 0, mode));
                Assert.That(Value("_pose"), Is.EqualTo(-1));
                Assert.That(Value("_mode"), Is.EqualTo(mode));
            });
            await RunTicks(2);
        }
    }

    /// <summary>Clothing and what a part can do are the same in every frame, so their rooms go to the standing body for it.</summary>
    [Test]
    public async Task ButtonsLeaveTheFrame([Values] bool mount)
    {
        await Click("_customButton");
        await RunTicks(10);
        var part = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg);
        if (mount)
            await Client.WaitPost(() => Doc.EditBody(body => body.Parts[part].Mount = "WGGearMountPack"));

        await Pick(StudioPick.Part(part));
        await Click("_makeMotion");
        await Client.WaitPost(() => _window.PickPose(0));
        await RunTicks(2);
        await OpenFolds();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Value("_pose"), Is.Zero);
            _window.SetRoom(mount ? StudioRoom.Build : StudioRoom.Dress, mount ? StudioTab.Abilities : StudioTab.Clothes);
            if (mount)
                Press(Control<Button>("_placeMount"));

            Assert.That(Value("_pose"), Is.EqualTo(-1));
            Assert.That(Value("_mode"), Is.EqualTo(mount ? StudioMode.Anchors : StudioMode.Clothing));
        });
    }

    /// <summary>An animation that plays stops when the panel it is stopped with goes.</summary>
    [Test]
    public async Task PlayingStopsWithItsPanel()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Click("_makeMotion");
        await Client.WaitAssertion(() =>
        {
            Invoke("SetPlayingMotion", true);
            Assert.That(Value("_playingMotion"), Is.True);
            _window.PickPose(-1);
            Invoke("SetPlayingMotion", true);
            _window.SetMode(StudioMode.Clothing);
        });
        await RunTicks(5);
        Assert.That(Control<Control>("_posePanel").Visible, Is.False);
        Assert.That(Value("_playingMotion"), Is.False);
    }

    /// <summary>What doesn't go on a doll isn't kept, nor are drawings that nothing wears any more.</summary>
    [Test]
    public async Task NothingIsLeftBehind()
    {
        var drafts = (HashSet<string>) typeof(CustomMarkingSystem).GetField("_drafts", Private)!
            .GetValue(CEntMan.System<CustomMarkingSystem>())!;
        var before = drafts.Count;
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await RunTicks(30);
        Assert.That(drafts, Has.Count.GreaterThan(before));
        await Client.WaitAssertion(() =>
        {
            var item = CEntMan.Spawn("Crowbar", Robust.Shared.Map.MapCoordinates.Nullspace);
            Invoke("Equip", CEntMan.System<InventorySystem>(), Dolls[0]!.Value, item, "nowhere");
            Assert.That(CEntMan.Deleted(item), Is.True);

            // Drawn on since the preview was last made.
            var old = (List<string>) Value("_oldDrafts")!;
            var art = new CustomMarkingArt();
            art.SetPixel(0, 0, 0, 0, new SixLabors.ImageSharp.PixelFormats.Rgba32(255, 0, 0, 255));
            old.Add(CEntMan.System<CustomMarkingSystem>().RegisterDraft(art)!);
            CloseStudio(_window);
            Assert.That(drafts, Has.Count.EqualTo(before));
        });
    }

    /// <summary>A marking opened from the library can be taken back, and stays through the steps made before it.</summary>
    [Test]
    public async Task LoadedMarkingsAreSteps()
    {
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Name = "Loaded" }));
        await Click("_saveButton");
        await WaitFor(() => !Doc.Markings[0].Unsaved);
        var entry = Doc.Markings[0].Entry!.Value;
        await Client.WaitAssertion(() =>
        {
            CloseStudio(_window);
            _window = Open();
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Doc.Markings, Is.Empty);
            Assert.That(Doc.CanUndo, Is.False);
            var items = (System.Collections.IList) Value("_items")!;
            var library = Control<OptionButton>("_library");
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i]!.GetType().GetProperty("Marking")!.GetValue(items[i]) is CustomMarkingEntry marking && marking.Hash == entry.Hash)
                    library.SelectId(i);
            }

            Invoke("LoadSelected");
            Assert.That(Doc.Markings.Select(m => m.Hash), Is.EqualTo(new[] { entry.Hash }));
            Assert.That(Doc.CanUndo, Is.True);
            Doc.Undo();
            Assert.That(Doc.Markings, Is.Empty);
            Doc.Redo();
            Assert.That(Doc.Markings.Select(m => m.Name), Is.EqualTo(new[] { "Loaded" }));
        });
    }

    private object Value(string field)
    {
        return typeof(CharacterStudioWindow).GetField(field, Private)!.GetValue(_window);
    }

    private object Invoke(string method, params object[] arguments)
    {
        var types = arguments.Select(argument => argument.GetType()).ToArray();
        return typeof(CharacterStudioWindow).GetMethod(method, Private, types)!.Invoke(_window, arguments);
    }

    private async Task Call(string method, params object[] arguments)
    {
        await Client.WaitPost(() => Invoke(method, arguments));
        await RunTicks(2);
    }

    /// <summary>Presses a button that may be scrolled out of sight.</summary>
    private static void Press(BaseButton button)
    {
        Assert.That(button.Disabled, Is.False);
        Assert.That(button.VisibleInTree, Is.True);
        var args = new BaseButton.ButtonEventArgs(button, new GUIBoundKeyEventArgs(Robust.Shared.Input.EngineKeyFunctions.UIClick,
            Robust.Shared.Input.BoundKeyState.Down, default, false, Vector2.Zero, Vector2.Zero));
        var pressed = (Action<BaseButton.ButtonEventArgs>) typeof(BaseButton).GetField("OnPressed", Private)!.GetValue(button);
        pressed!.Invoke(args);
    }

    /// <summary>A body goes to a file and back.</summary>
    [Test]
    public async Task BodiesAreFiles()
    {
        await Click("_customButton");
        var body = Doc.Body!;
        var arm = StudioBody.Extract(body, 2);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_window.ReadFile(BodyRigCodec.Encode(body, true)), Is.True);
            Assert.That(Doc.Body, Is.Not.SameAs(body));
            Assert.That(Doc.BodyEntry, Is.Zero);
            Assert.That(Doc.Body!.Parts.Select(p => p.Pixels), Is.EqualTo(body.Parts.Select(p => p.Pixels)));
            var count = Doc.Body!.Parts.Count;
            Assert.That(_window.ReadFile(BodyRigCodec.Encode(arm, true)), Is.True);
            Assert.That(Doc.Body!.Parts, Has.Count.EqualTo(count + arm.Parts.Count), "A part is added to the body.");
            Assert.That(_window.ReadFile(new byte[] { 1, 2, 3 }), Is.False);
            Assert.That(_window.ReadFile(Array.Empty<byte>()), Is.False);
        });
    }

    /// <summary>Answers that the body with unsaved work may be replaced.</summary>
    private void Replace()
    {
        var prompt = Windows<StudioReplaceWindow>().Single();
        var text = Loc.GetString("wg-character-studio-replace-open");
        Press(Descendants(prompt).OfType<Button>().Single(b => b.Text == text));
        Assert.That(Windows<StudioReplaceWindow>(), Is.Empty);
    }

    /// <summary>No other body takes the place of one with unsaved work unasked.</summary>
    [Test]
    public async Task UnsavedBodiesAreNotReplaced()
    {
        await Click("_customButton");
        var file = BodyRigCodec.Encode(Doc.Body!, true);
        await Client.WaitAssertion(() =>
        {
            Doc.EditBody(body => body.Parts[0].Name = "Worked on");
            var body = Doc.Body!;
            Assert.That(_window.ReadFile(file), Is.True);
            Assert.That(Doc.Body, Is.SameAs(body), "It was replaced unasked.");
            Windows<StudioReplaceWindow>().Single().Close();
            Assert.That(Doc.Body, Is.SameAs(body));

            Assert.That(_window.ReadFile(file), Is.True);
            Replace();
            Assert.That(Doc.Body!.Parts[0].Name, Is.Not.EqualTo("Worked on"));
            var opened = Doc.Body;
            Assert.That(_window.ReadFile(file), Is.True);
            Assert.That(Windows<StudioReplaceWindow>(), Is.Empty, "Nothing was done to this one.");
            Assert.That(Doc.Body, Is.Not.SameAs(opened));

            Doc.Undo();
            Doc.Undo();
            Assert.That(Doc.Body, Is.SameAs(body), "It can still be undone.");
            Invoke("MakeSpecies");
            Assert.That(Doc.Body, Is.SameAs(body));
        });
        var window = _window;
        await Client.WaitPost(() => CloseStudio(window));
        Assert.That(Windows<StudioReplaceWindow>(), Is.Empty, "The prompt outlived the studio.");
        await Client.WaitPost(() => _window = Open());
    }

    /// <summary>One item the server refuses is named, and the rest is saved and worn all the same.</summary>
    [Test]
    public async Task RefusedMarkingsHoldUpNothing()
    {
        await Click("_customButton");
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Name = "Refused" }));
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CustomMarkingCVars.Enabled, false));
        try
        {
            // Asked directly, as the studio has no reason of its own to leave it out.
            await Client.WaitPost(() => _window.Save(true, true));
            await WaitFor(() => Value("_saving") is false, 1500);
            Assert.Multiple(() =>
            {
                Assert.That(Doc.BodyUnsaved, Is.False, Control<StudioText>("_status").Text);
                Assert.That(_profile.BodyRig, Is.EqualTo(Doc.BodyHash));
                Assert.That(Doc.Markings[0].Unsaved, Is.True);
                Assert.That(Control<StudioText>("_status").Text, Does.Contain("Refused"));
                Assert.That(_window.IsOpen, Is.True, "It closed over what isn't saved.");
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CustomMarkingCVars.Enabled, true));
            await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Delete(Doc.BodyEntry));
            await RunTicks(10);
        }
    }

    /// <summary>A saved marking erased to nothing is named before anything is sent, and stays on the character.</summary>
    [Test]
    public async Task BlankMarkingsAreNamed()
    {
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Name = "Blank" }));
        await Client.WaitPost(() => _window.Save(true, false));
        await WaitFor(() => Value("_saving") is false && !Doc.Markings[0].Unsaved, 400);
        var entry = Doc.Markings[0].Entry!.Value;
        await Client.WaitPost(() =>
        {
            Doc.EditMarking(Doc.Markings[0].Key, m => m with { Art = new CustomMarkingArt(), Hash = null });
            _window.Pick(StudioPick.Body);
            _window.Save(true, true);
        });
        Assert.Multiple(() =>
        {
            Assert.That(Value("_saving"), Is.False);
            Assert.That(_window.IsOpen, Is.True);
            Assert.That(Control<StudioText>("_status").Text, Does.Contain("Blank"));
            Assert.That(Value("_pick"), Is.EqualTo(StudioPick.Marking(Doc.Markings[0].Key)));
            Assert.That(_profile.CustomMarkings.Select(m => m.Hash), Is.EqualTo(new[] { entry.Hash }));
        });
        await Client.WaitPost(() => CEntMan.System<CustomMarkingSystem>().Delete(entry.Id));
        await RunTicks(10);
    }

    /// <summary>The stats follow the body in the Check room, which picking a part leaves for the one where it is changed.</summary>
    [Test]
    public async Task StatsFollowTheBody()
    {
        var panel = Control<BodyRigStatsPanel>("_stats");
        Assert.That(panel.VisibleInTree, Is.False);
        await OpenRoom(StudioRoom.Check);
        Assert.Multiple(() =>
        {
            Assert.That(panel.VisibleInTree, Is.True);
            var build = panel.Stats.Single(s => s.Id == "build");
            Assert.That(build.Number, Is.EqualTo(100));
            Assert.That(build.Name, Is.EqualTo("Average"));
            Assert.That(panel.Stats.Single(s => s.Id == "weight").Number, Is.EqualTo(100));
            Assert.That(panel.Stats.Any(s => s.Id == "hands"), Is.False, "An ordinary profile has no custom limbs.");
        });

        await Client.WaitPost(() =>
        {
            Invoke("MakeCustom");
            _window.SetRoom(StudioRoom.Check);
        });
        await RunTicks(10);
        Assert.That(panel.Stats, Is.Not.Empty);
        Assert.That(panel.Stats.Any(s => s.Id == "no-helmet"), Is.False);
        await Client.WaitPost(() =>
        {
            var head = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Head);
            Doc.EditBody(body => body.Parts[head].Kind = BodyRigKind.None);
            Invoke("FillStats");
        });
        Assert.That(panel.Stats.Any(s => s.Id == "no-helmet"), Is.True);
        await Client.WaitAssertion(() =>
        {
            _window.SetSize = new Vector2(1240, 690);
            _window.Measure(new Vector2(1240, 690));
            _window.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1240, 690)));
            var canvas = Control<Control>("_canvas");
            Assert.That(canvas.Size.X, Is.GreaterThanOrEqualTo(256));
            foreach (var label in Descendants(panel).OfType<Label>())
            {
                Assert.That(label.Text, Does.Not.Contain("wg-body-rig"), "It has no text.");
            }
        });

        await Pick(StudioPick.Part(0));
        Assert.That(panel.VisibleInTree, Is.False);
        Assert.That((_window.Room, _window.Tab), Is.EqualTo((StudioRoom.Build, StudioTab.Shape)));
        Assert.That(Control<Control>("_partPanel").VisibleInTree, Is.True);
    }

    /// <summary>What was open when the game went away is offered, and opens as it was.</summary>
    [Test]
    public async Task UnsavedWorkIsRecovered()
    {
        await Click("_customButton");
        await Client.WaitPost(() => _window.SetMode(StudioMode.Draw));
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() =>
        {
            // Unfinished work is kept too.
            Doc.EditBody(body =>
            {
                body.Parts[0].Kind = BodyRigKind.None;
                StudioBody.Add(body, 0, "Empty");
            });
            _window.KeepDraft();
        });
        var body = Doc.Body!;
        var art = Doc.Markings[0].Art!;

        // The studio of before is still there, as nothing closed it.
        var before = _window;
        await Client.WaitPost(() => _window = Open());
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_window.Recoverable, Is.Not.Null);
            Assert.That(Doc.Body, Is.Null, "It is only offered.");
            Assert.That(_window.Recoverable!.Character, Is.EqualTo(_profile.Name));
            _window.Recover();
            Assert.That(Doc.Body!.Parts.Select(p => p.Pixels), Is.EqualTo(body.Parts.Select(p => p.Pixels)));
            Assert.That(Doc.Body!.Parts.Select(p => p.Name), Is.EqualTo(body.Parts.Select(p => p.Name)));
            Assert.That(Doc.Markings, Has.Count.EqualTo(1));
            Assert.That(Doc.Markings[0].Art!.Pixels, Is.EqualTo(art.Pixels));
            Assert.That(Doc.BodyUnsaved, Is.True);
            Assert.That(Doc.CanUndo, Is.True);
        });
        await RunTicks(10);

        var cut = StudioDraft.Of(Doc, "").Encode();
        await Client.WaitAssertion(() =>
        {
            for (var length = 0; length < cut.Length; length += 997)
            {
                Assert.That(StudioDraft.Decode(cut[..length]), Is.Null, "Half a draft is none.");
            }
        });

        // Discarded, it isn't offered again.
        await Client.WaitPost(() =>
        {
            CloseStudio(before);
            CloseStudio(_window);
            _window = Open();
        });
        Assert.That(_window.Recoverable, Is.Null);
    }

    /// <summary>A draft of an unfinished body, which validation passes over, still has its items' sizes checked.</summary>
    [Test]
    public async Task DraftsCheckItemSizes()
    {
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            var holds = typeof(StudioDraft).GetMethod("Holds", BindingFlags.Static | BindingFlags.NonPublic, new[] { typeof(BodyRigData) })!;
            var body = StudioDocument.Copy(Doc.Body!);
            body.Parts.Clear();
            body.Anchors.Clear();
            body.Animations.Clear();
            var head = StudioBody.Anchor(body, BodyRigAnchorSlot.Head, -1);
            head.Scale = BodyRigRules.MaxScale;
            Assert.That(holds.Invoke(null, new object[] { body }), Is.True, "A stepped size holds.");
            head.Scale = BodyRigRules.MaxScale + 1;
            Assert.That(holds.Invoke(null, new object[] { body }), Is.False, "A size off the steps doesn't.");
        });
    }

    /// <summary>
    /// A box flipped to the other side stays on the canvas, and a draft with one that isn't, as could be made before, comes back with
    /// all else.
    /// </summary>
    [Test]
    public async Task BoxesOffTheCanvasLoseNoDraft()
    {
        await Click("_customButton");
        await RunTicks(10);
        await Call("EditBody", (Action<BodyRigData>) (body =>
        {
            StudioBody.Resize(body, BodyRigRules.MaxCanvas);
            body.FrameX = 0;
            var pack = StudioBody.Anchor(body, BodyRigAnchorSlot.Back, -1);
            (pack.Boxes[2], pack.X[2]) = (new BodyRigBox(40, 20, 8, 8), 3);
        }));
        await Pick(StudioPick.Body);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
        await Call("PickAnchor", (BodyRigAnchorSlot.Back, -1));
        await Client.WaitPost(() => Press(Control<Button>("_anchorMirror")));
        await RunTicks(2);
        var pack = Doc.Body!.GetAnchor(BodyRigAnchorSlot.Back)!;
        Assert.That((pack.Boxes[3].IsSet, pack.X[3]), Is.EqualTo((false, -3)), "Nothing of the box is left there; the rest is flipped.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(Doc.Body!), BodyRigRules.Limits.Default), Is.Null, "It can be saved.");
            Doc.EditBody(body =>
            {
                body.GetAnchor(BodyRigAnchorSlot.Back)!.Boxes[3] = new BodyRigBox(-16, 20, 8, 8);
                body.GetAnchor(BodyRigAnchorSlot.Back)!.Turn[3] = 45;
                body.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = 200 });
            });
            var draft = StudioDraft.Decode(StudioDraft.Of(Doc, "").Encode())?.Body;
            Assert.That(draft, Is.Not.Null, "It comes back.");
            Assert.That(draft!.Parts, Has.Count.EqualTo(Doc.Body!.Parts.Count), "With all of its parts.");
            var mended = draft.GetAnchor(BodyRigAnchorSlot.Back)!;
            Assert.That((mended.Boxes[3].IsSet, mended.Turn[3], mended.Boxes[2].IsSet), Is.EqualTo((false, 45, true)), "Only the bad box is gone.");
            Assert.That(draft.Anchors.Exists(anchor => anchor.Part == 200), Is.False, "What is on no part is gone.");
            Doc.Undo();
        });
    }

    /// <summary>Work that waits to be recovered outlives what is drawn meanwhile, and a lost connection keeps what is open.</summary>
    [Test]
    public async Task DraftsAreNotLost()
    {
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            Doc.BodyName = "First";
            // More mounts than a body may have are a fault to put right, not a reason to lose it.
            Doc.EditBody(body =>
            {
                for (var i = 0; i < 6; i++)
                {
                    body.Parts[i].Mount = "A";
                }
            });
            // Nor are more segments.
            var many = StudioDocument.Copy(Doc.Body!);
            for (var i = 0; i <= BodyRigRules.MaxSegments; i++)
            {
                many.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Segment, Parent = 0, Pixels = (byte[]) many.Parts[0].Pixels.Clone() });
            }

            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(many), BodyRigRules.Limits.Widest), Is.EqualTo("wg-body-rig-error-segments"));
            var before = Doc.Body!;
            Doc.EditBody(body => body.Parts.AddRange(many.Parts.Skip(before.Parts.Count)));
            Assert.That(StudioDraft.Decode(StudioDraft.Of(Doc, "").Encode())?.Body?.Parts, Has.Count.EqualTo(many.Parts.Count));
            Doc.Undo();

            // Nor is more new art.
            var torso = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
            Doc.EditBody(body =>
            {
                body.Parts.ForEach(part => part.Mount = string.Empty);
                // The walk and as many poses as it takes, as no animation is longer than MaxFramesCap.
                for (var i = 0; i < BodyRigRules.MaxRedrawn / 7 + 1; i++)
                {
                    if (i % BodyRigRules.MaxFramesCap == 0)
                        body.Animations.Add(i == 0 ? new BodyRigAnimation() : new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"Pose {i}" });

                    var frame = new BodyRigFrame();
                    for (var part = 0; part < 7; part++)
                    {
                        frame.Parts.Add(new BodyRigFramePart { Part = part, Pixels = (byte[]) body.Parts[part].Pixels.Clone() });
                    }

                    body.Animations[^1].Frames.Add(frame);
                }
            });
            Assert.That(BodyRigRules.Validate(StudioDocument.Copy(Doc.Body!), BodyRigRules.Limits.Widest with { Raised = false }), Is.EqualTo("wg-body-rig-error-redrawn"));
            Assert.That(StudioDraft.Decode(StudioDraft.Of(Doc, "").Encode())?.Body?.Animations, Has.Count.EqualTo(Doc.Body!.Animations.Count));
            Doc.Undo();
            _window.Abandon();
            _window = Open();
            Assert.That(_window.Recoverable, Is.Not.Null, "A lost connection took the work along.");
            Assert.That(_window.Recoverable!.BodyName, Is.EqualTo("First"));
        });
        await RunTicks(10);
        await Click("_customButton");
        await Client.WaitAssertion(() =>
        {
            Doc.BodyName = "Second";
            _window.KeepDraft();
            Assert.That(_window.Recoverable?.BodyName, Is.EqualTo("First"));
            _window.Abandon();
            _window = Open();
            Assert.That(_window.Recoverable?.BodyName, Is.EqualTo("Second"), "The newest is offered first.");
            _window.Recover();
            Assert.That(Doc.BodyName, Is.EqualTo("Second"));
            Assert.That(Doc.BodyUnsaved, Is.True);

            void Discard()
            {
                CloseStudio(_window);
                _window = Open();
            }

            Discard();
            Assert.That(_window.Recoverable?.BodyName, Is.EqualTo("First"), "What waited was written over.");
            _window.Recover();
            Discard();
            Assert.That(_window.Recoverable, Is.Null);
        });
    }

    /// <summary>What a server's settings let players save, it also lets them wear.</summary>
    [Test]
    public async Task RaisedLimitsHoldForSavedBodies()
    {
        var server = SEntMan.System<ServerBodyRigSystem>();
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        var mounts = Server.CfgMan.GetCVar(BodyRigCVars.MaxMounts);
        var holders = Server.CfgMan.GetCVar(BodyRigCVars.MaxHolders);
        try
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(BodyRigCVars.MaxMounts, 4);
                Server.CfgMan.SetCVar(BodyRigCVars.MaxHolders, 6);
            });
            await RunTicks(10);
            await Click("_customButton");
            await Client.WaitPost(() =>
            {
                Doc.BodyName = "Raised";
                Doc.EditBody(body =>
                {
                    for (var i = 0; i < 4; i++)
                    {
                        body.Parts[i].Mount = "WGGearMountPack";
                        body.Parts.Add(new BodyRigPart
                        {
                            Kind = BodyRigKind.Tail, Parent = 0, Abilities = BodyRigAbility.Holds, Pixels = (byte[]) body.Parts[0].Pixels.Clone(),
                        });
                    }
                });
                _window.Save(false, false);
            });
            await WaitFor(() => bodies.Library?.Any(e => e.Name == "Raised") == true);
            var entry = bodies.Library!.Single(e => e.Name == "Raised");
            Task<BodyRigData> read = default!;
            await Server.WaitPost(() => read = server.GetBody(entry.Hash));
            await WaitFor(() => read.IsCompleted);
            Assert.That((await read)?.Parts.Count(p => p.Mount.Length > 0), Is.EqualTo(4));
            await Client.WaitAssertion(() =>
            {
                var loose = typeof(ClientBodyRigSystem).GetMethod("IsLoose", BindingFlags.Static | BindingFlags.NonPublic)!;
                Assert.That(loose.Invoke(null, new object[] { StudioDocument.Copy(Doc.Body!) }), Is.False, "A client takes it for a whole body.");
                Assert.That(bodies.TryGetBody(entry.Hash, out _), Is.True, "It is here.");
            });

            // Nor does it hold up saving other things once the limits are lower.
            await WaitFor(() => Value("_saving") is false, 400);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(BodyRigCVars.MaxMounts, 1));
            await RunTicks(10);
            await Client.WaitPost(() => _window.Save(false, false));
            await AssertStatus("wg-character-studio-saved");
            await Client.WaitPost(() => bodies.Delete(entry.Id));
            await RunTicks(10);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(BodyRigCVars.MaxMounts, mounts);
                Server.CfgMan.SetCVar(BodyRigCVars.MaxHolders, holders);
            });
        }
    }

    /// <summary>Moving a part that shows nothing in this facing moves what hangs from it, and nothing to move is no step.</summary>
    [Test]
    public async Task ArrangeMovesWhatHangsFromAnEmptyPart()
    {
        await Click("_customButton");
        var arm = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Right);
        var hand = Doc.Body!.Parts.FindIndex(p => p.Parent == arm && p.Kind == BodyRigKind.Hand);
        await Client.WaitPost(() => Doc.EditBody(body => body.Parts[arm].Pixels = new byte[body.Parts[arm].Pixels.Length]));
        await Pick(StudioPick.Part(arm));
        await Client.WaitPost(() => _window.SetMode(StudioMode.Arrange));
        var before = StudioBody.Centre(Doc.Body!, hand, 0)!.Value;

        await Call("Arrow", -1, 0);
        Assert.That(StudioBody.Centre(Doc.Body!, hand, 0)!.Value.X, Is.EqualTo(before.X - 1).Within(0.01f));
        await Client.WaitPost(() => Control<CheckBox>("_withAttached").Pressed = false);
        var body = Doc.Body;
        await Call("Arrow", -1, 0);
        Assert.That(Doc.Body, Is.SameAs(body), "Nothing moved, and it is a step all the same.");
    }

    /// <summary>The inspector follows when the mode can't be kept, and the modes and layers say what they can't do.</summary>
    [Test]
    public async Task ModesFollowWhatIsPicked()
    {
        await Click("_addMarking");
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Art = new CustomMarkingArt(BodyRigRules.MaxCanvas) }));
        await Pick(StudioPick.Marking(Doc.Markings[0].Key));
        var layers = (System.Collections.IDictionary) Value("_layerButtons")!;
        Button Erase() => layers.Keys.Cast<object>().Where(k => k.ToString() == "Erase").Select(k => (Button) layers[k]!).Single();
        Assert.That(Erase().Disabled, Is.True, "Masks are for 32 pixel markings.");
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Art = new CustomMarkingArt() }));
        await Pick(StudioPick.Marking(Doc.Markings[0].Key));
        Assert.That(Erase().Disabled, Is.False);

        await Client.WaitPost(() => _window.Pick(StudioPick.Body));
        await Click("_customButton");
        await Client.WaitPost(() =>
        {
            Doc.EditBody(body => StudioBody.Resize(body, BodyRigRules.MaxCanvas));
            _window.Pick(StudioPick.Part(0));
            _window.SetMode(StudioMode.Frame);
        });
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Frame));
        Assert.That(_window.Picked, Is.EqualTo(StudioPick.Body), "It is about the whole body.");
        await Pick(StudioPick.Marking(Doc.Markings[0].Key));
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Arrange), "The frame can't be told from the small marking's canvas.");
        Assert.That(Control<Control>("_framePanel").Visible, Is.False);

        // Clothing is for the standing body, so a new frame leaves it, and all that shows of it.
        await Pick(StudioPick.Part(0));
        await Click("_newPose");
        await Client.WaitPost(() =>
        {
            _window.Pick(StudioPick.Marking(Doc.Markings[0].Key));
            _window.SetMode(StudioMode.Clothing);
            _window.Pick(StudioPick.Part(0));
        });
        Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Clothing), "The frame picked before the marking ends it.");
        await Client.WaitPost(() =>
        {
            _window.PickPose(-1);
            _window.SetMode(StudioMode.Clothing);
        });
        Assert.That(Control<Control>("_clothingPanel").Visible, Is.True);
        Assert.That(((EntityUid?[]) Value("_outfitDolls")!)[0], Is.Not.Null);
        await Client.WaitPost(() => Invoke("AddPose"));
        Assert.Multiple(() =>
        {
            Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Arrange));
            Assert.That(_window.Room, Is.EqualTo(StudioRoom.Animate));
            Assert.That(Control<Control>("_clothingPanel").Visible, Is.False);
            Assert.That((EntityUid?[]) Value("_outfitDolls")!, Has.All.Null);
        });

        await Client.WaitPost(() => _window.PickPose(-1));
        await Pick(StudioPick.Body);
        await Client.WaitPost(() => _window.SetMode(StudioMode.Anchors));
        Assert.That(Control<Control>("_anchorPanel").Visible, Is.True);
        await Client.WaitPost(() =>
        {
            Invoke("MakeSpecies");
            Replace();
        });
        Assert.Multiple(() =>
        {
            Assert.That(Value("_mode"), Is.EqualTo(StudioMode.Look));
            Assert.That(Control<Control>("_anchorPanel").Visible, Is.False);
            Assert.That(Control<Control>("_speciesPanel").Visible, Is.True);
            Assert.That(Value("_localKey"), Is.Null, "The body nobody wears is kept.");
        });
    }

    /// <summary>Dolls made while the body couldn't be drawn are turned once it can be.</summary>
    [Test]
    public async Task DollsTurnOnceTheBodyCanBeDrawn()
    {
        await Click("_customButton");
        await Client.WaitPost(() =>
        {
            Doc.EditBody(body => body.Parts[0].Kind = BodyRigKind.None);
            _window.KeepDraft();
        });
        var before = _window;
        await Client.WaitPost(() =>
        {
            _window = Open();
            _window.Recover();
        });
        await RunTicks(10);
        await Client.WaitPost(() =>
        {
            Doc.EditBody(body => body.Parts[0].Kind = BodyRigKind.Torso);
            _window.Pick(StudioPick.Part(0));
            Invoke("RefreshPreview");
            Assert.That(Dolls.Select(d => CEntMan.GetComponent<SpriteComponent>(d!.Value).DirectionOverride),
                Is.EqualTo(new[] { Direction.South, Direction.North, Direction.East, Direction.West }));
            CloseStudio(before);
        });
    }

    /// <summary>A marking whose drawing isn't here is renamed without it, and one that needs it isn't saved without.</summary>
    [Test]
    public async Task MarkingsSaveWithoutTheirArt()
    {
        await Click("_addMarking");
        await ClickControl(Control<CustomMarkingCanvas>("_canvas"));
        await Client.WaitPost(() => Doc.UpdateMarking(Doc.Markings[0].Key, m => m with { Name = "Without art" }));
        await Click("_saveButton");
        await WaitFor(() => !Doc.Markings[0].Unsaved);
        var key = Doc.Markings[0].Key;
        var hash = Doc.Markings[0].Hash;
        Assert.That(hash, Is.Not.Null);

        await Client.WaitPost(() => Doc.UpdateMarking(key, m => m with { Art = null, Name = "Renamed" }));
        await Click("_saveButton");
        // The wait between two saves is in real time, which ticks here outrun.
        await WaitFor(() => !Doc.Markings[0].Unsaved && Value("_saving") is false, 1500);
        Assert.Multiple(() =>
        {
            Assert.That(Doc.Markings[0].Entry?.Name, Is.EqualTo("Renamed"), Control<StudioText>("_status").Text);
            Assert.That(Doc.Markings[0].Hash, Is.EqualTo(hash));
        });

        await Client.WaitPost(() =>
        {
            Doc.UpdateMarking(key, m => m with { Hash = null, Art = null });
            _window.Save(false, true);
        });
        Assert.That(_window.IsOpen, Is.True);
        Assert.That(Value("_saving"), Is.False);
        Assert.That(Control<StudioText>("_status").Text, Does.Contain("Renamed"));
        await Client.WaitPost(() => CEntMan.System<CustomMarkingSystem>().Delete(Doc.Markings[0].Entry!.Value.Id));
        await RunTicks(10);
    }

    /// <summary>The dolls and the colours to draw in follow the character as the creator changes it.</summary>
    [Test]
    public async Task DollsFollowTheCharacter()
    {
        await RunTicks(5);
        var doll = Dolls[0];
        var skin = new Color(0.3f, 0.2f, 0.1f);
        await Client.WaitPost(() => _profile = _profile.WithCharacterAppearance(_profile.Appearance.WithSkinColor(skin)));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Dolls[0], Is.Not.EqualTo(doll));
            Assert.That(CEntMan.GetComponent<HumanoidAppearanceComponent>(Dolls[0]!.Value).SkinColor, Is.EqualTo(_profile.Appearance.SkinColor));
        });
    }

    /// <summary>A save that is answered after another body was opened is about the body it was sent for.</summary>
    [Test]
    public async Task SavesWhatWasOpen()
    {
        await Click("_customButton");
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        var first = Doc.Body!;
        await Client.WaitPost(() =>
        {
            Doc.BodyName = "Saved first";
            _window.Save(false, false);
            var second = StudioDocument.Copy(first);
            second.Parts[0].Name = "Second";
            Doc.NewBody(second, "Opened since");
        });
        await WaitFor(() => bodies.Library?.Any(e => e.Name == "Saved first") == true);
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var entry = bodies.Library!.Single(e => e.Name == "Saved first");
            Assert.That(Doc.BodyEntry, Is.Zero, "The body opened since would be saved over the first.");
            Assert.That(Doc.BodyName, Is.EqualTo("Opened since"));
            Assert.That(Doc.BodyUnsaved, Is.True);
            Doc.Undo();
            Assert.That(Doc.Body, Is.SameAs(first));
            Assert.That(Doc.BodyEntry, Is.EqualTo(entry.Id));
            Assert.That(Doc.BodyChanged, Is.False);
            bodies.Delete(entry.Id);
        });
        await RunTicks(10);
    }

    /// <summary>The admin library shows what players share, from all sides and part by part, and takes it out.</summary>
    [Test]
    public async Task AdminLibraryTakesOut()
    {
        var bodies = CEntMan.System<ClientBodyRigSystem>();
        await Click("_customButton");
        var arm = Doc.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm && p.Side == BodyRigSide.Left);
        await Client.WaitPost(() =>
        {
            Doc.EditBody(body => body.Parts[arm].Name = "Listed arm");
            _window.Pick(StudioPick.Part(arm));
        });
        await Click("_keepPart");
        await WaitFor(() => bodies.Library?.Any(e => e.Name == "Listed arm") == true);
        var entry = bodies.Library!.Single(e => e.Name == "Listed arm");
        await Client.WaitPost(() => bodies.Publish(entry.Id, true));
        await WaitFor(() => bodies.Library!.Single(e => e.Id == entry.Id).Published);

        ServerBodyRigAdminEui eui = default!;
        await Server.WaitPost(() =>
        {
            eui = new ServerBodyRigAdminEui();
            Server.ResolveDependency<EuiManager>().OpenEui(eui, ServerSession);
        });
        BodyRigAdminWindow window = null;
        await WaitFor(() => (window = Windows<BodyRigAdminWindow>().FirstOrDefault())?.Count > 0);
        Assert.That(window, Is.Not.Null);
        Assert.That(window!.Count, Is.Positive);
        var state = (BodyRigAdminEuiState) eui.GetNewState();
        var row = state.Rows.Single(r => r.Hash == entry.Hash);
        Assert.That(row.OwnerName, Is.EqualTo(ServerSession.Name));
        await Client.WaitAssertion(() =>
        {
            window.Pick(row);
            // The arm with its hand, the arm and the hand.
            var pictures = Descendants(window).OfType<TextureRect>().Count(t => t.Texture != null && t.SetSize.Y > 100);
            Assert.That(pictures, Is.EqualTo(3));
        });
        await RunTicks(5);
        var unlist = Client.ResolveDependency<ILocalizationManager>().GetString("wg-body-rig-admin-unlist");
        await ClickControl(Descendants(window).OfType<Button>().Single(b => b.Text == unlist));
        await WaitFor(() => !bodies.Library!.Single(e => e.Id == entry.Id).Published);
        Assert.That(bodies.Library!.Single(e => e.Id == entry.Id).Published, Is.False, "It is still shared.");
        await WaitFor(() => !((BodyRigAdminEuiState) eui.GetNewState()).Rows.Any(r => r.Hash == entry.Hash));
        Assert.That(((BodyRigAdminEuiState) eui.GetNewState()).Rows.Any(r => r.Hash == entry.Hash), Is.False);

        // Its owner can't share it again.
        await Client.WaitPost(() => bodies.Publish(entry.Id, true));
        await RunTicks(20);
        Assert.That(bodies.Library!.Single(e => e.Id == entry.Id).Published, Is.False);

        await Server.WaitPost(() => Server.ResolveDependency<EuiManager>().CloseEui(eui));
        await RunTicks(5);
        Assert.That(window.IsOpen, Is.False);
        await Client.WaitPost(() => bodies.Delete(entry.Id));
        await RunTicks(10);
    }

    private IEnumerable<T> Windows<T>() where T : Control
    {
        return UiMan.WindowRoot.Children.OfType<T>().ToList();
    }
}
