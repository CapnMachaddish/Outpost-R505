using System.Linq;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Eui;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel;

/// <summary>
/// The client's half of a Player Panel section: draws what the server's half with the same <see cref="Id"/> sends and
/// asks it for actions. A class derived from this is found by itself, in any module. See the module's README for an
/// example.
/// </summary>
public abstract class WGPlayerPanelSectionControl : BoxContainer
{
    private readonly List<(BaseButton Button, string Section, string Action, string? ToolTip)> _buttons = new();
    private bool _built;

    /// <summary>The id of the server's half.</summary>
    public abstract string Id { get; }

    /// <summary>Whether it is shown before the server has sent anything for it, because it is mostly buttons.</summary>
    public virtual bool ShownAtOnce => false;

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    /// <summary>Raised to show another tab.</summary>
    public event Action<string>? OnTab;

    /// <summary>Whom the panel is open on, and what the viewer may see.</summary>
    protected WGPlayerPanelView View { get; private set; } = new();

    /// <summary>This section as the server lists it for the viewer.</summary>
    protected WGPlayerPanelSectionInfo Info { get; private set; } = new();

    /// <summary>Whether the page has room for two columns.</summary>
    protected bool Wide { get; private set; } = true;

    protected WGPlayerPanelSectionControl()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = WGPlayerPanelSizes.BlockGap;
        HorizontalExpand = true;
    }

    /// <summary>Makes the controls. Runs once, when <see cref="View"/> and <see cref="Info"/> are first known.</summary>
    protected abstract void Build();

    /// <summary>
    /// Shows what the server sent. Runs each time something changed, so keep what the viewer is typing, and keep a row
    /// that says the same as before: one made anew under the pointer loses a press.
    /// </summary>
    protected abstract void Show(WGPlayerPanelData data);

    /// <summary>
    /// Another player or character is open. Empty what was typed for the one before. What was shown stays, dimmed, until
    /// the new data is in.
    /// </summary>
    protected virtual void SubjectChanged()
    {
    }

    /// <summary>The view changed, such as the viewer's flags. Buttons made with <see cref="ActionButton"/> need nothing.</summary>
    protected virtual void ViewChanged()
    {
    }

    /// <summary>The page got or lost the room for two columns, see <see cref="Wide"/>.</summary>
    protected virtual void WidthChanged()
    {
    }

    /// <summary>The viewer opened the tab the section stands in.</summary>
    public virtual void TabOpened()
    {
    }

    /// <summary>Called by the window when it crosses the width for two columns.</summary>
    public void SetWide(bool wide)
    {
        if (Wide == wide)
            return;

        Wide = wide;
        if (_built)
            WidthChanged();
    }

    /// <summary>Called by the window with each view.</summary>
    public void SetView(WGPlayerPanelView view, WGPlayerPanelSectionInfo info)
    {
        var other = View.User != view.User || View.Slot != view.Slot;
        View = view;
        Info = info;
        if (!_built)
        {
            _built = true;
            Build();
            WidthChanged();
        }
        else if (other)
        {
            // A first press meant for the last player must not be confirmed on this one.
            Disarm(this);
            SubjectChanged();
        }

        ForgetRemoved();
        foreach (var (button, section, action, toolTip) in _buttons)
        {
            Gate(button, section, action, toolTip);
        }

        ViewChanged();
    }

    /// <summary>Called by the window with what the server sent.</summary>
    public void SetData(WGPlayerPanelData data)
    {
        Show(data);
        ForgetRemoved();
    }

    /// <summary>Asks the server for an action on the player that is open.</summary>
    protected void Run(string action, WGPlayerPanelArgs? args = null, bool confirmed = false)
    {
        RunFor(Id, action, args, confirmed);
    }

    /// <summary><see cref="Run"/> for another section's action, such as a pinned tool in Quick Actions.</summary>
    protected void RunFor(string section, string action, WGPlayerPanelArgs? args, bool confirmed)
    {
        OnMessage?.Invoke(new WGPlayerPanelActionMessage(View.User, View.Slot, section, action, args, confirmed));
    }

    /// <summary>Whether the viewer may run an action on what is open. It is this section's unless another is named.</summary>
    protected bool Allowed(string action, string? section = null)
    {
        return Find(section ?? Id, action) is { Blocked: null } found
               && WGPlayerPanelIds.Allowed(View.ViewerFlags, found.Needs, found.Or);
    }

    /// <summary>Why the viewer can't run an action on what is open, in words; null when they can.</summary>
    protected string? Reason(string action, string? section = null)
    {
        if (Find(section ?? Id, action) is not { } info)
            return null;

        if (!WGPlayerPanelIds.Allowed(View.ViewerFlags, info.Needs, info.Or))
            return Loc.GetString("wg-player-panel-needs-flag", ("flag", info.Needs.ToString()));

        return info.Blocked is { } blocked ? Loc.GetString(blocked) : null;
    }

    /// <summary>Whether the server lists one of this section's actions at all.</summary>
    protected bool Listed(string action)
    {
        return Find(Id, action) != null;
    }

    /// <summary>Whether the viewer has this tab, for a button that leads there.</summary>
    protected bool HasTab(string tab)
    {
        return View.Sections.Any(section => section.Id == tab && WGPlayerPanelIds.IsTab(section.Id, section.Tab));
    }

    protected void OpenTab(string tab)
    {
        OnTab?.Invoke(tab);
    }

    #region Controls

    /// <summary>
    /// A button for one of the section's actions, with the name, the warning and the permission the server gave it. It
    /// greys itself and says why, and it is gone when the server doesn't list the action.
    /// </summary>
    /// <param name="icon">A Font Awesome name. In one row of buttons either all have one or none.</param>
    /// <param name="args">What to send with it, read when it is pressed.</param>
    /// <param name="section">The section whose action it is, if that isn't this one.</param>
    /// <param name="text">A label in place of the action's name.</param>
    /// <param name="wide">As wide as its parent, for a column of buttons.</param>
    protected Button ActionButton(string action, string? icon = null, Func<WGPlayerPanelArgs?>? args = null, string? toolTip = null,
        string? section = null, string? text = null, bool wide = false)
    {
        var owner = section ?? Id;
        var info = Find(owner, action);
        var button = MakeButton(
            text ?? (info == null ? action : Loc.GetString(info.Name)),
            info?.Warning is { } warning ? Loc.GetString(warning) : null,
            confirmed => RunFor(owner, action, args?.Invoke(), confirmed),
            icon,
            toolTip,
            wide);
        _buttons.Add((button, owner, action, toolTip));
        Gate(button, owner, action, toolTip);
        return button;
    }

    /// <summary>
    /// A plain button. With a warning it asks for a second press, and <paramref name="pressed"/> is told so.
    /// </summary>
    protected static Button MakeButton(string text, string? warning, Action<bool> pressed, string? icon = null, string? toolTip = null, bool wide = false)
    {
        return WGPlayerPanelParts.Button(text, warning, pressed, icon, toolTip, wide);
    }

    /// <summary>A part of the page: a heading, its buttons on the same line, and whatever is added under it.</summary>
    protected static WGPanelBlock Block(string title, params Control[] actions)
    {
        return new WGPanelBlock(title, 0, actions);
    }

    /// <summary>Lines whose names are as wide as the widest of them. Fill it with <see cref="Line"/>.</summary>
    protected static WGPanelLines Lines(params Control[] lines)
    {
        var box = new WGPanelLines(2);
        foreach (var line in lines)
        {
            box.AddChild(line);
        }

        return box;
    }

    /// <summary>A name and its value, which wraps. It belongs into <see cref="Lines"/>.</summary>
    protected static WGPanelLine Line(string name, string value)
    {
        return WGPlayerPanelParts.Line(name, value);
    }

    /// <summary>Text that wraps, and shows brackets in a name as they are.</summary>
    protected static RichTextLabel Text(string text)
    {
        return WGPlayerPanelParts.Rich(text);
    }

    /// <summary>Secondary text that wraps.</summary>
    protected static RichTextLabel Note(string text)
    {
        return WGPlayerPanelParts.Rich(text, WGPanelStyle.Muted);
    }

    /// <summary>Small secondary text that wraps.</summary>
    protected static RichTextLabel Small(string text)
    {
        return WGPlayerPanelParts.Rich(text, WGPanelStyle.Small);
    }

    /// <summary>Buttons side by side, on more lines when they don't fit.</summary>
    protected static WrapContainer Buttons(params Control[] controls)
    {
        var row = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, HorizontalExpand = true };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    #endregion

    /// <summary>An action as the server lists it for the viewer; null if they can't see its section.</summary>
    private WGPlayerPanelActionInfo? Find(string section, string action)
    {
        var info = section == Id ? Info : View.Sections.FirstOrDefault(listed => listed.Id == section);
        return info?.Actions.FirstOrDefault(listed => listed.Id == action);
    }

    /// <summary>Drops the buttons of a list that was built again.</summary>
    private void ForgetRemoved()
    {
        _buttons.RemoveAll(entry => !IsInside(entry.Button));
    }

    private bool IsInside(Control control)
    {
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent == this)
                return true;
        }

        return false;
    }

    private void Gate(BaseButton button, string section, string action, string? toolTip)
    {
        // One the server doesn't list leaves no hole: the others move up.
        button.Visible = Find(section, action) != null;
        var reason = Reason(action, section);
        WGPlayerPanelParts.SetOff(button, !Allowed(action, section));
        button.ToolTip = reason ?? toolTip;
    }

    /// <summary>Drops a first press on every button in here.</summary>
    protected static void Disarm(Control parent)
    {
        foreach (var child in parent.Children)
        {
            if (child is WGWarnButton warn)
                warn.Disarm();
            else
                Disarm(child);
        }
    }
}
