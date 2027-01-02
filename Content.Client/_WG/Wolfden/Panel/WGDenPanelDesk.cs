using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.ShipAdmin;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Eui;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>
/// What every part of the Wolfden panel has in common: the way to the server, what the viewer may do, and the buttons, which
/// grey themselves and say why.
/// </summary>
public sealed class WGDenPanelDesk(Control window)
{
    private readonly List<Gated> _buttons = new();
    private readonly Dictionary<Control, string> _shown = new();

    /// <summary>What there is to pick from and what the viewer may do, as the server sent it last.</summary>
    public WGDenPanelSetupMessage Setup { get; private set; } = new();

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    /// <summary>Raised with a zone to show on the zones page.</summary>
    public event Action<Guid>? OnZone;

    /// <param name="Blocked">Why it can't be used now although the viewer may, or null if it can.</param>
    /// <param name="Hub">Whether it is about the hub at the moment.</param>
    private sealed record Gated(Button Button, WGDenPanelAction Action, string? ToolTip, Func<string?>? Blocked, Func<bool>? Hub);

    public void SetUp(WGDenPanelSetupMessage setup) => Setup = setup;

    public void Send(EuiMessageBase message) => OnMessage?.Invoke(message);

    public void ShowZone(Guid zone) => OnZone?.Invoke(zone);

    /// <summary>
    /// A button that has something done. With a warning it asks for a second press, as the server does.
    /// </summary>
    /// <param name="wish">Says what is to be done when it is pressed. Null for nothing, such as when a field is empty.</param>
    public Button Button(string text, string icon, WGDenPanelAction action, Func<WGDenPanelWish?> wish, string? warning = null, string? toolTip = null,
        Func<string?>? blocked = null, Func<bool>? hub = null)
    {
        var button = WGPlayerPanelParts.Button(Loc.GetString(text), warning == null ? null : Loc.GetString(warning), confirmed =>
        {
            if (wish() is not { } asked)
                return;

            asked.Confirmed = confirmed;
            Send(asked);
        }, icon);
        var gated = new Gated(button, action, toolTip == null ? null : Loc.GetString(toolTip), blocked, hub);
        _buttons.Add(gated);
        WGPanelToolTip.Use(button, false);
        Gate(gated);
        return button;
    }

    /// <summary>A button that only shows something.</summary>
    public static Button Plain(string text, string icon, Action pressed)
    {
        return WGPlayerPanelParts.Button(Loc.GetString(text), null, _ => pressed(), icon);
    }

    /// <summary>Greys the buttons by how things are now, and forgets those of lists that were made anew.</summary>
    public void Regate()
    {
        _buttons.RemoveAll(gated => !IsInside(gated.Button));
        foreach (var gone in _shown.Keys.Where(box => !IsInside(box)).ToList())
        {
            _shown.Remove(gone);
        }

        _buttons.ForEach(Gate);
    }

    private void Gate(Gated gated)
    {
        var hub = gated.Hub?.Invoke() == true;
        var reason = WGDenPanelPermissions.Allowed(Setup.Flags, gated.Action, hub)
            ? gated.Blocked?.Invoke()
            : Loc.GetString("wg-den-panel-needs-flag", ("flag", WGDenPanelPermissions.Required(gated.Action, hub).ToString()));
        WGPlayerPanelParts.SetOff(gated.Button, reason != null);
        gated.Button.ToolTip = reason ?? gated.ToolTip;
    }

    private bool IsInside(Control control)
    {
        for (var at = control.Parent; at != null; at = at.Parent)
        {
            if (at == window)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a list says something else than before. One that says the same is left alone, as a row made anew under the
    /// pointer loses a press.
    /// </summary>
    public bool IsNew(Control box, IEnumerable<string> says)
    {
        var now = string.Join("\n", says.ToList());
        if (_shown.TryGetValue(box, out var was) && was == now)
            return false;

        _shown[box] = now;
        return true;
    }

    /// <summary>Fills a block with names and their values.</summary>
    public void Fill(WGPanelLines box, List<(string Name, string Value)> lines)
    {
        if (!IsNew(box, lines.Select(line => $"{line.Name}\t{line.Value}")))
            return;

        box.RemoveAllChildren();
        foreach (var (name, value) in lines)
        {
            box.AddChild(WGPlayerPanelParts.Line(name, value));
        }
    }

    /// <summary>Drops a first press on every button in here, as it was meant for something else.</summary>
    public static void Disarm(Control parent)
    {
        foreach (var child in parent.Children)
        {
            if (child is WGWarnButton warn)
                warn.Disarm();
            else
                Disarm(child);
        }
    }

    #region Controls

    public static WGPanelBlock Block(string title, params Control[] actions) => new(Loc.GetString(title), 0, actions);

    /// <param name="widest">How wide the names may get before they are cut.</param>
    public static WGPanelLines Lines(float widest = 200) => new(2, 0, widest);

    /// <summary>Secondary text that wraps.</summary>
    public static RichTextLabel Note(string text) => WGPlayerPanelParts.Rich(Loc.GetString(text), WGPanelStyle.Muted);

    /// <summary>Controls side by side, on more lines when they don't fit.</summary>
    public static WrapContainer Row(params Control[] controls)
    {
        var row = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, HorizontalExpand = true };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    /// <summary>A text that is cut where it has to be, with buttons at its right.</summary>
    public static BoxContainer Entry(string text, params Control[] buttons)
    {
        var label = WGPlayerPanelParts.Label(text, WGPanelStyle.Text);
        label.ClipText = true;
        label.HorizontalExpand = true;
        label.ToolTip = text;
        label.MouseFilter = Control.MouseFilterMode.Pass;
        var row = WGPlayerPanelParts.Side(4, label);
        row.HorizontalExpand = true;
        foreach (var button in buttons)
        {
            row.AddChild(button);
        }

        return row;
    }

    public static LineEdit Field(string hint, float width, int longest, string text = "")
    {
        return new LineEdit { PlaceHolder = Loc.GetString(hint), SetWidth = width, SetHeight = WGPlayerPanelSizes.Button, Text = text, IsValid = typed => typed.Length <= longest };
    }

    /// <summary>A dropdown with a search box, as Shipmaster has them.</summary>
    public static WGDenPicker Picker(float width) => new(width);

    #endregion
}

/// <summary>A dropdown whose entries have IDs of their own. What is picked stays picked when they change.</summary>
public sealed class WGDenPicker : Control
{
    private readonly WGShipAdminDropdown _list = new();
    private List<WGDenChoice> _choices = new();

    public event Action? OnPicked;

    public WGDenPicker(float width)
    {
        SetWidth = width;
        SetHeight = WGPlayerPanelSizes.Button;
        AddChild(_list);
        _list.OnItemSelected += _ => OnPicked?.Invoke();
    }

    /// <summary>The ID of what is picked, or empty.</summary>
    public string Picked => _list.ItemCount > 0 && _list.SelectedId >= 0 && _list.SelectedId < _choices.Count ? _choices[_list.SelectedId].Id : string.Empty;

    /// <param name="first">What stands at the top for nothing, or null for no such entry.</param>
    public void Fill(IEnumerable<WGDenChoice> choices, string? first = null)
    {
        var wanted = choices.ToList();
        if (first != null)
            wanted.Insert(0, new WGDenChoice(string.Empty, Loc.GetString(first)));
        if (_choices.SequenceEqual(wanted))
            return;

        var picked = Picked;
        _choices = wanted;
        _list.Clear();
        for (var i = 0; i < wanted.Count; i++)
        {
            _list.AddItem(wanted[i].Name, i);
        }

        Pick(picked);
    }

    /// <summary>Picks an entry without telling anybody. One that isn't there picks the first.</summary>
    public void Pick(string id)
    {
        if (_choices.Count > 0)
            _list.SelectId(Math.Max(0, _choices.FindIndex(choice => choice.Id == id)));
    }
}
