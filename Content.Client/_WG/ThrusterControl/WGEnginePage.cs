using System.Linq;
using System.Numerics;
using Content.Client._WG.CombatConsole;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.ThrusterControl;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using static Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.ThrusterControl;

/// <summary>
/// The helm's Engines page, in the console window and on the cockpit's MFD: the ship's engines by the way they push it,
/// with switches for one engine, a bank or the whole ship. A bank builds its rows only once it is opened.
/// </summary>
public sealed partial class WGEnginePage : BoxContainer
{
    /// <summary>Ships with more engines than this open the page with every bank folded.</summary>
    public const int FoldAbove = 24;

    /// <summary>The narrowest an engine's row gets before the rows share a line with fewer others.</summary>
    private const float RowWidth = 340f;
    private const int MaxColumns = 3;

    private static readonly WGEngineBank[] BankOrder =
    {
        WGEngineBank.Forward, WGEngineBank.Astern, WGEngineBank.Port, WGEngineBank.Starboard, WGEngineBank.Turn,
    };

    private readonly List<BankView> _banks = new();
    private readonly Label _summary;
    private readonly Label _none;
    private readonly Button _allOn;
    private readonly Button _allOff;
    private WGEngineEntry[] _engines = Array.Empty<WGEngineEntry>();
    private WolfgateSkin? _skin;
    private bool _folded;
    private bool _dirty = true;

    /// <summary>The pilot pressed a switch: for one engine, a bank, or every engine when neither is given.</summary>
    public event Action<bool, WGEngineBank?, NetEntity?>? SwitchRequested;

    public WGEnginePage()
    {
        Name = "EnginePage";
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        HorizontalExpand = VerticalExpand = true;

        _summary = Label("wg-engines-none", Muted);
        _summary.ClipText = true;
        _summary.HorizontalExpand = true;
        _summary.Align = Robust.Client.UserInterface.Controls.Label.AlignMode.Right;
        _none = Label("wg-engines-none", Muted);
        _none.ClipText = true;
        _allOn = Key("wg-engines-all-on", () => SwitchRequested?.Invoke(true, null, null));
        _allOff = Key("wg-engines-all-off", () => SwitchRequested?.Invoke(false, null, null));
        _allOn.HorizontalExpand = _allOff.HorizontalExpand = true;

        var list = Column();
        list.HorizontalExpand = true;
        foreach (var bank in BankOrder)
        {
            var view = new BankView(bank, (on, only, engine) => SwitchRequested?.Invoke(on, only, engine));
            _banks.Add(view);
            list.AddChild(view.Panel);
        }

        AddChild(Row(Label("wg-engines-title", Accent), _summary));
        AddChild(Row(_allOn, _allOff));
        AddChild(_none);
        AddChild(Scroll(list));
        Refresh();
    }

    /// <summary>Shows the server's latest list of engines.</summary>
    public void UpdateState(WGEngineEntry[] engines)
    {
        if (_engines.Length == 0 && engines.Length > 0 && !_folded)
        {
            _folded = true;
            foreach (var bank in _banks)
                bank.SetOpen(engines.Length <= FoldAbove);
        }

        _engines = engines;
        _dirty = true;
        if (Visible)
            Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_dirty || _skin != Skin)
            Refresh();

        var columns = Math.Clamp((int) (Width / RowWidth), 1, MaxColumns);
        foreach (var bank in _banks)
            bank.SetColumns(columns);
    }

    private void Refresh()
    {
        _dirty = false;
        _skin = Skin;
        var any = _engines.Length > 0;
        _none.Visible = !any;
        _summary.Visible = any;
        _summary.Text = Loc.GetString("wg-engines-summary",
            ("running", _engines.Count(engine => engine.State == WGEngineState.Running)),
            ("total", _engines.Length),
            ("power", Kilowatts(_engines.Sum(engine => engine.Power))));
        _allOn.Disabled = _engines.All(engine => engine.State != WGEngineState.Off);
        _allOff.Disabled = _engines.All(engine => engine.State == WGEngineState.Off);
        foreach (var bank in _banks)
            bank.Show(_engines);
    }

    /// <summary>A small key that is styled at once, so rows built after the console was themed match it.</summary>
    private static Button Key(string text, Action pressed)
    {
        var button = new Button { Text = Loc.GetString(text) };
        button.AddStyleClass("WgCompact");
        Switch(button);
        button.OnPressed += _ => pressed();
        return button;
    }

    private static string Kilowatts(float watts) => (watts / 1000f).ToString("N1");

    private static Color Tint(WGEngineState state) => state switch
    {
        WGEngineState.Running => Green,
        WGEngineState.Off => Muted,
        _ => Red,
    };

    private static string StateText(WGEngineState state) => Loc.GetString(state switch
    {
        WGEngineState.Running => "wg-engines-state-running",
        WGEngineState.Off => "wg-engines-state-off",
        WGEngineState.NoPower => "wg-engines-state-no-power",
        WGEngineState.Overloaded => "wg-engines-state-overloaded",
        WGEngineState.Blocked => "wg-engines-state-blocked",
        _ => "wg-engines-state-stopped",
    });

    /// <summary>Engines that move the ship one way: a line of totals with their keys, over a list that folds.</summary>
    private sealed class BankView
    {
        public readonly WGInstrumentPanel Panel;
        private readonly WGEngineBank _bank;
        private readonly string _name;
        private readonly Action<bool, WGEngineBank?, NetEntity?> _switch;
        private readonly Button _fold;
        private readonly Button _on;
        private readonly Button _off;
        private readonly Label _reading;
        private readonly Label _faults;
        private readonly GridContainer _list;
        private readonly List<EngineRow> _rows = new();
        private WGEngineEntry[] _engines = Array.Empty<WGEngineEntry>();
        private bool _open = true;

        public BankView(WGEngineBank bank, Action<bool, WGEngineBank?, NetEntity?> request)
        {
            _bank = bank;
            _switch = request;
            _name = Loc.GetString($"wg-engines-bank-{bank.ToString().ToLowerInvariant()}");
            _fold = Key("wg-engines-title", () => SetOpen(!_open));
            _fold.Name = $"EngineBank{bank}";
            _fold.HorizontalExpand = true;
            _fold.ToolTip = Loc.GetString("wg-engines-bank-help");
            _on = Key("wg-engines-bank-on", () => _switch(true, _bank, null));
            _off = Key("wg-engines-bank-off", () => _switch(false, _bank, null));
            _on.MinWidth = _off.MinWidth = 52;
            _reading = Label("wg-engines-none", Muted);
            _reading.ClipText = true;
            _reading.HorizontalExpand = true;
            _faults = Label("wg-engines-none", Red);
            _faults.ClipText = true;
            _list = new GridContainer { Columns = 1, HorizontalExpand = true };

            var head = Row(_fold, _on, _off);
            head.SeparationOverride = 2;
            var body = Column(head, _reading, _faults, _list);
            body.SeparationOverride = 0;
            body.HorizontalExpand = true;
            Panel = new WGInstrumentPanel(8) { HorizontalExpand = true };
            Panel.AddChild(body);
        }

        public void SetOpen(bool open)
        {
            _open = open;
            ShowRows();
        }

        public void SetColumns(int columns)
        {
            if (_list.Columns != columns)
                _list.Columns = columns;
        }

        /// <summary>Shows this bank's share of the ship's engines, or nothing when it has none.</summary>
        public void Show(WGEngineEntry[] engines)
        {
            _engines = engines.Where(engine => engine.Bank == _bank).ToArray();
            Panel.Visible = _engines.Length > 0;
            if (!Panel.Visible)
                return;

            var off = _engines.Count(engine => engine.State == WGEngineState.Off);
            var running = _engines.Where(engine => engine.State == WGEngineState.Running).ToArray();
            var unpowered = _engines.Count(engine => engine.State == WGEngineState.NoPower);
            var stopped = _engines.Length - off - running.Length - unpowered;
            _reading.Text = Loc.GetString("wg-engines-bank-reading",
                ("running", running.Length),
                ("total", _engines.Length),
                ("power", Kilowatts(_engines.Sum(engine => engine.Power))),
                ("thrust", running.Sum(engine => engine.Thrust).ToString("N0")));
            _reading.FontColorOverride = Cream;

            var faults = new List<string>();
            if (unpowered > 0)
                faults.Add(Loc.GetString("wg-engines-count-no-power", ("count", unpowered)));
            if (stopped > 0)
                faults.Add(Loc.GetString("wg-engines-count-stopped", ("count", stopped)));
            if (off > 0)
                faults.Add(Loc.GetString("wg-engines-count-off", ("count", off)));
            _faults.Visible = faults.Count > 0;
            _faults.Text = string.Join(", ", faults);
            _faults.FontColorOverride = unpowered + stopped > 0 ? Red : Muted;
            _on.Disabled = off == 0;
            _off.Disabled = off == _engines.Length;
            ShowRows();
        }

        /// <summary>Fills the rows of an open bank, reusing those it has and adding only what is missing.</summary>
        private void ShowRows()
        {
            _fold.Text = Loc.GetString(_open ? "wg-engines-bank-shown" : "wg-engines-bank-folded", ("name", _name));
            _list.Visible = _open;
            if (!_open)
                return;

            while (_rows.Count < _engines.Length)
            {
                var row = new EngineRow((on, engine) => _switch(on, null, engine));
                _rows.Add(row);
                _list.AddChild(row.Root);
            }

            for (var i = 0; i < _rows.Count; i++)
            {
                _rows[i].Root.Visible = i < _engines.Length;
                if (i < _engines.Length)
                    _rows[i].Show(_engines[i]);
            }
        }
    }

    /// <summary>One engine: a lamp, its name and state, what it draws and gives, and its switch.</summary>
    private sealed class EngineRow
    {
        public readonly BoxContainer Root;
        private readonly StyleBoxFlat _lamp = new();
        private readonly Label _name;
        private readonly Label _state;
        private readonly Label _detail;
        private readonly Button _key;
        private WGEngineEntry _engine;

        public EngineRow(Action<bool, NetEntity> request)
        {
            _name = Label("wg-engines-none");
            _name.ClipText = true;
            _name.HorizontalExpand = true;
            _state = Label("wg-engines-none");
            _detail = Label("wg-engines-none", Muted);
            _detail.ClipText = true;
            _detail.HorizontalExpand = true;
            _name.Margin = _state.Margin = _detail.Margin = new Thickness(2, 0);
            _key = Key("wg-engines-turn-off", () => request(_engine.State == WGEngineState.Off, _engine.Engine));
            _key.MinWidth = 72;
            _key.VerticalAlignment = VAlignment.Center;

            var text = Column(Row(_name, _state), _detail);
            text.SeparationOverride = 0;
            text.HorizontalExpand = true;
            Root = Row(new PanelContainer
            {
                PanelOverride = _lamp,
                SetSize = new Vector2(8, 8),
                VerticalAlignment = VAlignment.Center,
            }, text, _key);
            Root.Margin = new Thickness(2, 3);
            Root.MouseFilter = MouseFilterMode.Pass;
        }

        public void Show(WGEngineEntry engine)
        {
            _engine = engine;
            var tint = Tint(engine.State);
            _lamp.BackgroundColor = tint;
            _name.Text = engine.Name;
            _name.FontColorOverride = engine.State == WGEngineState.Off ? Muted : Cream;
            _state.Text = StateText(engine.State);
            _state.FontColorOverride = tint;
            _detail.Text = Loc.GetString("wg-engines-detail",
                ("power", Kilowatts(engine.Power)),
                ("thrust", engine.Thrust.ToString("N0")),
                ("place", Place(engine.Offset)));
            _detail.FontColorOverride = Muted;
            _key.Text = Loc.GetString(engine.State == WGEngineState.Off ? "wg-engines-turn-on" : "wg-engines-turn-off");
            Root.ToolTip = Loc.GetString("wg-engines-row-help", ("name", engine.Name), ("detail", _detail.Text));
        }

        /// <summary>Where an engine is from the console, in tiles.</summary>
        private static string Place(Vector2i offset)
        {
            var parts = new List<string>();
            if (offset.Y != 0)
                parts.Add(Loc.GetString(offset.Y > 0 ? "wg-engines-place-forward" : "wg-engines-place-aft", ("tiles", Math.Abs(offset.Y))));
            if (offset.X != 0)
                parts.Add(Loc.GetString(offset.X > 0 ? "wg-engines-place-starboard" : "wg-engines-place-port", ("tiles", Math.Abs(offset.X))));
            return parts.Count == 0 ? Loc.GetString("wg-engines-place-helm") : string.Join(" ", parts);
        }
    }
}
