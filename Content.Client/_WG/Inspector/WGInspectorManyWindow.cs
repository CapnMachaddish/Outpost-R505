using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._WG.ShipAdmin;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Inspector;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Inspector;

/// <summary>
/// Changes one value on many entities: which ones, a list of them with what they have now, the new value, and a button
/// that says how many it will reach before it does.
/// </summary>
public sealed class WGInspectorManyWindow : FancyWindow
{
    private readonly NetEntity _entity;
    private readonly WGInspectorPath _path;
    private readonly WGInspectorSystem _system;
    private readonly WGShipAdminDropdown _scope = new() { HorizontalExpand = true };
    private readonly LineEdit _text;
    private readonly CheckBox _none;
    private readonly BoxContainer _list = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
    private readonly Label _count = WGInspectorUi.Line(string.Empty, "LabelSubText");
    private readonly WGWarnButton _apply;
    private readonly Dictionary<NetEntity, CheckBox> _picked = new();
    private int _total;

    public WGInspectorManyWindow(NetEntity entity, WGInspectorRow row, WGInspectorSystem system)
    {
        _entity = entity;
        _path = row.Path;
        _system = system;
        Title = Loc.GetString("wg-inspector-many-title", ("field", row.Path.ToString()));
        MinSize = new Vector2(440, 360);
        SetSize = new Vector2(560, 600);

        foreach (var scope in Enum.GetValues<WGInspectorScope>())
        {
            _scope.AddItem(Loc.GetString($"wg-inspector-scope-{scope.ToString().ToLowerInvariant()}"), (int) scope);
        }

        _scope.OnItemSelected += args => Ask((WGInspectorScope) args.Id);
        _text = new LineEdit { Text = row.Value.Text ?? string.Empty, HorizontalExpand = true };
        _text.OnTextChanged += _ => UpdateCount();
        _none = new CheckBox { Text = Loc.GetString("wg-inspector-none"), Visible = row.Nullable, Pressed = row.Value.Null };
        _none.OnPressed += _ => UpdateCount();
        _apply = new WGWarnButton { Text = Loc.GetString("wg-inspector-many-apply") };
        _apply.OnConfirmed += _ => Apply();

        WGInspectorUi.Fill(this, WGInspectorUi.Column(
            _scope,
            WGInspectorUi.Row(new Label { Text = Loc.GetString("wg-inspector-many-value") }, _text, _none),
            new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _list } },
            WGInspectorUi.Row(
                WGInspectorUi.Text(Loc.GetString("wg-inspector-many-all"), () => PickAll(true)),
                WGInspectorUi.Text(Loc.GetString("wg-inspector-many-none"), () => PickAll(false)),
                _count,
                _apply)));
        Ask(WGInspectorScope.ShipPrototype);
    }

    private void Ask(WGInspectorScope scope)
    {
        _list.RemoveAllChildren();
        _picked.Clear();
        _total = 0;
        UpdateCount();
        _system.Send(new WGInspectorManyRequest { Entity = _entity, Path = _path, Scope = scope });
    }

    /// <summary>Lists what the server found, all of it picked.</summary>
    public void Display(WGInspectorMany many)
    {
        if (many.Path.Key != _path.Key || (int) many.Scope != _scope.SelectedId)
            return;

        _list.RemoveAllChildren();
        _picked.Clear();
        _total = many.Total;
        foreach (var row in many.Rows)
        {
            var box = new CheckBox { Pressed = true };
            box.OnPressed += _ => UpdateCount();
            _picked[row.Entity] = box;
            var value = WGInspectorUi.Line(WGInspectorRowControl.Show(row.Value), "LabelSubText");
            _list.AddChild(WGInspectorUi.Row(box, WGInspectorUi.Line($"{row.Name} ({row.Entity})"), value));
        }

        UpdateCount();
    }

    private void PickAll(bool picked)
    {
        foreach (var box in _picked.Values)
        {
            box.Pressed = picked;
        }

        UpdateCount();
    }

    private void UpdateCount()
    {
        var count = _picked.Values.Count(box => box.Pressed);
        _text.Editable = !_none.Pressed;
        var total = _total.ToString("N0", CultureInfo.InvariantCulture);
        WGInspectorUi.Say(_count, _total > _picked.Count
            ? Loc.GetString("wg-inspector-many-count-cut", ("count", count), ("listed", _picked.Count), ("total", total))
            : Loc.GetString("wg-inspector-many-count", ("count", count), ("total", total)));

        // A press that was asked for with another count or value must not go through with this one.
        _apply.Disarm();
        _apply.Disabled = count == 0;
        _apply.Warning = Loc.GetString("wg-inspector-many-warning",
            ("count", count),
            ("field", _path.ToString()),
            ("value", _none.Pressed ? Loc.GetString("wg-inspector-none") : _text.Text));
    }

    private void Apply()
    {
        _system.Send(new WGInspectorManyChangeRequest
        {
            Entity = _entity,
            Path = _path,
            Scope = (WGInspectorScope) _scope.SelectedId,
            Text = _text.Text,
            Null = _none.Pressed,
            Targets = _picked.Where(pair => pair.Value.Pressed).Select(pair => pair.Key).ToList(),
        });
        Close();
    }
}
