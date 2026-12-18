using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatFormatting;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

// The composer's colour, gradient and effect buttons.
public sealed partial class WGChatComposeWindow
{
    private static readonly string[] Effects =
    {
        WGChatStyle.RainbowTag, WGChatStyle.ShakeTag, WGChatStyle.WaveTag, WGChatStyle.ScrambleTag,
    };

    /// <summary>The colours the pickers open on, kept while the game runs.</summary>
    private static int[] _lastColor = { 0xFF4040 };
    private static int[] _lastGradient = { 0xFF4040, 0x4080FF };

    private WGStylePickerWindow? _colorPicker;
    private WGStylePickerWindow? _gradientPicker;
    private Popup? _effects;

    /// <summary>The colours last applied, shown on the color and gradient buttons.</summary>
    private readonly WGColorSwatch _colorSwatch = new(_lastColor);
    private readonly WGColorSwatch _gradientSwatch = new(_lastGradient);

    private void ShowColors()
    {
        _colorPicker ??= MakePicker("wg-chat-style-color-title", 1, 1, _lastColor, colors =>
        {
            _lastColor = colors;
            _colorSwatch.Colors = colors;
            ToggleStyle(WGChatStyle.ColorTag, WGChatStyle.Hex(colors[0]));
        });
        _colorPicker.OpenCentered();
    }

    private void ShowGradients()
    {
        _gradientPicker ??= MakePicker("wg-chat-style-gradient-title", 2, WGChatStyle.MaxGradientColors, _lastGradient, colors =>
        {
            _lastGradient = colors;
            _gradientSwatch.Colors = colors;
            ToggleStyle(WGChatStyle.GradientTag, string.Join(",", colors.Select(WGChatStyle.Hex)));
        });
        _gradientPicker.OpenCentered();
    }

    private WGStylePickerWindow MakePicker(string title, int min, int max, int[] colors, Action<int[]> applied)
    {
        var picker = new WGStylePickerWindow(Loc.GetString(title), min, max);
        picker.SetColors(colors);
        picker.OnApplied += applied;
        picker.OnRemoved += () =>
            SetText(WGChatStyleEdit.Remove(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, colors: true));
        return picker;
    }

    private void ShowEffects(Control anchor)
    {
        if (_effects == null)
        {
            var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
            foreach (var name in Effects)
            {
                var button = new Button
                {
                    Text = Loc.GetString($"wg-chat-style-effect-{name}"),
                    ToolTip = Loc.GetString($"wg-chat-style-effect-{name}-tooltip"),
                    MinWidth = 120,
                };
                button.OnPressed += _ =>
                {
                    _effects?.Close();
                    ToggleStyle(name);
                };
                list.AddChild(button);
            }

            _effects = new Popup { Children = { new PanelContainer { StyleClasses = { "BorderedWindowPanel" }, Children = { list } } } };
            UserInterfaceManager.ModalRoot.AddChild(_effects);
        }

        _effects.Open(UIBox2.FromDimensions(anchor.GlobalPosition + new Vector2(0, anchor.Height), Vector2.One));
    }

    /// <summary>Puts a style tag on the selection, changes the one there, or takes it off; see <see cref="WGChatStyleEdit"/>.</summary>
    public void ToggleStyle(string name, string? value = null)
    {
        SetText(WGChatStyleEdit.Toggle(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, name, value));
    }

    /// <summary>Shows the text and selection a button left, and goes back to typing.</summary>
    private void SetText(WGChatFormatResult result)
    {
        _text.TextRope = new Rope.Leaf(result.Text);
        // Setting the text doesn't raise its change, so a refusal for the old text is cleared here.
        _refusal.Visible = false;
        // Setting the cursor collapses the selection onto it, so the cursor goes first.
        _text.CursorPosition = new TextEdit.CursorPos(result.SelectionEnd, TextEdit.LineBreakBias.Top);
        _text.SelectionStart = new TextEdit.CursorPos(result.SelectionStart, TextEdit.LineBreakBias.Top);
        // The button took the focus when it was clicked.
        _text.GrabKeyboardFocus();
        Refresh();
    }

    /// <summary>Closes what the style buttons opened, along with the composer.</summary>
    private void CloseStyleWindows()
    {
        _colorPicker?.Close();
        _gradientPicker?.Close();
        _effects?.Close();
        _effects?.Orphan();
        _effects = null;
    }
}
