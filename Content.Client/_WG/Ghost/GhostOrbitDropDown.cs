using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// A filter of the ghost menu: a button that says what is picked, and a list with tick boxes under it. The list stays open
/// while entries are ticked, and shuts on a click elsewhere or Escape.
/// </summary>
public sealed class GhostOrbitDropDown : Button
{
    private const float TallestList = 340;
    private const float NarrowestList = 230;

    /// <summary>A click on the button shuts its open list first; this soon after, it is not meant to open it again.</summary>
    private static readonly TimeSpan SameClick = TimeSpan.FromSeconds(0.05);

    private readonly GhostOrbitLook _look;
    private readonly IGameTiming _timing;
    private readonly string _title;
    private readonly GhostOrbitText _caption;
    private readonly Popup _popup;
    private readonly BoxContainer _entries;
    private readonly Label _nothing;
    private readonly Dictionary<string, Entry> _rows = new();
    private TimeSpan _shutAt;
    private bool _mayOpen = true;

    /// <summary>Raised to have <see cref="Show"/> called with the entries as they are now, before the list opens.</summary>
    public event Action? Opening;

    /// <summary>Raised when an entry is ticked or unticked.</summary>
    public event Action<string>? Ticked;

    public bool IsOpen => _popup.Visible;

    /// <summary>What the button says, when there is room for it.</summary>
    public string Caption => _caption.Text;

    /// <summary>The entries as they stand, top to bottom.</summary>
    public IEnumerable<GhostOrbitOption> Options => _entries.Children.OfType<Entry>().Select(entry => entry.Option);

    public GhostOrbitDropDown(GhostOrbitLook look, string title, string tooltip)
    {
        _look = look;
        _title = title;
        _timing = IoCManager.Resolve<IGameTiming>();
        AddStyleClass("ButtonSmall");
        HorizontalExpand = true;
        ToolTip = tooltip;
        Label.Visible = false;

        var line = GhostOrbitLook.Across(4);
        AddChild(line);
        _caption = look.Fitted(look.Skin.Text, look.KeyFont);
        _caption.Text = title;
        line.AddChild(_caption);
        var arrow = WGFontAwesome.Label("caret-down", look.Scaled(11));
        arrow.FontColorOverride = look.Skin.TextMuted;
        line.AddChild(arrow);

        _entries = GhostOrbitLook.Down();
        _nothing = look.Text(look.Skin.TextMuted);
        _nothing.Text = Loc.GetString("wg-ghost-orbit-filter-nothing");
        _nothing.Margin = new Thickness(8, 4);
        var column = GhostOrbitLook.Down();
        column.HorizontalExpand = true;
        column.AddChild(_entries);
        column.AddChild(_nothing);
        var scroll = new ScrollContainer { HScrollEnabled = false, ReturnMeasure = true, MaxHeight = TallestList, HorizontalExpand = true, Children = { column } };
        _popup = new Popup { Children = { new PanelContainer { PanelOverride = look.Glass, Children = { scroll } } } };
        _popup.OnPopupHide += OnShut;

        OnButtonDown += _ => _mayOpen = _timing.RealTime - _shutAt > SameClick;
        OnPressed += _ =>
        {
            if (_mayOpen)
                Open();
        };
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _popup.Close();
    }

    /// <summary>Says what is picked by its names, or by their number when those don't fit.</summary>
    public void Say(List<string> picks)
    {
        _caption.Text = picks.Count == 0 ? _title : string.Join(", ", picks);
        _caption.Instead = picks.Count > 1 ? Loc.GetString("wg-ghost-orbit-filter-picked", ("count", picks.Count)) : null;
        _caption.FontColorOverride = picks.Count == 0 ? _look.Skin.Text : _look.Skin.Accent;
    }

    /// <summary>Shows the entries in place, so that a list under the pointer keeps its rows.</summary>
    public void Show(List<GhostOrbitOption> options)
    {
        var keys = options.Select(option => option.Key).ToHashSet();
        foreach (var gone in _rows.Keys.Where(key => !keys.Contains(key)).ToList())
        {
            _entries.RemoveChild(_rows[gone]);
            _rows.Remove(gone);
        }

        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            if (!_rows.TryGetValue(option.Key, out var row))
            {
                row = new Entry(_look);
                row.OnPressed += _ => Ticked?.Invoke(option.Key);
                _rows[option.Key] = row;
                _entries.AddChild(row);
            }

            GhostOrbitLook.MoveTo(row, i);
            row.Update(option);
        }

        _nothing.Visible = options.Count == 0;
    }

    /// <summary>Opens the list under the button.</summary>
    public void Open()
    {
        if (IsOpen || Root == null)
            return;

        Opening?.Invoke();
        var under = new Vector2(GlobalPosition.X, GlobalPosition.Y + Height + 1f);
        Root.ModalRoot.AddChild(_popup);
        _popup.Open(UIBox2.FromDimensions(under, new Vector2(MathF.Max(Width, NarrowestList * _look.TextScale), 1f)));
    }

    /// <summary>The width that the button takes with nothing picked.</summary>
    public float MeasureTitle()
    {
        var said = _caption.Text;
        _caption.Natural = true;
        _caption.Text = _title;
        _caption.InvalidateMeasure();
        Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var width = DesiredSize.X;
        _caption.Natural = false;
        _caption.Text = said;
        _caption.InvalidateMeasure();
        return width;
    }

    private void OnShut()
    {
        _shutAt = _timing.RealTime;
        _popup.Orphan();
    }

    /// <summary>One entry: a tick box, a faction's letters and colour, a name, and how many rows it would leave.</summary>
    private sealed class Entry : GhostOrbitRowButton
    {
        /// <summary>How much is left of a faction's letters and colour with nobody of it there. They can still be read.</summary>
        private const float DimmedTag = 0.65f;

        private readonly GhostOrbitLook _look;
        private readonly Label _tick;
        private readonly GhostOrbitTag _tag;
        private readonly GhostOrbitText _name;
        private readonly Label _count;
        private bool? _ticked;

        public GhostOrbitOption Option { get; private set; }

        public Entry(GhostOrbitLook look) : base(look)
        {
            _look = look;
            var line = GhostOrbitLook.Across();
            AddChild(line);
            _tick = new Label();
            _tag = new GhostOrbitTag(look);
            _name = look.Fitted(look.Skin.Text);
            _count = look.Text(look.Skin.TextMuted, look.Mono);
            line.AddChild(_tick);
            line.AddChild(_tag);
            line.AddChild(_name);
            line.AddChild(_count);
        }

        public void Update(GhostOrbitOption option)
        {
            Option = option;
            _tag.Set(option.Key != option.Name && option.Color != null ? option.Key : null, option.Color);
            _name.Text = option.Name;
            ToolTip = option.Name;
            GhostOrbitLook.Set(_count, option.Count.ToString());
            _name.FontColorOverride = option.Dimmed ? _look.Skin.TextMuted : _look.Skin.Text;
            _tag.Modulate = option.Dimmed ? Color.White.WithAlpha(DimmedTag) : Color.White;
            if (_ticked == option.Picked)
                return;

            _ticked = option.Picked;
            WGFontAwesome.SetIcon(_tick, option.Picked ? "square-check" : "square", _look.Scaled(12), option.Picked ? WGFontAwesomeStyle.Solid : WGFontAwesomeStyle.Regular);
            _tick.FontColorOverride = option.Picked ? _look.Skin.NewEra : _look.Skin.TextMuted;
        }
    }
}
