using Content.Client._WG.PowderToy.Engine;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.PowderToy;

/// <summary>What there is to paint with: the sections, the tiles, search, the brush panel and the line that explains.</summary>
public sealed partial class PowderToyWindow
{
    private const float ZeroCelsius = 273.15f;
    private const float InfoSeconds = 0.1f;

    private static readonly Dictionary<PowderMenu, string> SectionIcons = new()
    {
        { PowderMenu.Wall, "trowel-bricks" },
        { PowderMenu.Elec, "microchip" },
        { PowderMenu.Powered, "plug" },
        { PowderMenu.Sensor, "satellite-dish" },
        { PowderMenu.Force, "magnet" },
        { PowderMenu.Explosive, "bomb" },
        { PowderMenu.Gas, "cloud" },
        { PowderMenu.Liquid, "droplet" },
        { PowderMenu.Powders, "mound" },
        { PowderMenu.Solids, "cube" },
        { PowderMenu.Nuclear, "radiation" },
        { PowderMenu.Special, "star" },
        { PowderMenu.Life, "table-cells" },
        { PowderMenu.Tool, "screwdriver-wrench" },
    };

    private readonly Dictionary<PowderMenu, PowderToyButton> _sections = new();
    private readonly WrapContainer _palette = new() { SeparationOverride = 6, CrossSeparationOverride = 6, Margin = new Thickness(3) };
    private readonly List<PowderToyTile> _tiles = new();
    private PowderMenu _section = PowderMenu.Powders;
    private PowderToyItem? _looked;
    private int? _found;
    private float _untilInfo;

    private Control _brushPanel = default!;
    private PowderToyTile _leftChip = default!;
    private PowderToyTile _rightChip = default!;
    private Label _sizeText = default!;
    private Slider _size = default!;
    private PanelContainer _infoSwatch = default!;
    private Label _infoName = default!;
    private Label _infoTemperature = default!;
    private Label _infoText = default!;
    private LineEdit _search = default!;
    private PowderToyButton _clearSearch = default!;

    private Control BuildSections()
    {
        var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        var group = new ButtonGroup();
        foreach (var section in Enum.GetValues<PowderMenu>())
        {
            var name = Loc.GetString($"wg-powder-toy-section-{section.ToString().ToLowerInvariant()}");
            var button = new PowderToyButton(SectionIcons[section], name)
            {
                ToggleMode = true,
                Group = group,
                SetHeight = 25,
                ToolTip = name,
            };
            // The style sheet's margins leave too little height for the words.
            button.Row.Margin = new Thickness(0, -3);
            button.OnPressed += _ =>
            {
                _search.Text = string.Empty;
                ShowSection(section);
            };
            _sections[section] = button;
            list.AddChild(button);
        }

        return list;
    }

    private Control BuildBrush()
    {
        _leftChip = new PowderToyTile(_style, _catalog.Find(Screen.Brush), true) { OnLeft = true, HorizontalExpand = true, MuteSounds = true };
        _rightChip = new PowderToyTile(_style, _catalog.Eraser, true)
        {
            OnRight = true,
            HorizontalExpand = true,
            ToolTip = Loc.GetString("wg-powder-toy-brush-right-tip"),
        };
        _rightChip.OnPressed += _ => SetRight(null);

        _sizeText = _style.Number();
        _size = new Slider { MinValue = 0, MaxValue = PowderToyScreen.MaxRadius, Rounded = true, Value = Screen.Radius, MinHeight = 22 };
        _size.OnValueChanged += range => Screen.Radius = (int) range.Value;
        Screen.RadiusChanged += radius =>
        {
            _size.SetValueWithoutEvent(radius);
            ShowSize();
        };
        ShowSize();

        _brushPanel = new PanelContainer
        {
            PanelOverride = _style.Panel(_style.Skin.Ink, _style.Skin.EdgeSoft, 10),
            VerticalExpand = true,
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    SeparationOverride = 8,
                    Children =
                    {
                        new Label { Text = Loc.GetString("wg-powder-toy-brush"), StyleClasses = { StyleBase.StyleClassLabelHeading } },
                        Side("left", _leftChip),
                        Side("right", _rightChip),
                        Pair(Loc.GetString("wg-powder-toy-brush-size"), _sizeText),
                        _size,
                    },
                },
            },
        };
        return _brushPanel;

        Control Side(string key, Control chip)
        {
            var name = _style.Muted(Loc.GetString($"wg-powder-toy-brush-{key}"));
            name.MinWidth = 42;
            var row = Row(10);
            row.AddChild(name);
            row.AddChild(chip);
            return row;
        }
    }

    private void ShowSize()
    {
        _sizeText.Text = Loc.GetString("wg-powder-toy-brush-pixels", ("size", Screen.Radius * 2 + 1));
    }

    private Control BuildInfo()
    {
        _infoSwatch = new PanelContainer { SetSize = new(12, 12), VerticalAlignment = VAlignment.Center };
        _infoName = new Label { FontOverride = _style.Mono };
        _infoTemperature = new Label { FontOverride = _style.MonoSmall, MinWidth = 84, Align = Label.AlignMode.Right };
        _infoText = _style.Muted(string.Empty);
        _infoText.ClipText = true;
        _infoText.HorizontalExpand = true;

        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-powder-toy-search") };
        _search.OnTextChanged += _ => ShowTiles();
        _clearSearch = new PowderToyButton("xmark", string.Empty) { Visible = false, ToolTip = Loc.GetString("wg-powder-toy-search-clear") };
        _clearSearch.Caption.Visible = false;
        _clearSearch.OnPressed += _ =>
        {
            _search.Text = string.Empty;
            ShowTiles();
        };

        var icon = FontAwesome.WGFontAwesome.Label("magnifying-glass", 10);
        icon.FontColorOverride = _style.Skin.TextMuted;
        var row = Row(8);
        row.SetHeight = 28;
        foreach (var part in new Control[] { _infoSwatch, _infoName, _infoTemperature, _infoText, icon, _search, _clearSearch })
        {
            row.AddChild(part);
        }

        return row;
    }

    private Control BuildPalette()
    {
        return new ScrollContainer { HScrollEnabled = false, SetHeight = 100, Children = { _palette } };
    }

    private void ShowSection(PowderMenu section)
    {
        _section = section;
        ShowTiles();
    }

    /// <summary>Fills the palette with what the search found, or else with the chosen section.</summary>
    private void ShowTiles()
    {
        var text = _search.Text.Trim();
        var searching = text.Length > 0;
        var items = searching ? _catalog.Search(text) : _catalog.Items.FindAll(item => item.Section == _section);
        _found = searching ? items.Count : null;
        _clearSearch.Visible = searching;
        foreach (var (section, button) in _sections)
        {
            button.Pressed = !searching && section == _section;
            button.Icon.FontColorOverride = button.Pressed ? _style.Skin.Accent : _style.Skin.TextMuted;
        }

        _looked = null;
        _tiles.Clear();
        _palette.RemoveAllChildren();
        foreach (var item in items)
        {
            var tile = new PowderToyTile(_style, item);
            tile.OnPressed += args => Choose(item, args.Event.Function);
            tile.Hovered += on =>
            {
                if (on)
                    _looked = item;
                else if (_looked == item)
                    _looked = null;

                _untilInfo = 0;
            };
            _tiles.Add(tile);
            _palette.AddChild(tile);
        }

        MarkTiles();
    }

    private void Choose(PowderToyItem item, BoundKeyFunction button)
    {
        if (button == EngineKeyFunctions.UIClick)
        {
            Screen.Brush = item.Brush;
            _leftChip.Set(item, true);
            MarkTiles();
        }
        else if (button == EngineKeyFunctions.UIRightClick)
        {
            // The same tile again goes back to erasing.
            SetRight(Screen.RightBrush == item.Brush ? null : item);
        }
    }

    private void SetRight(PowderToyItem? item)
    {
        Screen.RightBrush = item?.Brush;
        _rightChip.Set(item ?? _catalog.Eraser, true);
        MarkTiles();
    }

    private void MarkTiles()
    {
        foreach (var tile in _tiles)
        {
            tile.OnLeft = tile.Item.Brush == Screen.Brush;
            tile.OnRight = tile.Item.Brush == Screen.RightBrush;
        }
    }

    /// <summary>Explains what the mouse is over: a particle, or a tile, or else what is chosen.</summary>
    private void UpdateInfo(float deltaSeconds)
    {
        _untilInfo -= deltaSeconds;
        if (_untilInfo > 0)
            return;

        _untilInfo = InfoSeconds;
        if (!Screen.HasFailed && Screen.Session?.Reading is { } reading)
        {
            var thing = _catalog.Describe(reading);
            var temperature = reading.Type == Pt.NONE
                ? string.Empty
                : Loc.GetString("wg-powder-toy-temperature", ("degrees", (reading.Temperature - ZeroCelsius).ToString("N0")));
            ShowInfo(thing?.Name ?? Loc.GetString("wg-powder-toy-empty"), thing?.Colour ?? Color.Black, temperature,
                Loc.GetString("wg-powder-toy-pressure", ("pressure", reading.Pressure.ToString("0.00"))));
            return;
        }

        if (_looked == null && _found is { } found)
        {
            ShowInfo(string.Empty, null, string.Empty, found > 0
                ? Loc.GetString("wg-powder-toy-found", ("count", found))
                : Loc.GetString("wg-powder-toy-found-none", ("text", _search.Text.Trim())));
            return;
        }

        var item = _looked ?? _leftChip.Item;
        ShowInfo(item.Name, item.Section == PowderMenu.Tool ? null : item.Colour, string.Empty, item.Description);
    }

    private void ShowInfo(string name, Color? colour, string temperature, string text)
    {
        _infoSwatch.Visible = colour != null;
        if (colour is { } fill)
            _infoSwatch.PanelOverride = _style.Panel(fill, Color.White.WithAlpha(0.3f), 0);

        _infoName.Visible = name.Length > 0;
        _infoName.Text = name;
        _infoTemperature.Visible = temperature.Length > 0;
        _infoTemperature.Text = temperature;
        _infoText.Text = text;
    }
}
