using System.Numerics;
using Content.Client._WG.CombatConsole;
using Content.Shared._WG.Cockpit;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using static Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Cockpit;

/// <summary>
/// The cockpit's crew page: who the ship's crew monitor has coordinates for, with a key that puts a waypoint on each. Its
/// selector only shows on a ship with a working crew monitor.
/// </summary>
public sealed partial class WGCockpitCrewPage : BoxContainer, IWGCockpitOptionalPage
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How often the page asks the server to keep its list coming.</summary>
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(3);

    private readonly Label _empty;
    private readonly BoxContainer _list;
    private readonly List<Line> _lines = new();
    private TimeSpan _nextWatch;

    /// <summary>The page is on show and wants its list.</summary>
    public event Action? Watching;

    /// <summary>The pilot wants a waypoint on someone.</summary>
    public event Action<string, Vector2>? WaypointRequested;

    public bool Available { get; private set; }

    public WGCockpitCrewPage()
    {
        IoCManager.InjectDependencies(this);
        Name = "CockpitCrewPage";
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = VerticalExpand = true;
        SeparationOverride = 6;

        _empty = Label("wg-cockpit-crew-empty", Muted);
        _empty.ClipText = true;
        _list = Column();
        _list.HorizontalExpand = true;
        AddChild(Label("wg-cockpit-crew-title", Accent));
        AddChild(_empty);
        AddChild(Scroll(_list));
    }

    public void UpdateState(WGCockpitCrewMessage state)
    {
        Available = state.Available;
        if (state.Crew is not { } crew)
        {
            // Only the news that the monitor is gone clears the list; otherwise it is still on its way.
            if (!state.Available)
                Show(new List<WGCockpitCrewEntry>());
            return;
        }

        Show(crew);
    }

    /// <summary>Fills the rows in place, so the list keeps its scroll and a key being pressed isn't taken away.</summary>
    private void Show(List<WGCockpitCrewEntry> crew)
    {
        _empty.Visible = crew.Count == 0;
        while (_lines.Count < crew.Count)
        {
            var line = new Line((name, position) => WaypointRequested?.Invoke(name, position));
            _lines.Add(line);
            _list.AddChild(line.Root);
            Apply(line.Root);
        }

        for (var i = 0; i < _lines.Count; i++)
        {
            _lines[i].Root.Visible = i < crew.Count;
            if (i < crew.Count)
                _lines[i].Show(crew[i]);
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!VisibleInTree || _timing.RealTime < _nextWatch)
            return;

        _nextWatch = _timing.RealTime + WatchInterval;
        Watching?.Invoke();
    }

    /// <summary>One person: their name and job, how they are and where, and the waypoint key.</summary>
    private sealed class Line
    {
        public readonly BoxContainer Root;
        private readonly Label _name;
        private readonly Label _state;
        private readonly Label _place;
        private readonly Button _mark;
        private WGCockpitCrewEntry _entry;

        public Line(Action<string, Vector2> mark)
        {
            _name = new Label { ClipText = true, HorizontalExpand = true, FontColorOverride = Cream };
            _state = new Label();
            _place = new Label { ClipText = true, HorizontalExpand = true, FontColorOverride = Muted };
            _mark = new Button { Text = Loc.GetString("wg-cockpit-crew-mark"), VerticalAlignment = VAlignment.Center };
            _mark.AddStyleClass("WgCompact");
            _mark.OnPressed += _ =>
            {
                if (_entry.Position is { } position)
                    mark(_entry.Name, position);
            };
            var text = Column(Row(_name, _state), _place);
            text.HorizontalExpand = true;
            text.SeparationOverride = 0;
            Root = Row(text, _mark);
        }

        public void Show(WGCockpitCrewEntry entry)
        {
            _entry = entry;
            _name.Text = Loc.GetString("wg-cockpit-crew-name", ("name", entry.Name), ("job", entry.Job));
            _state.Text = !entry.Alive ? Loc.GetString("wg-cockpit-crew-dead")
                : entry.Damage is { } damage ? Loc.GetString("wg-cockpit-crew-hurt", ("percent", (int) MathF.Round(damage * 100f)))
                : Loc.GetString("wg-cockpit-crew-alive");
            _state.FontColorOverride = !entry.Alive ? Red : entry.Damage >= 0.5f ? Skin.Caution : Green;
            _place.Text = entry.Position is { } position
                ? Loc.GetString("wg-cockpit-crew-place", ("location", entry.Location), ("x", (int) position.X), ("y", (int) position.Y), ("metres", entry.Metres))
                : Loc.GetString("wg-cockpit-crew-elsewhere", ("location", entry.Location));
            _mark.Disabled = entry.Position == null;
            _mark.ToolTip = Loc.GetString(entry.Position == null ? "wg-cockpit-crew-mark-elsewhere" : "wg-cockpit-crew-mark-tooltip");
        }
    }
}
