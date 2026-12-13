using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.MeleeCombat;

/// <summary>A small panel beside the targeting doll naming the held weapon's attack mode. Clicking it cycles the mode.</summary>
public sealed class WGMeleeModeHud : PanelContainer
{
    public const float PanelWidth = 96f;
    public const float PanelHeight = 38f;

    private readonly Label _caption;
    private readonly Label _mode;

    /// <summary>Raised when the panel is clicked.</summary>
    public event Action? OnPressed;

    public string ModeText => _mode.Text ?? string.Empty;

    public WGMeleeModeHud(IResourceCache resources)
    {
        MinSize = new Vector2(PanelWidth, PanelHeight);
        MouseFilter = MouseFilterMode.Stop;

        var panel = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#0E0B0AD9"),
            BorderColor = Color.FromHex("#B0857080"),
            BorderThickness = new Thickness(1),
        };
        panel.SetContentMarginOverride(StyleBox.Margin.Horizontal, 8);
        panel.SetContentMarginOverride(StyleBox.Margin.Vertical, 3);
        PanelOverride = panel;

        var column = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 0,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(column);

        _caption = new Label
        {
            FontOverride = new VectorFont(resources.GetResource<FontResource>("/Fonts/RobotoMono/RobotoMono-Regular.ttf"), 8),
            FontColorOverride = Color.FromHex("#A89A90"),
            Align = Label.AlignMode.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        _mode = new Label
        {
            FontOverride = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 12),
            Align = Label.AlignMode.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        column.AddChild(_caption);
        column.AddChild(_mode);
    }

    public void Set(string caption, string mode, Color color, string tooltip)
    {
        if (_caption.Text != caption)
            _caption.Text = caption;
        if (_mode.Text != mode)
            _mode.Text = mode;
        _mode.FontColorOverride = color;
        if (ToolTip != tooltip)
            ToolTip = tooltip;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        OnPressed?.Invoke();
        args.Handle();
    }
}
