using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>What an opened row adds to what its lines say already, and what can be done with its target.</summary>
public sealed class GhostOrbitCard : BoxContainer
{
    /// <summary>The facts in the order they are read. Those with nothing to say are hidden.</summary>
    private static readonly string[] Facts = { "aboard", "place", "faction", "company", "playtime", "balance" };

    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly Dictionary<string, (Control Line, GhostOrbitText Value)> _lines = new();
    private readonly Button _hull;
    private readonly Button _pin;
    private readonly Button _ping;
    private readonly Button _panel;
    private readonly Button _notes;
    private readonly Button _ahelp;
    private readonly WrapContainer _points;
    private readonly BoxContainer _layers;
    private readonly Dictionary<GhostPlanetLayer, (GhostOrbitRowButton Line, Label People)> _layerLines = new();
    private string _pointNames = string.Empty;
    private GhostOrbitTarget _target;

    public GhostOrbitCard(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Margin = new Thickness(look.IconSize + 17, 2, 8, 8);

        _layers = GhostOrbitLook.Down();
        AddChild(_layers);

        var facts = GhostOrbitLook.Down(1);
        AddChild(facts);
        foreach (var fact in Facts)
        {
            var line = GhostOrbitLook.Across(8);
            var name = look.Text(look.Skin.TextMuted);
            name.Text = Loc.GetString($"wg-ghost-orbit-fact-{fact}");
            name.MinWidth = 72 * look.TextScale;
            var value = look.Fitted(fact is "playtime" or "balance" ? look.Skin.Staff : look.Skin.Text, tip: true);
            line.AddChild(name);
            line.AddChild(value);
            facts.AddChild(line);
            _lines[fact] = (line, value);
        }

        var keys = GhostOrbitLook.Wrap();
        AddChild(keys);
        _hull = look.Key(string.Empty, () => _orbit.Orbit(_target.Hull));
        _pin = look.Key(string.Empty, () => _orbit.TogglePin(_target.Entity), Loc.GetString("wg-ghost-orbit-pin-tooltip"));
        _ping = look.Key(Loc.GetString("wg-ghost-orbit-ping"), () => _orbit.Observer.Ping(_target.Entity), Loc.GetString("wg-ghost-orbit-ping-tooltip"));
        _panel = look.Key(Loc.GetString("wg-ghost-orbit-player-panel"), () => _orbit.OpenPlayerPanel(_target));
        _notes = look.Key(Loc.GetString("wg-ghost-orbit-notes"), () => _orbit.Do(GhostOrbitSystem.NotesCommand, _target));
        _ahelp = look.Key(Loc.GetString("wg-ghost-orbit-ahelp"), () => _orbit.OpenAhelp(_target));
        foreach (var key in new[] { _hull, _pin, _ping, _panel, _notes, _ahelp })
        {
            keys.AddChild(key);
        }

        _points = GhostOrbitLook.Wrap();
        AddChild(_points);
    }

    /// <param name="target">What the opened row is about.</param>
    /// <param name="underHull">The row stands under the ship or place the target is aboard.</param>
    public void Update(GhostOrbitTarget target, bool underHull)
    {
        _target = target;
        var model = _orbit.Model;
        var aboard = underHull ? null : model.AboardOf(target);

        ShowLayers(target);
        Say("aboard", aboard);
        Say("place", target.Place == target.Name ? null : target.Place);
        Say("faction", target.Faction);
        Say("company", target.Company);
        Say("playtime", target.Playtime is { } played ? Loc.GetString("wg-ghost-orbit-hours", ("hours", (int) played.TotalHours)) : null);
        Say("balance", target.Balance is { } balance ? GhostOrbitLook.Money(balance) : null);

        var player = target.Username != null;
        _hull.Visible = target.Hull.Valid && target.Hull != target.Entity;
        GhostOrbitLook.Set(_hull.Label, Loc.GetString(model.IsShip(target.Hull) ? "wg-ghost-orbit-go-ship" : "wg-ghost-orbit-go-site"));
        GhostOrbitLook.Set(_pin.Label, Loc.GetString(model.Pins.Contains(target.Entity) ? "wg-ghost-orbit-unpin" : "wg-ghost-orbit-pin"));
        _ping.Disabled = !_orbit.Observer.CanPing;
        _panel.Visible = player && _orbit.CanOpenPlayerPanel();
        _notes.Visible = player && _orbit.CanDo(GhostOrbitSystem.NotesCommand);
        _ahelp.Visible = player && _orbit.CanAhelp();
        ShowPoints(target.Category == GhostOrbitCategory.Place ? model.PointsOf(target) : new List<GhostOrbitTarget>());
    }

    /// <summary>The lines to a planet's layers that are there, for a planet that opens into them.</summary>
    public IEnumerable<GhostPlanetLayer> Layers => _layers.Visible ? _layerLines.Keys : Array.Empty<GhostPlanetLayer>();

    /// <summary>A line for each layer of a planet with how many people are there, when the player wants planets to open into lines.</summary>
    private void ShowLayers(GhostOrbitTarget target)
    {
        _layers.Visible = _orbit.OpensToLines(target);
        if (!_layers.Visible || target.Planet is not { } planet)
            return;

        foreach (var layer in GhostOrbitModel.LayersOf(planet))
        {
            if (!_layerLines.TryGetValue(layer, out var line))
            {
                line = (new GhostOrbitRowButton(_look), _look.Text(_look.Skin.TextMuted));
                line.Line.OnPressed += _ => _orbit.GoTo(_target.Entity, layer);
                var across = GhostOrbitLook.Across();
                line.Line.AddChild(across);
                var name = _look.Fitted(_look.Skin.Text);
                name.Text = GhostOrbitModel.LayerName(layer);
                across.AddChild(name);
                across.AddChild(line.People);
                _layerLines[layer] = line;
                _layers.AddChild(line.Line);
            }

            GhostOrbitLook.Set(line.People, Loc.GetString("wg-ghost-orbit-people", ("count", planet.At(layer))));
        }
    }

    /// <summary>A button for each named spot in a place, made anew only when those change.</summary>
    private void ShowPoints(List<GhostOrbitTarget> points)
    {
        _points.Visible = points.Count > 0;
        var names = string.Join("\n", points.ConvertAll(point => $"{point.Entity} {point.Name}"));
        if (names == _pointNames)
            return;

        _pointNames = names;
        _points.RemoveAllChildren();
        foreach (var point in points)
        {
            var spot = point.Entity;
            _points.AddChild(_look.Key(point.Name, () => _orbit.Orbit(spot)));
        }
    }

    /// <summary>Fills in a fact, or hides its line when there is nothing to say.</summary>
    private void Say(string fact, string? value)
    {
        var (line, text) = _lines[fact];
        line.Visible = !string.IsNullOrEmpty(value);
        text.Text = value ?? string.Empty;
    }
}
