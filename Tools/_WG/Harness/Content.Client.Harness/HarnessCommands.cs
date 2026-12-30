using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Harness.Protocol;
using Robust.Client;
using Robust.Client.Console;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Harness;

/// <summary>
/// The commands. Each one runs a step a frame: it yields null to wait for the next frame and its data when it is done.
/// </summary>
public sealed partial class HarnessCommands
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameController _game = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IUserInterfaceManager _uiManager = default!;

    // Long enough for the game to run a tick or two while the button is down, as a real click does.
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(0.1);

    private readonly HarnessInput _input = new();
    private readonly HarnessUi _ui = new();
    private readonly ResPath _shots;
    private Keyboard.Key[]? _pressed;

    /// <summary>Whether the client is closing because it was told to.</summary>
    public bool Quitting { get; private set; }

    public HarnessCommands(ResPath folder)
    {
        IoCManager.InjectDependencies(this);
        _shots = folder / "shots";
        StartListening();
    }

    public void FrameUpdate()
    {
        _input.Hold();
        Listen();
        RecordFrame();
    }

    /// <summary>Lets go of a button a command left down when it failed.</summary>
    public void Release()
    {
        if (_pressed == null)
            return;

        _input.KeysUp(_pressed);
        _pressed = null;
    }

    public IEnumerator<object?> Run(string text)
    {
        var line = new CommandLine(text);
        var verb = line.Need("a command");
        return verb switch
        {
            "ui" => Ui(line),
            "click" => Click(line, EngineKeyFunctions.UIClick),
            "rclick" => Click(line, EngineKeyFunctions.UIRightClick),
            "hover" => Click(line, null),
            "scroll" => Scroll(line),
            "drag" => Drag(line),
            "type" => Type(line),
            "submit" => Press(EngineKeyFunctions.TextSubmit, "tap", 0),
            "shot" => Shot(line),
            "record" => Record(line),
            "cmd" => Cmd(line),
            "state" => State(line),
            "key" => Key(line),
            "action" => Action(line),
            "world" => World(line),
            "wait" => Wait(line.Number("the seconds to wait")),
            "waitfor" => WaitFor(line),
            "quit" => Quit(),
            _ => throw new HarnessException($"unknown command '{verb}'; there are ui, click, rclick, hover, scroll, drag, type, " +
                                            "submit, shot, record, cmd, state, key, action, world, wait, waitfor and quit"),
        };
    }

    // Waits by the clock on the wall: game time stops while the client loads.
    private IEnumerable<object?> Pause(TimeSpan time)
    {
        var end = _timing.RealTime + time;
        do
        {
            yield return null;
        } while (_timing.RealTime < end);
    }

    private IEnumerable<object?> Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            yield return null;
        }
    }

    private IEnumerator<object?> Ui(CommandLine line)
    {
        var all = line.Flag("all");
        var hidden = line.Flag("hidden");
        var roots = _ui.Snapshot();
        var from = line.Rest.Length > 0 ? UiSelector.Parse(line.Rest).Find(roots) : roots;
        if (from.Count == 0)
            throw new HarnessException($"no visible control matches {line.Rest}");

        var picked = line.Rest.Length > 0;
        var nodes = from.SelectMany(n => n.All())
            .Where(n => all || n.Listed || picked && from.Contains(n))
            .Distinct().ToList();

        // What is asked for by name is always listed. The rest is only what a person would see.
        var left = 0;
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i];
            var covered = !node.OutOfView && HarnessUi.IsCovered(node, _input, _clyde.ScreenSize);
            if (covered)
                node.Flags = node.Flags == null ? "covered" : $"{node.Flags}, covered";

            if (!covered && !node.OutOfView || hidden || picked && from.Contains(node))
                continue;

            nodes.RemoveAt(i);
            left++;
        }

        yield return new { size = new[] { _clyde.ScreenSize.X, _clyde.ScreenSize.Y }, hidden = left, nodes };
    }

    /// <summary>Finds a control, brings it into view and moves the pointer onto it.</summary>
    private IEnumerable<object?> PointAt(string selector, bool mustWork, Action<UiNode> found, string? at = null)
    {
        var parsed = UiSelector.Parse(selector);
        var node = parsed.One(_ui.Snapshot());
        if (mustWork && node.Disabled)
            throw new HarnessException($"{node.Describe()} is disabled");

        if (HarnessUi.ScrollTo(node))
        {
            foreach (var step in Frames(3))
            {
                yield return step;
            }

            node = parsed.One(_ui.Snapshot());
        }

        _input.Move(at == null
            ? HarnessUi.ClickPoint(node, _input, _clyde.ScreenSize)
            : HarnessUi.ClickPointAt(node, at, _input));
        foreach (var step in Frames(2))
        {
            yield return step;
        }

        found(node);
    }

    private IEnumerable<object?> Tap(BoundKeyFunction function, TimeSpan hold)
    {
        var keys = _input.KeysFor(function);
        _pressed = keys;
        _input.KeysDown(keys);
        foreach (var step in Pause(hold))
        {
            yield return step;
        }

        Release();
        foreach (var step in Frames(3))
        {
            yield return step;
        }
    }

    private IEnumerator<object?> Click(CommandLine line, BoundKeyFunction? function)
    {
        var at = line.Option("at");
        var hold = line.Option("hold") is { } text ? CommandLine.ParseNumber(text, "--hold") : 0;
        UiNode node = default!;
        foreach (var step in PointAt(line.NeedRest("a selector"), function != null, n => node = n, at))
        {
            yield return step;
        }

        if (function is { } key)
        {
            foreach (var step in Tap(key, TimeSpan.FromSeconds(hold)))
            {
                yield return step;
            }
        }
        else
        {
            // Tooltips come up after a moment.
            foreach (var step in Pause(TimeSpan.FromSeconds(0.5)))
            {
                yield return step;
            }
        }

        yield return new { control = node.Describe(), at = new[] { (int) _input.Pointer.X, (int) _input.Pointer.Y } };
    }

    private IEnumerator<object?> Scroll(CommandLine line)
    {
        var selector = line.NeedSelector();
        var notches = line.Number("the notches to scroll, down is positive");
        foreach (var step in PointAt(selector, false, _ => { }))
        {
            yield return step;
        }

        for (var i = 0; i < Math.Min(Math.Abs(notches), 100); i++)
        {
            _input.Scroll(new Vector2(0, notches > 0 ? -1 : 1));
            yield return null;
        }

        foreach (var step in Pause(TimeSpan.FromSeconds(0.3)))
        {
            yield return step;
        }

        yield return "scrolled";
    }

    private IEnumerator<object?> Drag(CommandLine line)
    {
        var selector = line.NeedSelector();
        var target = line.Need("where to, as x,y in window pixels");
        if (!CommandLine.TryParsePair(target, out var x, out var y))
            throw new HarnessException($"'{target}' is not x,y");

        foreach (var step in PointAt(selector, true, _ => { }))
        {
            yield return step;
        }

        var from = _input.Pointer;
        _pressed = _input.KeysFor(EngineKeyFunctions.UIClick);
        _input.KeysDown(_pressed);
        yield return null;
        const int Moves = 10;
        for (var i = 1; i <= Moves; i++)
        {
            _input.Move(Vector2.Lerp(from, new Vector2(x, y), i / (float) Moves));
            yield return null;
        }

        Release();
        foreach (var step in Frames(3))
        {
            yield return step;
        }

        yield return "dragged";
    }

    private IEnumerator<object?> Type(CommandLine line)
    {
        var append = line.Flag("append");
        var selector = line.NeedSelector();
        var text = CommandLine.Unquote(line.Rest);
        UiNode node = default!;
        foreach (var step in PointAt(selector, true, n => node = n))
        {
            yield return step;
        }

        foreach (var step in Tap(EngineKeyFunctions.UIClick, TimeSpan.Zero))
        {
            yield return step;
        }

        if (_uiManager.KeyboardFocused is not { } box || box is not (LineEdit or TextEdit))
            throw new HarnessException($"{node.Describe()} takes no text");

        if (append)
        {
            foreach (var step in Tap(EngineKeyFunctions.TextCursorEnd, TimeSpan.Zero))
            {
                yield return step;
            }
        }
        else
        {
            foreach (var step in Tap(EngineKeyFunctions.TextSelectAll, TimeSpan.Zero))
            {
                yield return step;
            }

            if (text.Length == 0)
            {
                foreach (var step in Tap(EngineKeyFunctions.TextBackspace, TimeSpan.Zero))
                {
                    yield return step;
                }
            }
        }

        if (text.Length > 0)
            _input.Text(text);

        foreach (var step in Frames(3))
        {
            yield return step;
        }

        yield return new { text = HarnessUi.TextOf(box) };
    }

    private IEnumerator<object?> Key(CommandLine line)
    {
        var name = line.Need("a key function, or list");
        if (name == "list")
            return Answer(_input.BoundFunctions());

        var how = line.Next() ?? "tap";
        return Press(new BoundKeyFunction(name), how, how == "tap" ? line.Number("the seconds to hold it", 0) : 0);
    }

    private static IEnumerator<object?> Answer(object data)
    {
        yield return data;
    }

    private IEnumerator<object?> Press(BoundKeyFunction function, string how, float hold)
    {
        switch (how)
        {
            case "tap":
                foreach (var step in Tap(function, hold > 0 ? TimeSpan.FromSeconds(hold) : Hold))
                {
                    yield return step;
                }

                break;
            case "down":
                _input.KeysDown(_input.KeysFor(function));
                break;
            case "up":
                _input.KeysUp(_input.KeysFor(function));
                break;
            default:
                throw new HarnessException($"'{how}' is not tap, down or up");
        }

        foreach (var step in Frames(2))
        {
            yield return step;
        }

        // Someone typing hears nothing from the game's own keys, and neither does the harness.
        yield return _uiManager.KeyboardFocused is LineEdit or TextEdit
            ? $"{function.FunctionName} {how}; a text box has the focus and took it"
            : $"{function.FunctionName} {how}";
    }

    private IEnumerator<object?> Cmd(CommandLine line)
    {
        var wait = line.Option("wait") is { } text ? CommandLine.ParseNumber(text, "--wait") : 0.5f;
        var command = line.NeedRest("a console command");
        _printed.Clear();
        _console.ExecuteCommand(command);

        // A server command answers over the network.
        foreach (var step in Pause(TimeSpan.FromSeconds(wait)))
        {
            yield return step;
        }

        yield return new { printed = _printed.ToArray() };
    }

    private IEnumerator<object?> Wait(float seconds)
    {
        foreach (var step in Pause(TimeSpan.FromSeconds(seconds)))
        {
            yield return step;
        }

        yield return "waited";
    }

    private IEnumerator<object?> Quit()
    {
        Quitting = true;
        _game.Shutdown("Closed by the harness");
        while (true)
        {
            yield return null;
        }
    }
}
