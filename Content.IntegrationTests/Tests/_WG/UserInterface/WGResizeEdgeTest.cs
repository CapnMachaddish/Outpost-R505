#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.ResizeEdges;
using Content.Client.UserInterface.Controls;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>A resizable window's edge takes the press over its contents and a few pixels past its frame.</summary>
[TestFixture]
[TestOf(typeof(WGResizeEdge))]
public sealed class WGResizeEdgeTest
{
    [Test]
    public async Task WindowEdgesWinOverTheirContents()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        FancyWindow fancy = default!;
        DefaultWindow plain = default!;
        FancyWindow fixedSize = default!;

        // Side by side on the 1280x720 headless screen, each filled edge to edge with a control that takes presses.
        await client.WaitPost(() =>
        {
            fancy = new FancyWindow { Title = "Fancy", SetSize = new Vector2(400, 300) };
            fancy.ContentsContainer.AddChild(Filler());
            fancy.Open(new Vector2(100, 100));
            plain = new DefaultWindow { Title = "Plain", SetSize = new Vector2(400, 300) };
            plain.Contents.AddChild(Filler());
            plain.Open(new Vector2(600, 100));
            fixedSize = new FancyWindow { Title = "Fixed", SetSize = new Vector2(400, 250), Resizable = false };
            fixedSize.ContentsContainer.AddChild(Filler());
            fixedSize.Open(new Vector2(600, 450));
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            foreach (var window in new BaseWindow[] { fancy, plain })
            {
                var name = window.GetType().Name;
                var strip = window.Children.OfType<WGResizeEdge>().Single();
                var (w, h) = (window.PixelSize.X, window.PixelSize.Y);
                Assert.Multiple(() =>
                {
                    Assert.That(strip.Covers(At(window, w - 1, h / 2f)), $"{name}: its contents cover the right edge");
                    Assert.That(strip.Covers(At(window, 1, h / 2f)), $"{name}: its contents cover the left edge");
                    Assert.That(strip.Covers(At(window, w + 4, h / 2f)), $"{name}: no grab just past the right edge");
                    Assert.That(strip.Covers(At(window, w / 2f, h + 4)), $"{name}: no grab just past the bottom edge");
                    Assert.That(strip.Covers(At(window, w - 10, h / 2f)), Is.False, $"{name}: the grab reaches too far in");
                    Assert.That(strip.Covers(At(window, w + 10, h / 2f)), Is.False, $"{name}: the grab reaches too far out");
                    // With no button held, the wheel and the hover go to what is under the strip.
                    Assert.That(ui.MouseGetControl(At(window, w - 1, h / 2f)), Is.Not.InstanceOf<WGResizeEdge>(),
                        $"{name}: the strip takes the wheel inside the frame");
                    Assert.That(ui.MouseGetControl(At(window, w + 4, h / 2f)), Is.Not.InstanceOf<WGResizeEdge>(),
                        $"{name}: the strip takes the wheel past the frame");
                    Assert.That(window.Children.OfType<WGResizeEdge>().Count(), Is.EqualTo(1));
                });
            }

            var fixedStrip = fixedSize.Children.OfType<WGResizeEdge>().Single();
            Assert.That(fixedStrip.Covers(At(fixedSize, fixedSize.PixelSize.X + 4, fixedSize.PixelSize.Y / 2f)), Is.False,
                "A window that can't be resized got a grab past its frame.");

            // Hovered, the strip widens, so a pixel's drift across its edge doesn't flip the cursor.
            var fancyStrip = fancy.Children.OfType<WGResizeEdge>().Single();
            var (fw, fh) = (fancy.PixelSize.X, fancy.PixelSize.Y);
            Assert.That(fancyStrip.Covers(At(fancy, fw + 8, fh / 2f)), Is.False, "Unhovered, the strip reaches 6 out.");
            ui.ControlFocused = null;
            fancyStrip.Track(At(fancy, fw + 4, fh / 2f));
            Assert.Multiple(() =>
            {
                Assert.That(fancyStrip.Hovered, "The pointer 4 out should hover the strip.");
                Assert.That(fancyStrip.DefaultCursorShape, Is.EqualTo(Control.CursorShape.HResize));
                Assert.That(fancyStrip.CursorQueued, "The resize cursor should wait for the engine's own cursor pass.");
                Assert.That(fancyStrip.Covers(At(fancy, fw + 8, fh / 2f)),
                    $"Hovered, the strip should reach further out. {Under(ui, At(fancy, fw + 8, fh / 2f))}");
                Assert.That(fancyStrip.Covers(At(fancy, fw - 5, fh / 2f)), "Hovered, the strip should reach further in.");
                Assert.That(fancyStrip.Covers(At(fancy, fw + 12, fh / 2f)), Is.False);
            });
            fancyStrip.Track(At(fancy, fw + 12, fh / 2f));
            Assert.That(fancyStrip.Hovered, Is.False);
            Assert.That(fancyStrip.Covers(At(fancy, fw + 8, fh / 2f)), Is.False, "Unhovered again, it shrinks back.");

            // The engine marks the click key down before its press hit test, and the strip takes that hit test.
            var input = client.ResolveDependency<IInputManager>();
            var click = input.GetKeyBindings(EngineKeyFunctions.UIClick).Select(b => b.BaseKey)
                .DefaultIfEmpty(Keyboard.Key.MouseLeft).First();
            var edge = At(fancy, fw - 1, fh / 2f);
            input.KeyDown(new KeyEventArgs(click, false, false, false, false, false, 0));
            try
            {
                Assert.That(ui.MouseGetControl(edge), Is.SameAs(fancyStrip), "With the click held, the press should land on the strip.");
            }
            finally
            {
                input.KeyUp(new KeyEventArgs(click, false, false, false, false, false, 0));
                ui.ControlFocused = null;
            }

            Assert.That(ui.MouseGetControl(edge), Is.Not.SameAs(fancyStrip), "Released, the strip still takes hit tests.");

            fancy.Close();
            plain.Close();
            fixedSize.Close();
        });

        // Opening again doesn't add a second strip.
        await client.WaitPost(() => fancy.Open(new Vector2(100, 100)));
        await pair.RunTicksSync(1);
        await client.WaitAssertion(() =>
        {
            Assert.That(fancy.Children.OfType<WGResizeEdge>().Count(), Is.EqualTo(1));
            fancy.Close();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChildrenAddedAfterOpeningStayUnderTheStrip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        FancyWindow window = default!;
        PanelContainer late = default!;

        await client.WaitPost(() =>
        {
            window = new FancyWindow { Title = "Late child", SetSize = new Vector2(400, 300) };
            window.Open(new Vector2(100, 100));
            // Straight onto the window, not its contents, so it is the strip's sibling.
            late = new PanelContainer { MouseFilter = Control.MouseFilterMode.Stop };
            window.AddChild(late);
        });
        await pair.RunTicksSync(2);

        await client.WaitAssertion(() =>
        {
            var strip = window.Children.OfType<WGResizeEdge>().Single();
            var children = window.Children.ToList();
            Assert.That(children.IndexOf(late), Is.LessThan(children.IndexOf(strip)), "A child added after opening sits above the strip.");
            // Only controls that take no mouse input, such as the branding header that keeps itself last, may sit above it.
            Assert.That(children.Skip(children.IndexOf(strip) + 1).All(c => c.MouseFilter == Control.MouseFilterMode.Ignore),
                "A control that takes the mouse sits above the strip.");
            Assert.That(strip.Covers(At(window, window.PixelSize.X - 1, window.PixelSize.Y / 2f)),
                "The late child covers the right edge.");
            window.Close();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DragResizesAndTheWheelReachesTheScrollBar()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        FancyWindow window = default!;
        ScrollContainer scroll = default!;
        Vector2 before = default;

        // A scroll box filling the contents puts its bar flush with the right edge, under the strip.
        await client.WaitPost(() =>
        {
            window = new FancyWindow { Title = "Drag", SetSize = new Vector2(400, 300) };
            scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
            scroll.AddChild(new Control { MinSize = new Vector2(10, 2000) });
            window.ContentsContainer.AddChild(scroll);
            window.Open(new Vector2(100, 100));
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var strip = window.Children.OfType<WGResizeEdge>().Single();
            var (w, h) = (window.PixelSize.X, window.PixelSize.Y);
            var edge = At(window, w - 2, h / 2f);
            Assert.That(strip.Covers(edge), "The press point should be on the strip.");

            var target = scroll.VScrollTarget;
            Invoke(ui, "MouseWheel", new MouseWheelEventArgs(new Vector2(0, -1), edge));
            Assert.That(scroll.VScrollTarget, Is.GreaterThan(target), "The wheel over the strip didn't scroll the box under it.");

            // The press as the engine routes it: its hit test, with the button held, makes the strip the focused control.
            before = window.Size;
            ui.ControlFocused = strip;
            Invoke(ui, "KeyBindDown", new BoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, edge, true));
            Assert.That(strip.Pressed);
            var end = At(window, w + 38, h / 2f);
            Invoke(ui, "MouseMove", new MouseMoveEventArgs(new Vector2(40, 0), end));
            Invoke(ui, "KeyBindUp", new BoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, end, true));
            ui.ControlFocused = null;
            Assert.That(strip.Pressed, Is.False);
        });
        await pair.RunTicksSync(2);

        await client.WaitAssertion(() =>
        {
            Assert.That(window.Size.X, Is.GreaterThan(before.X + 20), "Dragging the strip didn't widen the window.");
            Assert.That(window.Size.Y, Is.EqualTo(before.Y).Within(0.01f), "A drag along the right edge changed the height.");

            // Hidden mid-drag, the release never reaches the strip, so it must drop the press itself.
            var strip = window.Children.OfType<WGResizeEdge>().Single();
            var edge = At(window, window.PixelSize.X - 2, window.PixelSize.Y / 2f);
            ui.ControlFocused = strip;
            Invoke(ui, "KeyBindDown", new BoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, edge, true));
            Assert.That(strip.Pressed);
            window.Visible = false;
            Assert.That(strip.Pressed, Is.False, "Hiding the window mid-drag left the strip pressed.");
            Invoke(ui, "KeyBindUp", new BoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, edge, true));
            ui.ControlFocused = null;
            window.Visible = true;
            window.Close();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void CursorMatchesTheEdgeAndCorner()
    {
        var all = DirectionFlag.North | DirectionFlag.South | DirectionFlag.East | DirectionFlag.West;
        var size = new Vector2(400, 300);
        Assert.Multiple(() =>
        {
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(401, 150), size), Is.EqualTo(Control.CursorShape.HResize));
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(-4, 150), size), Is.EqualTo(Control.CursorShape.HResize));
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(200, 302), size), Is.EqualTo(Control.CursorShape.VResize));
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(200, 1), size), Is.EqualTo(Control.CursorShape.VResize));
            // Within the windows' 7-pixel corner, as their drag code resizes both ways there.
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(401, 295), size), Is.EqualTo(Control.CursorShape.NWSEResize));
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(1, 5), size), Is.EqualTo(Control.CursorShape.NWSEResize));
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(398, -2), size), Is.EqualTo(Control.CursorShape.NESWResize));
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(-1, 304), size), Is.EqualTo(Control.CursorShape.NESWResize));
            // Hovered and widened, 5 in from the right edge is still the edge.
            Assert.That(WGResizeEdge.ShapeAt(all, new Vector2(395, 150), size, WGResizeEdge.HoverInside),
                Is.EqualTo(Control.CursorShape.HResize));
            // The chat box resizes from its left and bottom only.
            var chat = DirectionFlag.West | DirectionFlag.South;
            Assert.That(WGResizeEdge.ShapeAt(chat, new Vector2(1, 2), size), Is.EqualTo(Control.CursorShape.HResize));
            Assert.That(WGResizeEdge.ShapeAt(chat, new Vector2(1, 299), size), Is.EqualTo(Control.CursorShape.NESWResize));
        });
    }

    private static Control Filler()
    {
        return new PanelContainer
        {
            MouseFilter = Control.MouseFilterMode.Stop,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
    }

    /// <summary>Names the control at a point with its parents, and everything open over the game, for a failed hit test.</summary>
    private static string Under(IUserInterfaceManager ui, ScreenCoordinates point)
    {
        static string Name(Control c) => $"{c.GetType().Name} '{c.Name}' at {c.GlobalPixelPosition} size {c.PixelSize} filter {c.MouseFilter}";

        var chain = new List<string>();
        for (var control = ui.MouseGetControl(point); control != null; control = control.Parent)
        {
            chain.Add(Name(control));
        }

        var open = ui.WindowRoot.Children.Concat(ui.PopupRoot.Children).Concat(ui.ModalRoot.Children).Where(c => c.Visible).Select(Name);
        return $"At {point.Position}: {string.Join(" in ", chain)}. Open, lowest first: {string.Join("; ", open)}.";
    }

    private static ScreenCoordinates At(Control window, float x, float y)
    {
        return new ScreenCoordinates(window.GlobalPixelPosition + new Vector2(x, y), window.Window!.Id);
    }

    /// <summary>Calls the UI manager's own input entry point, which content sees only through the internal interface.</summary>
    private static void Invoke(IUserInterfaceManager ui, string method, object args)
    {
        ui.GetType().GetMethod(method, new[] { args.GetType() })!.Invoke(ui, new[] { args });
    }
}
