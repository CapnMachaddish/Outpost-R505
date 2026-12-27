using System.Linq;
using System.Numerics;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's readout: its groups, one under the other. Every section and row stays the same control from one update to
/// the next, and nothing changes place while the pointer is over the list.
/// </summary>
public sealed class GhostOrbitList : ScrollContainer
{
    /// <summary>Folded groups by key, kept for the whole client session. Ghosts and NPCs start folded.</summary>
    private static readonly HashSet<string> Shut = new() { GhostOrbitGroup.Ghosts, GhostOrbitGroup.Npcs };

    /// <summary>Groups that start folded and have been seen, so that one the player opened stays open.</summary>
    private static readonly HashSet<string> Met = new();

    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly BoxContainer _sections;
    private readonly Label _empty;
    private readonly Dictionary<string, GhostOrbitSection> _byKey = new();
    private List<GhostOrbitGroup> _groups = new();
    private bool _searching;
    private bool _held;
    private (string Group, GhostOrbitRowKey Row)? _picked;
    private bool _expanded;

    /// <summary>Raised when a target is clicked, or a header's button to its ship, place or owner.</summary>
    public event Action<NetEntity>? Chosen;

    /// <summary>Raised when the NPCs are unfolded and have to be asked for.</summary>
    public event Action? NpcsWanted;

    /// <summary>The sections as they stand, top to bottom.</summary>
    public IEnumerable<GhostOrbitSection> Sections => _sections.Children.OfType<GhostOrbitSection>();

    /// <summary>The row picked with a click or the arrow keys, or null.</summary>
    public GhostOrbitTarget? Picked => PickedRow()?.Target;

    /// <summary>The key of the group the picked row is in, or null.</summary>
    public string? PickedGroup => _picked?.Group;

    /// <summary>Whether the NPCs are unfolded.</summary>
    public static bool NpcsOpen => !Shut.Contains(GhostOrbitGroup.Npcs);

    public GhostOrbitList(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        HScrollEnabled = false;
        VerticalExpand = true;
        HorizontalExpand = true;

        var column = GhostOrbitLook.Down();
        AddChild(column);
        _sections = GhostOrbitLook.Down();
        column.AddChild(_sections);
        _empty = look.Text(look.Skin.TextMuted);
        _empty.Margin = new Thickness(12, 10);
        _empty.Visible = false;
        column.AddChild(_empty);
    }

    /// <summary>Shows the groups.</summary>
    /// <param name="groups">The groups in the order they should have.</param>
    /// <param name="searching">A search looks into folded groups too.</param>
    /// <param name="settle">Take the new order at once, because the player asked for it.</param>
    /// <param name="empty">What to say when there are none.</param>
    public void Show(List<GhostOrbitGroup> groups, bool searching, bool settle, string empty)
    {
        _groups = groups;
        _searching = searching;
        var frozen = !settle && PointerInside();
        _held = frozen;

        // The event that is unfolded can go on under another key: a notice becomes the event it told of.
        if (_picked is { } unfolded && unfolded.Row.Event != null && _orbit.Model.Held is { } held)
            _picked = (unfolded.Group, GhostOrbitRowKey.Of(held));

        var byKey = groups.ToDictionary(group => group.Key);
        foreach (var group in groups)
        {
            if (group.Folded && Met.Add(group.Key))
                Shut.Add(group.Key);
        }

        foreach (var key in _byKey.Keys.Where(key => !byKey.ContainsKey(key)).ToList())
        {
            _sections.RemoveChild(_byKey[key]);
            _byKey.Remove(key);
        }

        var order = GhostOrbitModel.KeepOrder(Sections.Select(section => section.Key).ToList(), groups.Select(group => group.Key).ToList(), frozen);
        for (var i = 0; i < order.Count; i++)
        {
            var group = byKey[order[i]];
            if (!_byKey.TryGetValue(group.Key, out var section))
            {
                section = new GhostOrbitSection(_look, _orbit, group);
                section.Folded += Fold;
                section.RowPressed += Press;
                section.Jumped += target =>
                {
                    // That is something else than the event kept here.
                    Unpick();
                    Again();
                    Choose(target, null);
                };
                _byKey[group.Key] = section;
                _sections.AddChild(section);
            }

            GhostOrbitLook.MoveTo(section, i);
            section.Update(group, IsOpen(group), frozen, _picked is { } picked && picked.Group == group.Key ? picked.Row : null, _expanded);
        }

        _empty.Visible = groups.Count == 0;
        GhostOrbitLook.Set(_empty, empty);
    }

    /// <summary>Whether every section on show is folded. A search has them open without that changing anything.</summary>
    public bool AllFolded => _groups.Count > 0 && _groups.All(group => Shut.Contains(group.Key));

    /// <summary>Folds every section on show, or opens them all when they are all folded. A search is left alone.</summary>
    public void FoldAll()
    {
        if (_searching || _groups.Count == 0)
            return;

        var open = AllFolded;
        foreach (var group in _groups)
        {
            if (!open)
                Shut.Add(group.Key);
            else if (Shut.Remove(group.Key) && group.Key == GhostOrbitGroup.Npcs)
                NpcsWanted?.Invoke();
        }

        Again();
    }

    /// <summary>Moves the picked row up or down through what is on show, without warping to it.</summary>
    public void Move(int step)
    {
        var rows = new List<(string Group, GhostOrbitRowKey Row)>();
        foreach (var section in Sections)
        {
            if (section.Open)
                rows.AddRange(section.Rows.Select(row => (section.Key, GhostOrbitRowKey.Of(row.Target))));
        }

        if (rows.Count == 0)
            return;

        var at = _picked is { } picked ? rows.IndexOf(picked) : -1;
        _picked = rows[at < 0 ? step > 0 ? 0 : rows.Count - 1 : Math.Clamp(at + step, 0, rows.Count - 1)];
        _expanded = false;
        _orbit.Hold(null);
        Again();
        ScrollToPicked();
    }

    /// <summary>Lets go of the picked row.</summary>
    public void Unpick()
    {
        _picked = null;
        _expanded = false;
        _orbit.Hold(null);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Whatever waited for the pointer to leave can move now.
        if (_held && !PointerInside())
            Again();

        var view = _orbit.View();
        var top = GlobalPosition.Y;
        var bottom = top + Height;
        foreach (var child in _sections.Children)
        {
            var from = child.GlobalPosition.Y;
            if (from < bottom && from + child.Height > top && child is GhostOrbitSection section)
                section.Aim(view, top, bottom);
        }
    }

    private void Again() => Show(_groups, _searching, settle: false, _empty.Text ?? string.Empty);

    private bool IsOpen(GhostOrbitGroup group) => _searching || !Shut.Contains(group.Key);

    private void Fold(GhostOrbitSection section)
    {
        // A search has everything open.
        if (_searching)
            return;

        if (!Shut.Remove(section.Key))
            Shut.Add(section.Key);
        else if (section.Key == GhostOrbitGroup.Npcs)
            NpcsWanted?.Invoke();

        Again();
    }

    /// <summary>The first click on a row warps and unfolds it; another folds it again.</summary>
    private void Press(GhostOrbitSection section, GhostOrbitRow row)
    {
        var key = (section.Key, GhostOrbitRowKey.Of(row.Target));
        var same = _picked == key;
        var over = _orbit.Model.IsOver(row.Target);
        _expanded = !same || !_expanded;
        _picked = key;
        _orbit.Hold(_expanded ? row.Target : null);
        Again();

        // One that is over is only looked at: there may be nothing there any more. A planet can open into its layers instead.
        if (over || _orbit.OpensToLines(row.Target))
            return;

        if (!same || _orbit.Watched != row.Target.Entity || !_orbit.Watching)
            Choose(row.Target.Entity, section.Key);
    }

    private void Choose(NetEntity target, string? group)
    {
        _orbit.Model.TourGroup = group;
        Chosen?.Invoke(target);
    }

    private GhostOrbitRow? PickedRow()
    {
        return _picked is { } picked && _byKey.TryGetValue(picked.Group, out var section) ? section.Row(picked.Row) : null;
    }

    private bool PointerInside()
    {
        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control == this)
                return true;
        }

        return false;
    }

    private void ScrollToPicked()
    {
        if (PickedRow() is not { } row)
            return;

        // A row made just now has no place yet; the next key press finds it.
        var top = row.GlobalPosition.Y - GlobalPosition.Y;
        if (top < 0f)
            SetScrollValue(new Vector2(0f, VScroll + top));
        else if (top + row.Height > Height)
            SetScrollValue(new Vector2(0f, VScroll + top + row.Height - Height));
    }
}
