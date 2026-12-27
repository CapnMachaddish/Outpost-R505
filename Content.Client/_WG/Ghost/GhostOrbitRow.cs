using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.ShipAdmin;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>
/// One line of the ghost menu: an edge in the colour of whose or what it is, icon, name, what is worth knowing at a glance,
/// a faction's letters, how many are watching and a health bar. Under the name come an admin's username or what an event is
/// about, and on a line of its own a ship the person owns and isn't aboard. The picked row unfolds into a
/// <see cref="GhostOrbitCard"/>. Updates change it in place, and only the arrow changes from frame to frame.
/// </summary>
public sealed class GhostOrbitRow : PanelContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly GhostOrbitRowButton _button;
    private readonly TextureRect _icon;
    private readonly Label _glyph;
    private readonly GhostOrbitText _name;
    private readonly Label _owner;
    private readonly Label _antagonist;
    private readonly Label _hurt;
    private readonly Label _urgency;
    private readonly GhostOrbitText _detail;
    private readonly Label _tag;
    private readonly GhostOrbitText _username;
    private readonly GhostOrbitText _about;
    private readonly BoxContainer _present;
    private readonly Label _people;
    private readonly BoxContainer _watched;
    private readonly Label _watchers;
    private readonly ProgressBar _health;
    private readonly GhostOrbitLayerKeys _layers;
    private readonly WGShipAdminCompass _compass;
    private readonly GhostOrbitTopLine _top;
    private readonly BoxContainer _parts;
    private GhostOrbitShipLine? _ship;
    private GhostOrbitReveal? _reveal;
    private GhostOrbitCard? _card;
    private string _glyphName = string.Empty;
    private string _urgencyName = string.Empty;

    /// <summary>Raised when the row is clicked.</summary>
    public event Action<GhostOrbitRow>? Pressed;

    public GhostOrbitTarget Target { get; private set; }

    /// <summary>What is unfolded from the row, or null while it is shut.</summary>
    public GhostOrbitCard? Card => _reveal is { Open: true } ? _card : null;

    /// <summary>The buttons to a planet's layers, or null when the row has none.</summary>
    public GhostOrbitLayerKeys? Layers => _layers.Visible ? _layers : null;

    /// <summary>The line of a ship the person owns and isn't aboard, or null for none.</summary>
    public GhostOrbitShipLine? Ship => _ship is { Visible: true } ? _ship : null;

    public ContainerButton Button => _button;

    public GhostOrbitRow(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        var skin = look.Skin;
        _parts = GhostOrbitLook.Down();
        AddChild(_parts);

        _button = new GhostOrbitRowButton(look);
        _button.OnPressed += _ => Pressed?.Invoke(this);
        _button.OnKeyBindDown += args => _orbit.OnEntryKey(Target.Entity, args);
        _button.OnMouseEntered += _ => _orbit.PointAt(Target.Entity);
        _button.OnMouseExited += _ => _orbit.StopPointingAt(Target.Entity);
        _parts.AddChild(_button);

        var line = GhostOrbitLook.Across();
        _button.AddChild(line);

        var picture = new Control { SetSize = new Vector2(look.IconSize, look.IconSize), VerticalAlignment = VAlignment.Center };
        _icon = new TextureRect { Stretch = TextureRect.StretchMode.KeepAspectCentered, SetSize = new Vector2(look.IconSize, look.IconSize) };
        _glyph = new Label { HorizontalAlignment = HAlignment.Center };
        picture.AddChild(_icon);
        picture.AddChild(_glyph);
        line.AddChild(picture);

        // Under the first line there is room from the icon to the edge.
        var lines = GhostOrbitLook.Down();
        lines.HorizontalExpand = true;
        lines.VerticalAlignment = VAlignment.Center;
        line.AddChild(lines);
        var names = new GhostOrbitNameLine();
        _name = look.Fitted(skin.Text);
        _name.Natural = true;
        _owner = WGFontAwesome.Label("star", look.Scaled(10));
        _owner.FontColorOverride = skin.Accent;
        _antagonist = look.Text(skin.Staff, look.Mono);
        _antagonist.Text = Loc.GetString("wg-ghost-orbit-mark-antagonist");
        _hurt = look.Text(skin.Danger, look.Mono);
        _hurt.Text = Loc.GetString("wg-ghost-orbit-mark-hurt");
        _urgency = new Label();
        names.AddChild(_name);
        names.AddChild(_owner);
        names.AddChild(_antagonist);
        names.AddChild(_hurt);
        names.AddChild(_urgency);

        _detail = look.Fitted(skin.TextMuted);
        _detail.HorizontalExpand = false;
        _detail.Natural = true;
        _detail.Right = true;
        _top = new GhostOrbitTopLine(names, _detail);
        lines.AddChild(_top);

        _username = look.Fitted(skin.Staff, look.Mono);
        lines.AddChild(_username);
        _about = look.Fitted(skin.TextMuted);
        lines.AddChild(_about);

        (_present, _people) = Counted("users", skin.TextMuted);
        _top.AddLeading(_present);
        (_watched, _watchers) = Counted("eye", skin.NewEra);
        _top.AddLeading(_watched);
        _tag = look.Text(skin.Text, look.Mono);
        _top.AddLeading(_tag);
        _health = look.HealthBar(34);
        _top.AddChild(_health);
        _layers = new GhostOrbitLayerKeys(look, orbit);
        _top.AddChild(_layers);
        _compass = new WGShipAdminCompass { Colour = skin.Accent };
        _top.AddChild(_compass);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        // The row went from under the pointer, or the menu closed.
        _orbit.StopPointingAt(Target.Entity);
    }

    /// <summary>Points the arrows at where their targets are now. Called every frame for rows on show.</summary>
    public void Aim(GhostOrbitView? view)
    {
        _orbit.Aim(_compass, Target, view);
        if (_ship is { Visible: true } ship)
            ship.Aim(view);
    }

    /// <summary>A small icon with a number beside it.</summary>
    private (BoxContainer Box, Label Number) Counted(string icon, Color color)
    {
        var box = GhostOrbitLook.Across(3);
        var picture = WGFontAwesome.Label(icon, _look.Scaled(10));
        picture.FontColorOverride = color;
        var number = _look.Text(color, _look.Mono);
        box.AddChild(picture);
        box.AddChild(number);
        return (box, number);
    }

    /// <summary>Shows a target as it is now.</summary>
    /// <param name="target">What the row is about; the same entity for the life of the row.</param>
    /// <param name="picked">Whether this is the row picked with a click or the arrow keys.</param>
    /// <param name="open">Whether the row is unfolded.</param>
    /// <param name="underHull">Whether the group is the ship or place the target is aboard, and says so already.</param>
    public void Update(GhostOrbitTarget target, bool picked, bool open, bool underHull)
    {
        Target = target;
        var skin = _look.Skin;
        var edge = _look.Edge(target);
        var icon = _look.Icon(target);
        _icon.Texture = icon;
        _icon.Visible = icon != null;
        _glyph.Visible = icon == null;
        var glyph = _look.Glyph(target);
        if (icon == null && glyph != _glyphName)
        {
            _glyphName = glyph;
            WGFontAwesome.SetIcon(_glyph, glyph, Math.Max(8, _look.IconSize * 6 / 10));
        }

        // Soft edges are for rows with no colour of their own; an icon has to show.
        _glyph.FontColorOverride = edge == skin.EdgeSoft ? skin.Accent : edge;

        var person = GhostOrbitModel.IsPerson(target);
        var over = _orbit.Model.IsOver(target);
        var alive = !over && (!person || GhostOrbitModel.IsAlive(target));
        _name.Text = target.Name;
        // Named points all start alike: "Reality anchor: ...".
        _name.KeepsEnd = target.Category == GhostOrbitCategory.Location;
        _name.FontColorOverride = alive ? skin.Text : skin.TextMuted;
        _owner.Visible = _orbit.Model.OwnedShip(target) != null;
        _antagonist.Visible = target.Antagonist;
        _hurt.Visible = person && alive && _orbit.JustHurt(target.Entity);
        ShowUrgency(target);

        _username.Visible = target.Username != null;
        _username.Text = target.Username ?? string.Empty;

        _about.Visible = target.Category == GhostOrbitCategory.Interest && !string.IsNullOrEmpty(target.Detail);
        _about.Text = _about.Visible ? target.Detail! : string.Empty;

        // How far a place is or how old an event matters as much as its name. A job or a ship's owner gives way to the name.
        var keep = !person && target.Category != GhostOrbitCategory.Ship;
        if (_top.KeepRemark != keep)
        {
            _top.KeepRemark = keep;
            _top.InvalidateArrange();
        }

        // The buttons say how many people are where, and take the room a distance would.
        var buttons = target.Planet != null && !_orbit.OpensToLines(target);
        _layers.Visible = buttons;
        if (buttons)
            _layers.Update(target);

        _detail.Text = buttons ? string.Empty : Detail(target);
        _detail.Visible = _detail.Text.Length > 0;
        var people = GhostOrbitModel.IsPlace(target) && !buttons ? _orbit.Model.PeopleAt(target) : 0;
        _present.Visible = people > 0;
        GhostOrbitLook.Set(_people, people.ToString());
        _detail.FontColorOverride = person ? _look.StatusColor(target) : skin.TextMuted;
        // The letters beside the edge's colour.
        _tag.Visible = target.FactionTag != null;
        GhostOrbitLook.Set(_tag, target.FactionTag ?? string.Empty);
        _watched.Visible = target.Followers > 0;
        GhostOrbitLook.Set(_watchers, target.Followers.ToString());
        _look.SetHealth(_health, person ? target.Damage : 1f - target.Condition);
        _button.ToolTip = Tip(target);
        _button.Edge = edge;
        _button.Inside = picked;
        PanelOverride = picked ? _look.RowBlock : null;
        ShowShip(target);

        if (open && _card == null)
        {
            _card = new GhostOrbitCard(_look, _orbit);
            _reveal = new GhostOrbitReveal(_card);
            _parts.AddChild(_reveal);
        }

        _reveal?.Set(open);
        if (open)
            _card?.Update(target, underHull);
    }

    /// <summary>The line of a ship the person owns, while they are somewhere else.</summary>
    private void ShowShip(GhostOrbitTarget target)
    {
        var ship = _orbit.Model.OwnedShip(target);
        var away = ship is { } owned && owned.Entity != target.Hull;
        if (away && _ship == null)
        {
            _ship = new GhostOrbitShipLine(_look, _orbit);
            _parts.AddChild(_ship);
            _ship.SetPositionInParent(1);
        }

        if (_ship == null)
            return;

        _ship.Visible = away;
        if (away && ship is { } shown)
            _ship.Update(shown);
    }

    /// <summary>The mark of an event that can't wait. Its icon says what kind it is, this how pressing.</summary>
    private void ShowUrgency(GhostOrbitTarget target)
    {
        var name = target.Category != GhostOrbitCategory.Interest ? string.Empty
            : target.Urgency == WGLiveEventUrgency.Urgent ? "triangle-exclamation"
            : target.Urgency == WGLiveEventUrgency.Notable ? "circle-exclamation"
            : string.Empty;
        _urgency.Visible = name.Length > 0;
        if (name.Length == 0)
            return;

        _urgency.FontColorOverride = target.Urgency == WGLiveEventUrgency.Urgent ? _look.Skin.Danger : _look.Skin.Caution;
        if (name == _urgencyName)
            return;

        _urgencyName = name;
        WGFontAwesome.SetIcon(_urgency, name, _look.Scaled(11));
    }

    /// <summary>What stands across from the name: a status that isn't plain alive, else the job; how far a place is; how old an event.</summary>
    private string Detail(GhostOrbitTarget target)
    {
        var parts = new List<string>(3);
        if (GhostOrbitModel.IsPerson(target) && target.Category is not (GhostOrbitCategory.Alive or GhostOrbitCategory.Xenonid))
            parts.Add(GhostOrbitModel.Status(target));
        else if (target.Category == GhostOrbitCategory.Ship && target.OwnerName != null)
            parts.Add(target.OwnerName);
        else if (!string.IsNullOrEmpty(target.Detail) && target.Category != GhostOrbitCategory.Interest)
            parts.Add(target.Detail);
        else if (target.AdminOnly)
            parts.Add(Loc.GetString("wg-ghost-orbit-tag-admin"));

        if (GhostOrbitModel.IsPlace(target) && _orbit.Model.DistanceTo(target) is { } metres)
            parts.Add(GhostOrbitLook.Distance(metres));
        if (_orbit.Model.IsOver(target))
            parts.Add(Loc.GetString("wg-ghost-orbit-over"));
        else if (target.StartedAt is { } started)
            parts.Add(GhostOrbitLook.Age(_orbit.Since(started)));

        return string.Join(" · ", parts);
    }

    /// <summary>The whole of what the row may have had to cut.</summary>
    private string Tip(GhostOrbitTarget target)
    {
        var lines = new List<string>
        {
            _orbit.Model.OwnedShip(target) is { } ship
                ? Loc.GetString("wg-ghost-orbit-owns-tooltip", ("name", target.Name), ("ship", ship.Name))
                : target.Name,
        };
        if (!string.IsNullOrEmpty(target.Detail))
            lines.Add(target.Detail);
        if (GhostOrbitModel.IsPerson(target))
            lines.Add(GhostOrbitModel.Status(target));
        if (!string.IsNullOrEmpty(target.Faction))
            lines.Add(target.Faction);
        if (target.Damage is { } damage)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-health", ("percent", (int) MathF.Round((1 - damage) * 100))));
        if (target.Planet is { } planet && !_orbit.OpensToLines(target))
        {
            lines.Add(Loc.GetString("wg-ghost-orbit-planet-tooltip", ("layer", GhostOrbitModel.LayerName(GhostOrbitModel.Busiest(planet)))));
            if (_orbit.Model.DistanceTo(target) is { } metres)
                lines.Add(GhostOrbitLook.Distance(metres));
        }

        if (target.Condition is { } whole)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-condition", ("percent", (int) MathF.Round(whole * 100))));
        if (GhostOrbitModel.IsPlace(target) && _orbit.Model.PeopleAt(target) is var people and > 0)
            lines.Add(Loc.GetString("wg-ghost-orbit-people", ("count", people)));
        if (target.Followers > 0)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-followers", ("count", target.Followers)));

        return string.Join("\n", lines);
    }
}

/// <summary>
/// The clickable line of a row in the list or the table, with a coloured edge. A picked one becomes a piece of new-era glass,
/// where all of its text can still be read.
/// </summary>
[Virtual]
public class GhostOrbitRowButton : ContainerButton
{
    private readonly GhostOrbitLook? _look;
    private bool _picked;
    private Color _edge;
    private bool _inside;

    /// <summary>The line is part of a picked entry, which draws the box round all of it.</summary>
    public bool Inside
    {
        get => _inside;
        set
        {
            if (_inside == value)
                return;

            _inside = value;
            DrawModeChanged();
        }
    }

    public bool Picked
    {
        get => _picked;
        set
        {
            if (_picked == value)
                return;

            _picked = value;
            DrawModeChanged();
        }
    }

    /// <summary>The colour down the row's left side while it isn't picked.</summary>
    public Color Edge
    {
        get => _edge;
        set
        {
            if (_edge == value)
                return;

            _edge = value;
            DrawModeChanged();
        }
    }

    public GhostOrbitRowButton(GhostOrbitLook look)
    {
        _look = look;
        _edge = look.Skin.EdgeSoft;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();

        // The base constructor calls this before there is a look.
        if (_look == null)
            return;

        StyleBoxOverride = _inside ? _look.RowInBlock
            : _picked ? _look.RowPicked
            : _look.RowBox(_edge, DrawMode is not (DrawModeEnum.Normal or DrawModeEnum.Disabled));
    }
}

/// <summary>An indented line under a person: their ship, which they aren't aboard, how whole it is, how far and where.</summary>
public sealed class GhostOrbitShipLine : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly GhostOrbitRowButton _button;
    private readonly GhostOrbitText _name;
    private readonly GhostOrbitText _distance;
    private readonly ProgressBar _condition;
    private readonly WGShipAdminCompass _compass;

    public GhostOrbitTarget Target { get; private set; }

    public GhostOrbitShipLine(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        Margin = new Thickness(look.IconSize + 6, 0, 0, 0);
        _button = new GhostOrbitRowButton(look) { HorizontalExpand = true, Inside = true };
        _button.OnPressed += _ => _orbit.Orbit(Target.Entity);
        _button.OnKeyBindDown += args => _orbit.OnEntryKey(Target.Entity, args);
        AddChild(_button);

        var line = GhostOrbitLook.Across();
        _button.AddChild(line);
        var glyph = WGFontAwesome.Label("shuttle-space", look.Scaled(11));
        glyph.FontColorOverride = look.Skin.TextMuted;
        line.AddChild(glyph);

        _name = look.Fitted(look.Skin.TextMuted);
        _name.Natural = true;
        var names = new GhostOrbitNameLine();
        names.AddChild(_name);
        _distance = look.Fitted(look.Skin.TextMuted);
        _distance.HorizontalExpand = false;
        _distance.Natural = true;
        _distance.Right = true;
        var top = new GhostOrbitTopLine(names, _distance);
        line.AddChild(top);
        _condition = look.HealthBar(34);
        top.AddChild(_condition);
        _compass = new WGShipAdminCompass { Colour = look.Skin.Accent };
        top.AddChild(_compass);
        _button.OnMouseEntered += _ => _name.FontColorOverride = look.Skin.Text;
        _button.OnMouseExited += _ => _name.FontColorOverride = look.Skin.TextMuted;
    }

    public void Update(GhostOrbitTarget ship)
    {
        Target = ship;
        _name.Text = ship.Name;
        _distance.Text = _orbit.Model.DistanceTo(ship) is { } metres ? GhostOrbitLook.Distance(metres) : string.Empty;
        _distance.Visible = _distance.Text.Length > 0;
        _look.SetHealth(_condition, 1f - ship.Condition);
        var tip = Loc.GetString("wg-ghost-orbit-ship-line-tooltip", ("ship", ship.Name));
        _button.ToolTip = ship.Condition is { } known
            ? tip + "\n" + Loc.GetString("wg-ghost-orbit-tooltip-condition", ("percent", (int) MathF.Round(known * 100)))
            : tip;
    }

    public void Aim(GhostOrbitView? view) => _orbit.Aim(_compass, Target, view);
}

/// <summary>A button for each layer of a planet, with how many people are there when anybody is.</summary>
public sealed class GhostOrbitLayerKeys : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly Dictionary<GhostPlanetLayer, Button> _keys = new();
    private NetEntity _planet;

    /// <summary>The buttons to the layers there are.</summary>
    public IEnumerable<(GhostPlanetLayer Layer, Button Key)> Keys => _keys.Where(pair => pair.Value.Visible).Select(pair => (pair.Key, pair.Value));

    public GhostOrbitLayerKeys(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        SeparationOverride = 3;
        Visible = false;
        VerticalAlignment = VAlignment.Center;
    }

    public void Update(GhostOrbitTarget target)
    {
        if (target.Planet is not { } planet)
            return;

        _planet = target.Entity;
        var layers = GhostOrbitModel.LayersOf(planet);
        foreach (var (layer, key) in _keys)
        {
            key.Visible = layers.Contains(layer);
        }

        foreach (var layer in layers)
        {
            var name = GhostOrbitModel.LayerName(layer);
            if (!_keys.TryGetValue(layer, out var key))
            {
                key = _look.Key(name, () => _orbit.GoTo(_planet, layer));
                _keys[layer] = key;
                AddChild(key);
            }

            var people = planet.At(layer);
            GhostOrbitLook.Set(key.Label, people > 0 ? Loc.GetString("wg-ghost-orbit-layer-people", ("layer", name), ("count", people)) : name);
            key.ToolTip = string.Join("\n", new[]
            {
                Loc.GetString("wg-ghost-orbit-layer-tooltip", ("layer", name), ("planet", target.Name)),
                Loc.GetString("wg-ghost-orbit-people", ("count", people)),
            });
        }
    }
}
