using Content.Client._WG.Ghost;
using Content.Shared._WG.GhostHide;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.GhostHide;

/// <summary>
/// The players somebody hid from their ghost, in the ghost menu's settings: each by the name it went by then and the day, with
/// a button that asks staff to undo it.
/// </summary>
public sealed class WGGhostHideList : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly WGGhostHideSystem _hides;
    private readonly BoxContainer _rows;

    /// <summary>The buttons that ask staff, by the id of the hide, for tests.</summary>
    public readonly Dictionary<int, Button> Asks = new();

    public WGGhostHideList(GhostOrbitLook look, WGGhostHideSystem hides)
    {
        _look = look;
        _hides = hides;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        var caption = look.Text(look.Skin.Text);
        caption.Text = Loc.GetString("wg-ghost-hide-list-title");
        AddChild(caption);
        _rows = GhostOrbitLook.Down(4);
        AddChild(_rows);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _hides.OwnChanged += Show;
        Show();
        _hides.RequestList();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _hides.OwnChanged -= Show;
    }

    private void Show()
    {
        _rows.RemoveAllChildren();
        Asks.Clear();
        Note(_hides.Own.Count == 0 ? "wg-ghost-hide-list-empty" : "wg-ghost-hide-list-note");
        foreach (var hide in _hides.Own)
        {
            _rows.AddChild(Row(hide));
        }
    }

    private void Note(string text)
    {
        var note = new RichTextLabel { HorizontalExpand = true };
        note.SetMessage(Loc.GetString(text), _look.Skin.TextMuted);
        _rows.AddChild(note);
    }

    private BoxContainer Row(WGGhostHideEntry hide)
    {
        var line = GhostOrbitLook.Across();
        var name = _look.Fitted(_look.Skin.Text, tip: true);
        name.Text = hide.Name;
        line.AddChild(name);
        var day = _look.Text(_look.Skin.TextMuted, _look.Mono);
        day.Text = hide.Created.ToLocalTime().ToString("yyyy-MM-dd");
        line.AddChild(day);

        var ask = _look.Key(Loc.GetString(hide.Requested ? "wg-ghost-hide-asked" : "wg-ghost-hide-ask"), () => _hides.RequestUndo(hide.Id),
            Loc.GetString(hide.Requested ? "wg-ghost-hide-asked-tooltip" : "wg-ghost-hide-ask-tooltip"));
        ask.Disabled = hide.Requested;
        Asks[hide.Id] = ask;
        line.AddChild(ask);
        return line;
    }
}
