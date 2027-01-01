using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// A menu of names that players gave. The one picked is cut to what fits the panel, with all of it in the tooltip; opened, the
/// menu has them whole.
/// </summary>
public sealed class StudioNames : OptionButton
{
    /// <summary>The width that a name gets beside the name of the setting.</summary>
    private const float Room = 172;

    private readonly Dictionary<int, string> _cut = new();

    /// <summary>All of the name being added.</summary>
    private string? _adding;

    public StudioNames()
    {
        TooltipSupplier = _ => TipFor(ToolTip) is { } text ? new Tooltip { Text = text } : null;
    }

    /// <summary>All of the name picked, or null when that is what the menu shows.</summary>
    public string? Cut => ItemCount > 0 ? _cut.GetValueOrDefault(SelectedId) : null;

    /// <summary>A tooltip with all of the name picked over it, if it doesn't show whole.</summary>
    public string? TipFor(string? tooltip)
    {
        return Cut is not { } name ? tooltip : string.IsNullOrWhiteSpace(tooltip) ? name : $"{name}\n{tooltip}";
    }

    public void AddName(string name, int id)
    {
        var font = TryGetStyleProperty<Font>(Label.StylePropertyFont, out var styled) ? styled : UserInterfaceManager.ThemeDefaults.LabelFont;
        var shown = StudioText.Shorten(name, font, Room, UIScale);
        _adding = name;
        AddItem(shown, id);
        _adding = null;
        if (shown != name)
            _cut[id] = name;
        else
            _cut.Remove(id);
    }

    public override void ButtonOverride(Button button)
    {
        if (_adding != null)
            button.Text = _adding;
    }
}
