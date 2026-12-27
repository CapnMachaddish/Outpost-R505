using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.ShipAdmin;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>
/// One group of the ghost menu: a printed plate that folds it, with a button to the ship or place itself, the owner when they
/// are elsewhere, and its rows. Rows are kept by target, so an update never swaps one out from under the pointer.
/// </summary>
public sealed class GhostOrbitSection : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly ContainerButton _header;
    private readonly Label _chevron;
    private readonly GhostOrbitText _title;
    private readonly GhostOrbitTag _tag;
    private readonly Label _count;
    private readonly GhostOrbitText _note;
    private readonly ContainerButton _jump;
    private readonly ProgressBar _condition;
    private readonly WGShipAdminCompass _compass;
    private GhostOrbitTarget? _hull;
    private readonly GhostOrbitRowButton _owner;
    private readonly GhostOrbitText _ownerName;
    private readonly Label _ownerUsername;
    private readonly GhostOrbitText _ownerWhere;
    private readonly GhostOrbitColumns _body;
    private readonly Dictionary<GhostOrbitRowKey, GhostOrbitRow> _rows = new();
    private bool? _shownOpen;
    private bool _hovered;
    private GhostOrbitGroup _group;

    /// <summary>Raised when the header is clicked.</summary>
    public event Action<GhostOrbitSection>? Folded;

    /// <summary>Raised when a row is clicked.</summary>
    public event Action<GhostOrbitSection, GhostOrbitRow>? RowPressed;

    /// <summary>Raised to warp to the group's ship or place, or to its owner.</summary>
    public event Action<NetEntity>? Jumped;

    public string Key => _group.Key;
    public ContainerButton Header => _header;
    public bool Open => _body.Visible;
    public GhostOrbitText Title => _title;

    /// <summary>What the line under the header says, or null while there is none.</summary>
    public string? Note => _note.Visible ? _note.Text : null;

    /// <summary>The rows as they stand, top to bottom.</summary>
    public IEnumerable<GhostOrbitRow> Rows => _body.Children.OfType<GhostOrbitRow>();

    public GhostOrbitSection(GhostOrbitLook look, GhostOrbitSystem orbit, GhostOrbitGroup group)
    {
        _look = look;
        _orbit = orbit;
        _group = group;
        Orientation = LayoutOrientation.Vertical;
        var skin = look.Skin;

        _header = new ContainerButton { StyleBoxOverride = look.HeaderBox(group, false), MinHeight = 26 };
        _header.OnPressed += _ => Folded?.Invoke(this);
        _header.OnKeyBindDown += args => _orbit.OnEntryKey(_group.Jump, args);
        _header.OnMouseEntered += _ => Paint(true);
        _header.OnMouseExited += _ => Paint(false);
        AddChild(_header);

        var plate = GhostOrbitLook.Across();
        _header.AddChild(plate);
        _chevron = new Label { FontColorOverride = skin.Text, MinWidth = 10 };
        _title = look.Fitted(skin.Text, look.Heading);
        _tag = new GhostOrbitTag(look);
        _count = look.Text(skin.Text, look.Mono);
        _jump = look.IconKey("location-arrow", Loc.GetString("wg-ghost-orbit-jump-tooltip"), () => Jumped?.Invoke(_group.Jump));
        plate.AddChild(_chevron);
        plate.AddChild(_title);
        plate.AddChild(_tag);
        _condition = look.HealthBar(34);
        plate.AddChild(_condition);
        plate.AddChild(_count);
        _compass = new WGShipAdminCompass { Colour = skin.Text };
        plate.AddChild(_compass);
        plate.AddChild(_jump);

        // On a line of its own: after the count it would take the room of the name.
        _note = look.Fitted(skin.TextMuted, tip: true);
        _note.Margin = new Thickness(12, 2);
        AddChild(_note);

        _owner = new GhostOrbitRowButton(look) { MinHeight = 22 };
        _owner.OnPressed += _ =>
        {
            if (_group.Owner.Valid)
                Jumped?.Invoke(_group.Owner);
        };
        _owner.OnKeyBindDown += args => _orbit.OnEntryKey(_group.Owner, args);
        AddChild(_owner);

        var line = GhostOrbitLook.Across();
        _owner.AddChild(line);
        var star = WGFontAwesome.Label("star", look.Scaled(10));
        star.FontColorOverride = skin.TextMuted;
        star.MinWidth = 18;
        line.AddChild(star);
        _ownerName = look.Fitted(skin.TextMuted);
        _ownerName.SizeFlagsStretchRatio = 3;
        _ownerUsername = look.Text(skin.Staff, look.Mono);
        _ownerWhere = look.Fitted(skin.TextMuted);
        _ownerWhere.SizeFlagsStretchRatio = 2;
        _ownerWhere.Right = true;
        line.AddChild(_ownerName);
        line.AddChild(_ownerUsername);
        line.AddChild(_ownerWhere);

        _body = new GhostOrbitColumns(look.Columns);
        AddChild(_body);
    }

    /// <summary>Points the arrows of the rows that are in view, by how far down the screen those start and end.</summary>
    public void Aim(GhostOrbitView? view, float top, float bottom)
    {
        if (_hull is { } hull)
            _orbit.Aim(_compass, hull, view);
        if (!Open)
            return;

        var body = _body.GlobalPosition.Y;
        foreach (var child in _body.Children)
        {
            var from = body + child.Position.Y;
            if (from < bottom && from + child.Height > top && child is GhostOrbitRow row)
                row.Aim(view);
        }
    }

    private void Paint(bool hovered)
    {
        _hovered = hovered;
        _header.StyleBoxOverride = _look.HeaderBox(_group, hovered);
    }

    public GhostOrbitRow? Row(GhostOrbitRowKey key) => _rows.GetValueOrDefault(key);

    /// <summary>Shows a group as it is now.</summary>
    /// <param name="group">The group; the same key for the life of the section.</param>
    /// <param name="open">Whether its rows show.</param>
    /// <param name="frozen">Keep the rows where they are, with new ones at the end.</param>
    /// <param name="picked">The row picked with a click or the arrow keys, if it is in this section.</param>
    /// <param name="expanded">Whether that row is unfolded.</param>
    public void Update(GhostOrbitGroup group, bool open, bool frozen, GhostOrbitRowKey? picked, bool expanded)
    {
        _group = group;
        if (_shownOpen != open)
        {
            _shownOpen = open;
            WGFontAwesome.SetIcon(_chevron, open ? "chevron-down" : "chevron-right", _look.Scaled(11));
        }

        _title.Text = group.Title;
        _header.ToolTip = group.Title;
        _title.FontColorOverride = _look.HeaderText(group);
        Paint(_hovered);
        _tag.Set(group.Tag, group.TagColor);
        GhostOrbitLook.Set(_count, Count(group));
        _jump.Visible = group.Jump.Valid;
        _hull = _orbit.Model.TryGet(group.Jump, out var hull) ? hull : null;
        _compass.Visible = _hull != null;
        _look.SetHealth(_condition, 1f - _hull?.Condition);
        _note.Visible = open && group.Note != null;
        _note.Text = group.Note ?? string.Empty;
        ShowOwner(group, open);

        _body.Visible = open;
        if (!open)
        {
            // A folded group costs nothing.
            _body.RemoveAllChildren();
            _rows.Clear();
            return;
        }

        var targets = new Dictionary<GhostOrbitRowKey, GhostOrbitTarget>();
        var wanted = new List<GhostOrbitRowKey>(group.Rows.Count);
        foreach (var target in group.Rows)
        {
            var key = GhostOrbitRowKey.Of(target);
            if (targets.TryAdd(key, target))
                wanted.Add(key);
        }

        foreach (var key in _rows.Keys.Where(key => !targets.ContainsKey(key)).ToList())
        {
            _body.RemoveChild(_rows[key]);
            _rows.Remove(key);
        }

        var shown = Rows.Select(row => GhostOrbitRowKey.Of(row.Target)).ToList();
        var order = GhostOrbitModel.KeepOrder(shown, wanted, frozen);
        for (var i = 0; i < order.Count; i++)
        {
            var key = order[i];
            if (!_rows.TryGetValue(key, out var row))
            {
                row = new GhostOrbitRow(_look, _orbit);
                row.Pressed += pressed => RowPressed?.Invoke(this, pressed);
                _rows[key] = row;
                _body.AddChild(row);
            }

            GhostOrbitLook.MoveTo(row, i);

            var isPicked = picked == key;
            row.Update(targets[key], isPicked, isPicked && expanded, group.Jump.Valid && targets[key].Hull == group.Jump);
        }
    }

    private void ShowOwner(GhostOrbitGroup group, bool open)
    {
        _owner.Visible = open && !group.OwnerAboard && !string.IsNullOrEmpty(group.OwnerName);
        if (!_owner.Visible)
            return;

        _ownerName.Text = Loc.GetString("wg-ghost-orbit-ship-owner", ("owner", group.OwnerName!));
        _ownerUsername.Visible = group.OwnerUsername != null;
        GhostOrbitLook.Set(_ownerUsername, group.OwnerUsername ?? string.Empty);
        _ownerWhere.Text = group.OwnerWhere ?? string.Empty;
        _owner.Disabled = !group.Owner.Valid;
        _owner.ToolTip = Loc.GetString(group.Owner.Valid ? "wg-ghost-orbit-owner-tooltip" : "wg-ghost-orbit-owner-unknown-tooltip");
    }

    private static string Count(GhostOrbitGroup group)
    {
        var parts = new List<string> { group.Count.ToString() };
        if (group.Distance is { } metres and < float.MaxValue)
            parts.Add(GhostOrbitLook.Distance(metres));

        return string.Join(" · ", parts);
    }
}
