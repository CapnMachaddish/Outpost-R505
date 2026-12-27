using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's Wide view: everybody in one table that sorts by any column. The player picks its columns, and
/// drags their headings to reorder them. Staff have more to pick from. Like the list, it keeps its rows and moves none of them
/// under the pointer.
/// </summary>
public sealed class GhostOrbitTable : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly BoxContainer _headings;
    private readonly ScrollContainer _scroll;
    private readonly BoxContainer _body;
    private readonly Label _empty;
    private readonly Dictionary<GhostOrbitColumn, GhostOrbitHeading> _keys = new();
    private readonly IConfigurationManager _cfg;
    private string? _setting;
    private readonly Dictionary<NetEntity, Row> _rows = new();
    private bool? _admin;
    private GhostOrbitColumn _sort = GhostOrbitColumn.Character;
    private bool _descending;
    private bool _held;
    private NetEntity _picked;

    /// <summary>Raised when somebody is clicked.</summary>
    public event Action<NetEntity>? Chosen;

    /// <summary>The headings, left to right.</summary>
    public IEnumerable<GhostOrbitHeading> Headings => _headings.Children.OfType<GhostOrbitHeading>();

    /// <summary>The rows, in the order they should stand in.</summary>
    public IEnumerable<GhostOrbitRowButton> Rows => _body.Children.OfType<GhostOrbitRowButton>();

    /// <summary>Everybody in the table, top to bottom.</summary>
    public IEnumerable<GhostOrbitTarget> Shown => _body.Children.OfType<Row>().Select(row => row.Target);

    /// <summary>Whoever was picked with a click or the arrow keys, or null.</summary>
    public GhostOrbitTarget? Picked => _rows.TryGetValue(_picked, out var row) ? row.Target : null;

    public GhostOrbitTable(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        _cfg = IoCManager.Resolve<IConfigurationManager>();
        Orientation = LayoutOrientation.Vertical;
        VerticalExpand = true;
        HorizontalExpand = true;

        _headings = GhostOrbitLook.Across(2);
        _headings.Margin = new Thickness(11, 3, 8, 3);
        AddChild(_headings);

        _scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        AddChild(_scroll);
        var column = GhostOrbitLook.Down();
        _scroll.AddChild(column);
        _body = GhostOrbitLook.Down();
        column.AddChild(_body);
        _empty = look.Text(look.Skin.TextMuted);
        _empty.Margin = new Thickness(12, 10);
        _empty.Visible = false;
        column.AddChild(_empty);
    }

    /// <summary>Shows everybody the search and the filters leave.</summary>
    /// <param name="settle">Take the new order at once, because the player asked for it.</param>
    /// <param name="empty">What to say when nobody is left.</param>
    public void Show(bool settle, string empty)
    {
        var model = _orbit.Model;
        var setting = _cfg.GetCVar(WGGhostMenuCVars.TableColumns);
        if (_admin != model.Admin || _setting != setting)
            BuildHeadings(model.Admin, setting);

        var frozen = !settle && PointerInside();
        _held = frozen;

        var people = Sorted(model.People());
        var byEntity = new Dictionary<NetEntity, GhostOrbitTarget>();
        foreach (var person in people)
        {
            byEntity[person.Entity] = person;
        }

        foreach (var gone in _rows.Keys.Where(entity => !byEntity.ContainsKey(entity)).ToList())
        {
            _body.RemoveChild(_rows[gone]);
            _rows.Remove(gone);
        }

        var order = GhostOrbitModel.KeepOrder(Shown.Select(person => person.Entity).ToList(), people.Select(person => person.Entity).Distinct().ToList(), frozen);
        for (var i = 0; i < order.Count; i++)
        {
            var entity = order[i];
            if (!_rows.TryGetValue(entity, out var row))
            {
                row = new Row(_look, _orbit, _keys.Keys);
                row.OnPressed += _ => Press(entity);
                _rows[entity] = row;
                _body.AddChild(row);
            }

            GhostOrbitLook.MoveTo(row, i);

            row.Update(byEntity[entity]);
            row.Picked = entity == _picked;
        }

        _empty.Visible = order.Count == 0;
        GhostOrbitLook.Set(_empty, empty);
    }

    /// <summary>Sorts by a column, and the other way round when it already does.</summary>
    public void SortBy(GhostOrbitColumn column)
    {
        if (column == GhostOrbitColumn.Actions)
            return;

        _descending = _sort == column && !_descending;
        _sort = column;
        foreach (var (of, key) in _keys)
        {
            Caption(key, of);
        }

        Show(settle: true, _empty.Text ?? string.Empty);
        ScrollToTop();
    }

    /// <summary>Moves the picked row up or down, without warping to it.</summary>
    public void Move(int step)
    {
        var rows = _body.Children.OfType<Row>().ToList();
        if (rows.Count == 0)
            return;

        var at = rows.FindIndex(shown => shown.Target.Entity == _picked);
        var row = rows[at < 0 ? step > 0 ? 0 : rows.Count - 1 : Math.Clamp(at + step, 0, rows.Count - 1)];
        Pick(row.Target.Entity);

        var top = row.GlobalPosition.Y - _scroll.GlobalPosition.Y;
        if (top < 0f)
            _scroll.SetScrollValue(new Vector2(0f, _scroll.VScroll + top));
        else if (top + row.Height > _scroll.Height)
            _scroll.SetScrollValue(new Vector2(0f, _scroll.VScroll + top + row.Height - _scroll.Height));
    }

    /// <summary>Takes over the order of the table this one stands in for.</summary>
    public void SortLike(GhostOrbitTable other) => (_sort, _descending) = (other._sort, other._descending);

    public void ScrollToTop() => _scroll.SetScrollValue(Vector2.Zero);

    /// <summary>Lets go of the picked row.</summary>
    public void Unpick() => Pick(NetEntity.Invalid);

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_held && !PointerInside())
            Show(settle: false, _empty.Text ?? string.Empty);
    }

    private void Press(NetEntity entity)
    {
        Pick(entity);
        Chosen?.Invoke(entity);
    }

    private void Pick(NetEntity entity)
    {
        _picked = entity;
        foreach (var (of, row) in _rows)
        {
            row.Picked = of == entity;
        }
    }

    /// <summary>The headings the player picked, of those they may have. The rows have other cells then, so they go.</summary>
    private void BuildHeadings(bool admin, string setting)
    {
        _admin = admin;
        _setting = setting;
        _headings.RemoveAllChildren();
        _keys.Clear();
        _body.RemoveAllChildren();
        _rows.Clear();
        foreach (var column in GhostOrbitTableColumns.Parse(setting))
        {
            if (!admin && GhostOrbitTableColumns.Staff(column))
                continue;

            var key = new GhostOrbitHeading(_look, column);
            key.Sorted += SortBy;
            key.Dragged += Mark;
            key.Dropped += Drop;
            _keys[column] = key;
            _headings.AddChild(key);
        }

        if (!_keys.ContainsKey(_sort))
            (_sort, _descending) = (GhostOrbitColumn.Character, false);
        foreach (var (column, key) in _keys)
        {
            Caption(key, column);
        }
    }

    /// <summary>The heading a dragged one would go before at some place across the screen, or null for the end.</summary>
    private GhostOrbitHeading? HeadingAt(float x)
    {
        foreach (var child in _headings.Children)
        {
            if (child is GhostOrbitHeading heading && x < heading.GlobalPosition.X + heading.Width / 2f)
                return heading;
        }

        return null;
    }

    private void Mark(GhostOrbitHeading dragged, float x)
    {
        var at = HeadingAt(x);
        foreach (var heading in _keys.Values)
        {
            heading.Mark = heading == at ? GhostOrbitHeading.Side.Left
                : at == null && heading.GetPositionInParent() == _headings.ChildCount - 1 ? GhostOrbitHeading.Side.Right
                : GhostOrbitHeading.Side.None;
        }
    }

    private void Drop(GhostOrbitHeading dragged, float x)
    {
        var before = HeadingAt(x)?.Column;
        foreach (var heading in _keys.Values)
        {
            heading.Mark = GhostOrbitHeading.Side.None;
        }

        var columns = GhostOrbitTableColumns.Parse(_setting ?? string.Empty);
        GhostOrbitTableColumns.Move(columns, dragged.Column, before);
        _cfg.SetCVar(WGGhostMenuCVars.TableColumns, GhostOrbitTableColumns.Write(columns));
        _cfg.SaveToFile();
        Show(settle: true, _empty.Text ?? string.Empty);
    }

    private void Caption(GhostOrbitHeading key, GhostOrbitColumn column)
    {
        var name = GhostOrbitTableColumns.Name(column);
        var sorted = column == _sort;
        GhostOrbitLook.Set(key.Label, sorted
            ? Loc.GetString(_descending ? "wg-ghost-orbit-column-descending" : "wg-ghost-orbit-column-ascending", ("column", name))
            : name);
        key.Label.FontColorOverride = sorted ? _look.Skin.Accent : null;
        key.ToolTip = Loc.GetString(column == GhostOrbitColumn.Actions ? "wg-ghost-orbit-heading-tooltip-fixed" : "wg-ghost-orbit-heading-tooltip", ("column", name));
    }

    private List<GhostOrbitTarget> Sorted(List<GhostOrbitTarget> people)
    {
        var words = StringComparer.CurrentCultureIgnoreCase;
        var ordered = _sort switch
        {
            GhostOrbitColumn.Health => Order(people, person => person.Damage is { } damage ? 1f - damage : 1f, Comparer<float>.Default),
            GhostOrbitColumn.Playtime => Order(people, person => person.Playtime ?? TimeSpan.Zero, Comparer<TimeSpan>.Default),
            GhostOrbitColumn.Balance => Order(people, person => person.Balance ?? 0, Comparer<int>.Default),
            GhostOrbitColumn.Watching => Order(people, person => person.Followers, Comparer<int>.Default),
            GhostOrbitColumn.Distance => Order(people, person => _orbit.Model.DistanceTo(person) ?? float.MaxValue, Comparer<float>.Default),
            GhostOrbitColumn.Username => Order(people, person => person.Username ?? string.Empty, words),
            GhostOrbitColumn.Job => Order(people, person => person.Detail ?? string.Empty, words),
            GhostOrbitColumn.Faction => Order(people, person => GhostOrbitModel.Tag(person), words),
            GhostOrbitColumn.Company => Order(people, person => person.CompanyTag ?? string.Empty, words),
            GhostOrbitColumn.Ship => Order(people, person => _orbit.Model.HullName(person.Hull) ?? string.Empty, words),
            GhostOrbitColumn.Place => Order(people, person => GhostOrbitModel.PlaceName(person.Place), words),
            _ => Order(people, person => person.Name, words),
        };
        return ordered.ThenBy(person => person.Name, words).ToList();
    }

    private IOrderedEnumerable<GhostOrbitTarget> Order<T>(List<GhostOrbitTarget> people, Func<GhostOrbitTarget, T> key, IComparer<T> comparer)
    {
        return _descending ? people.OrderByDescending(key, comparer) : people.OrderBy(key, comparer);
    }

    private bool PointerInside()
    {
        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control == _scroll)
                return true;
        }

        return false;
    }

    /// <summary>One person in the table.</summary>
    private sealed class Row : GhostOrbitRowButton
    {
        private readonly GhostOrbitLook _look;
        private readonly GhostOrbitSystem _orbit;
        private readonly Dictionary<GhostOrbitColumn, GhostOrbitText> _cells = new();
        private readonly Label _star;
        private readonly Label _antagonist;
        private readonly GhostOrbitTag _tag;

        public GhostOrbitTarget Target { get; private set; }

        public Row(GhostOrbitLook look, GhostOrbitSystem orbit, IEnumerable<GhostOrbitColumn> columns) : base(look)
        {
            _look = look;
            _orbit = orbit;
            OnMouseEntered += _ => _orbit.PointAt(Target.Entity);
            OnMouseExited += _ => _orbit.StopPointingAt(Target.Entity);
            OnKeyBindDown += args => _orbit.OnEntryKey(Target.Entity, args);
            var line = GhostOrbitLook.Across(2);
            AddChild(line);

            _star = WGFontAwesome.Label("star", look.Scaled(10));
            _star.FontColorOverride = look.Skin.Accent;
            _antagonist = look.Text(look.Skin.Staff, look.Mono);
            _antagonist.Text = Loc.GetString("wg-ghost-orbit-mark-antagonist");
            _tag = new GhostOrbitTag(look);

            foreach (var column in columns)
            {
                var staff = GhostOrbitTableColumns.Staff(column);

                // The margin keeps what is at the end of a cell off the next column.
                var cell = new GhostOrbitNameLine { SizeFlagsStretchRatio = GhostOrbitTableColumns.Share(column), Margin = new Thickness(0, 0, 8, 0) };
                line.AddChild(cell);
                if (column == GhostOrbitColumn.Faction)
                {
                    cell.AddChild(_tag);
                    continue;
                }

                if (column == GhostOrbitColumn.Actions)
                {
                    cell.AddChild(Actions());
                    continue;
                }

                var font = column is GhostOrbitColumn.Character or GhostOrbitColumn.Job or GhostOrbitColumn.Ship or GhostOrbitColumn.Place ? null : look.Mono;
                var text = look.Fitted(staff ? look.Skin.Staff : look.Skin.Text, font);
                text.Natural = true;
                cell.AddChild(text);
                _cells[column] = text;
                if (column != GhostOrbitColumn.Character)
                    continue;

                cell.AddChild(_star);
                cell.AddChild(_antagonist);
            }
        }

        /// <summary>The admin tools there are commands for, each as an icon. One the admin may not use is left out.</summary>
        private BoxContainer Actions()
        {
            var keys = GhostOrbitLook.Across(2);
            if (_orbit.CanOpenPlayerPanel())
                keys.AddChild(_look.IconKey("id-card", Loc.GetString("wg-ghost-orbit-player-panel"), () => _orbit.OpenPlayerPanel(Target)));
            if (_orbit.CanDo(GhostOrbitSystem.NotesCommand))
                keys.AddChild(_look.IconKey("note-sticky", Loc.GetString("wg-ghost-orbit-notes"), () => _orbit.Do(GhostOrbitSystem.NotesCommand, Target)));
            if (_orbit.CanAhelp())
                keys.AddChild(_look.IconKey("comment", Loc.GetString("wg-ghost-orbit-ahelp"), () => _orbit.OpenAhelp(Target)));
            return keys;
        }

        protected override void ExitedTree()
        {
            base.ExitedTree();
            _orbit.StopPointingAt(Target.Entity);
        }

        public void Update(GhostOrbitTarget target)
        {
            Target = target;
            var skin = _look.Skin;
            var alive = GhostOrbitModel.IsAlive(target);
            var well = alive && target.Category != GhostOrbitCategory.Critical;
            var own = _orbit.Model.OwnedShip(target);

            Say(GhostOrbitColumn.Character, target.Name, alive ? skin.Text : skin.TextMuted);
            Say(GhostOrbitColumn.Username, target.Username ?? string.Empty);
            Say(GhostOrbitColumn.Job, target.Detail ?? string.Empty);
            Say(GhostOrbitColumn.Company, target.CompanyTag ?? string.Empty);
            Say(GhostOrbitColumn.Ship, _orbit.Model.HullName(target.Hull) ?? string.Empty);
            Say(GhostOrbitColumn.Place, GhostOrbitModel.PlaceName(target.Place));
            Say(GhostOrbitColumn.Distance, _orbit.Model.DistanceTo(target) is { } metres ? GhostOrbitLook.Distance(metres) : string.Empty);
            Say(GhostOrbitColumn.Watching, target.Followers > 0 ? target.Followers.ToString() : string.Empty);
            Say(GhostOrbitColumn.Balance, target.Balance is { } balance ? GhostOrbitLook.Money(balance) : string.Empty);
            Say(GhostOrbitColumn.Health, well && target.Damage is { } damage
                ? Loc.GetString("wg-ghost-orbit-percent", ("percent", (int) MathF.Round((1 - damage) * 100)))
                : GhostOrbitModel.Status(target),
                well ? target.Damage is { } hurt ? _look.HealthColor(hurt) : skin.Text : _look.StatusColor(target));
            Say(GhostOrbitColumn.Playtime, target.Playtime is { } played ? Loc.GetString("wg-ghost-orbit-hours", ("hours", (int) played.TotalHours)) : string.Empty);

            _tag.Set(GhostOrbitModel.Tag(target), target.FactionColor);
            Edge = _look.Edge(target);
            _star.Visible = own != null;
            _antagonist.Visible = target.Antagonist;

            // What a narrow column cuts can be read here.
            var name = own is { } ship ? Loc.GetString("wg-ghost-orbit-owns-tooltip", ("name", target.Name), ("ship", ship.Name)) : target.Name;
            ToolTip = string.Join("\n", new[] { name, target.Username, target.Detail, target.Company, _orbit.Model.HullName(target.Hull) }.Where(text => !string.IsNullOrEmpty(text)));
        }

        private void Say(GhostOrbitColumn column, string text, Color? color = null)
        {
            if (!_cells.TryGetValue(column, out var cell))
                return;

            cell.Text = text;
            if (color is { } shade)
                cell.FontColorOverride = shade;
        }
    }
}
