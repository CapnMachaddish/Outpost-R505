using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client.Harness.Protocol;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Map;

namespace Content.Client.Harness;

/// <summary>
/// The harness's own mouse and keyboard. It queues the same window events the operating system's mouse and keyboard
/// do, so a click takes the whole path of a real one, and holds the pointer still against the real mouse.
/// </summary>
public sealed partial class HarnessInput
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly object _window;
    private readonly FieldInfo _hoveredWindow;
    private readonly FieldInfo _lastMousePos;
    private readonly FieldInfo _isFocused;
    private readonly MethodInfo _sendMouseMove;
    private readonly MethodInfo _sendScroll;
    private readonly MethodInfo _sendKeyDown;
    private readonly MethodInfo _sendKeyUp;
    private readonly MethodInfo _sendText;

    /// <summary>Where the pointer is, in window pixels.</summary>
    public Vector2 Pointer { get; private set; }

    public HarnessInput()
    {
        IoCManager.InjectDependencies(this);

        var clyde = _clyde.GetType();
        _window = Field(clyde, "_mainWindow").GetValue(_clyde)
                  ?? throw new InvalidOperationException("The client has no window. The harness can't use a headless client.");
        _hoveredWindow = Field(clyde, "_currentHoveredWindow");
        _lastMousePos = Field(_window.GetType(), "LastMousePos");
        _isFocused = Field(_window.GetType(), "IsFocused");
        _sendMouseMove = Method(clyde, "SendMouseMove");
        _sendScroll = Method(clyde, "SendScroll");
        _sendKeyDown = Method(clyde, "SendKeyDown");
        _sendKeyUp = Method(clyde, "SendKeyUp");
        _sendText = Method(clyde, "SendText");
        Pointer = _clyde.ScreenSize / 2;
    }

    private static FieldInfo Field(Type type, string name)
    {
        return type.GetField(name, Hidden)
               ?? throw new MissingFieldException($"The engine's {type.Name} has no {name} any more: update HarnessInput.");
    }

    private static MethodInfo Method(Type type, string name)
    {
        return type.GetMethod(name, Hidden)
               ?? throw new MissingMethodException($"The engine's {type.Name} has no {name} any more: update HarnessInput.");
    }

    private ScreenCoordinates At => new(Pointer, _clyde.MainWindow.Id);

    /// <summary>Keeps the pointer and the focus the harness's own. Called every frame.</summary>
    public void Hold()
    {
        _hoveredWindow.SetValue(_clyde, _window);
        _lastMousePos.SetValue(_window, Pointer);
        _isFocused.SetValue(_window, true);
    }

    public void Move(Vector2 to)
    {
        var delta = to - Pointer;
        Pointer = to;
        Hold();
        _sendMouseMove.Invoke(_clyde, [new MouseMoveEventArgs(delta, At)]);
    }

    public void Scroll(Vector2 delta)
    {
        _sendScroll.Invoke(_clyde, [new MouseWheelEventArgs(delta, At)]);
    }

    public void Text(string text)
    {
        _sendText.Invoke(_clyde, [new TextEnteredEventArgs(text)]);
    }

    /// <summary>The control a click would reach at a point.</summary>
    public Control? ControlAt(Vector2 position)
    {
        return _ui.MouseGetControl(new ScreenCoordinates(position, _clyde.MainWindow.Id));
    }

    /// <summary>The key functions with a key, by name.</summary>
    public string[] BoundFunctions()
    {
        return _input.AllBindings.Where(b => b.BaseKey != Keyboard.Key.Unknown).Select(b => b.Function.FunctionName)
            .Where(_input.NetworkBindMap.FunctionExists).Distinct().Order().ToArray();
    }

    /// <summary>The keys a function is bound to, modifiers first.</summary>
    public Keyboard.Key[] KeysFor(BoundKeyFunction function)
    {
        if (!_input.NetworkBindMap.FunctionExists(function.FunctionName))
        {
            var close = BoundFunctions()
                .Where(n => n.Contains(function.FunctionName, StringComparison.OrdinalIgnoreCase)).Take(10).ToList();
            throw new HarnessException($"no key function '{function.FunctionName}'; " +
                                       (close.Count > 0 ? $"close ones: {string.Join(", ", close)}" : "\"key list\" names them"));
        }

        var binding = _input.GetKeyBindings(function).FirstOrDefault(b => b.BaseKey != Keyboard.Key.Unknown)
                      ?? throw new HarnessException($"'{function.FunctionName}' is bound to no key");
        return new[] { binding.Mod1, binding.Mod2, binding.Mod3, binding.BaseKey }
            .Where(k => k != Keyboard.Key.Unknown).ToArray();
    }

    public void KeysDown(Keyboard.Key[] keys)
    {
        foreach (var key in keys)
        {
            _sendKeyDown.Invoke(_clyde, [Event(key, keys)]);
        }
    }

    public void KeysUp(Keyboard.Key[] keys)
    {
        foreach (var key in keys.Reverse())
        {
            _sendKeyUp.Invoke(_clyde, [Event(key, keys)]);
        }
    }

    private static KeyEventArgs Event(Keyboard.Key key, Keyboard.Key[] held)
    {
        return new KeyEventArgs(key, false, held.Contains(Keyboard.Key.Alt), held.Contains(Keyboard.Key.Control),
            held.Contains(Keyboard.Key.Shift), false, 0);
    }
}
