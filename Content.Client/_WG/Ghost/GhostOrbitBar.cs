using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// Now Watching: whom the ghost orbits, how they are, and the way to the next one, their ship or back. Once the orbit ends it
/// says who it was last, with a button to go back to them.
/// </summary>
public sealed class GhostOrbitBar : PanelContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly Label _caption;
    private readonly GhostOrbitText _name;
    private readonly Label _owner;
    private readonly Label _percent;
    private readonly GhostOrbitTag _tag;
    private readonly GhostOrbitText _about;
    private readonly Label _username;
    private readonly ProgressBar _health;
    private readonly Button _resume;
    private readonly Button _link;
    private readonly Button _pin;
    private readonly Button _fold;

    /// <summary>The list is on show and keeps a target it has up to date. The bar asks about any other alone.</summary>
    public bool ListShown { get; set; }

    /// <summary>Raised by the button that folds the menu up or opens it.</summary>
    public event Action? Folded;

    public GhostOrbitBar(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        var skin = look.Skin;
        PanelOverride = look.Glass;
        MouseFilter = MouseFilterMode.Pass;

        var column = GhostOrbitLook.Down(4);
        AddChild(column);

        var top = GhostOrbitLook.Across(8);
        column.AddChild(top);
        _caption = look.Text(skin.NewEra);
        _name = look.Fitted(skin.Text, look.Title, tip: true);
        _name.Natural = true;
        _owner = WGFontAwesome.Label("star", look.Scaled(10));
        _owner.FontColorOverride = skin.Accent;
        _owner.MouseFilter = MouseFilterMode.Pass;
        var names = new GhostOrbitNameLine();
        names.AddChild(_name);
        names.AddChild(_owner);
        _percent = look.Text(skin.Text, look.Mono);
        top.AddChild(_caption);
        top.AddChild(names);
        top.AddChild(_percent);

        var second = GhostOrbitLook.Across(8);
        column.AddChild(second);
        _about = look.Fitted(skin.TextMuted, tip: true);
        _username = look.Text(skin.Staff, look.Mono);
        _tag = new GhostOrbitTag(look);
        second.AddChild(_tag);
        second.AddChild(_about);
        second.AddChild(_username);

        _health = look.HealthBar(0);
        _health.HorizontalExpand = true;
        column.AddChild(_health);

        var keys = GhostOrbitLook.Wrap();
        column.AddChild(keys);
        keys.AddChild(look.IconKey("chevron-left", Loc.GetString("wg-ghost-orbit-previous-tooltip"), () => _orbit.Step(-1)));
        keys.AddChild(look.IconKey("chevron-right", Loc.GetString("wg-ghost-orbit-next-tooltip"), () => _orbit.Step(1)));
        _resume = look.Key(Loc.GetString("wg-ghost-orbit-resume"), () => _orbit.Orbit(_orbit.Watched));
        _link = look.Key(string.Empty, GoToLink);
        _pin = look.Key(string.Empty, () => _orbit.TogglePin(_orbit.Watched));
        _fold = look.Key(string.Empty, () => Folded?.Invoke());
        keys.AddChild(_resume);
        keys.AddChild(_link);
        keys.AddChild(_pin);
        keys.AddChild(_fold);
    }

    /// <summary>Shows the watched target as it is known now.</summary>
    /// <param name="fold">The caption of the button that opens or folds the list, or null to leave it out.</param>
    public void Refresh(string? fold)
    {
        var target = _orbit.WatchedTarget;
        var watching = _orbit.Watching;
        GhostOrbitLook.Set(_caption, Loc.GetString(watching ? "wg-ghost-orbit-now-watching" : "wg-ghost-orbit-last"));
        _caption.FontColorOverride = watching ? _look.Skin.NewEra : _look.Skin.TextMuted;
        _name.Text = target?.Name ?? _orbit.WatchedName();
        var own = target is { } owner ? _orbit.Model.OwnedShip(owner) : null;
        _owner.Visible = own != null;
        _owner.ToolTip = own is { } ship ? Loc.GetString("wg-ghost-orbit-owns-tooltip", ("name", _name.Text), ("ship", ship.Name)) : null;

        var person = target is { } known && GhostOrbitModel.IsPerson(known);
        var damage = person ? target?.Damage : null;
        _look.SetHealth(_health, damage);
        _percent.Visible = damage != null;
        if (damage is { } lost)
            GhostOrbitLook.Set(_percent, Loc.GetString("wg-ghost-orbit-percent", ("percent", (int) MathF.Round((1 - lost) * 100))));

        _tag.Set(target?.FactionTag, target?.FactionColor);
        _about.Text = target is { } shown ? About(shown, person) : string.Empty;
        _username.Visible = target?.Username != null;
        GhostOrbitLook.Set(_username, target?.Username ?? string.Empty);

        _resume.Visible = !watching;
        _link.Visible = _orbit.WatchedLink().Valid;
        GhostOrbitLook.Set(_link.Label, Loc.GetString(target?.Category == GhostOrbitCategory.Ship ? "wg-ghost-orbit-go-owner"
            : target is { } aboard && _orbit.Model.IsShip(aboard.Hull) ? "wg-ghost-orbit-go-ship"
            : "wg-ghost-orbit-go-site"));
        GhostOrbitLook.Set(_pin.Label, Loc.GetString(_orbit.Model.Pins.Contains(_orbit.Watched) ? "wg-ghost-orbit-unpin" : "wg-ghost-orbit-pin"));
        _fold.Visible = fold != null;
        GhostOrbitLook.Set(_fold.Label, fold ?? string.Empty);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // The list has no NPCs while their group is shut, nor everything a chat link can lead to.
        if (VisibleInTree && (!ListShown || !_orbit.Model.TryGet(_orbit.Watched, out _)))
            _orbit.RequestWatched();
    }

    private string About(GhostOrbitTarget target, bool person)
    {
        var parts = new List<string>(4);
        if (target.Category == GhostOrbitCategory.Ship && target.OwnerName != null)
            parts.Add(Loc.GetString("wg-ghost-orbit-ship-owner", ("owner", target.OwnerName)));
        else if (!string.IsNullOrEmpty(target.Detail))
            parts.Add(target.Detail);
        if (target.Category != GhostOrbitCategory.Ship && _orbit.WatchedHull is { } hull)
            parts.Add(hull);
        else if (target.Place != null)
            parts.Add(target.Place);
        if (person && !GhostOrbitModel.IsAlive(target) || target.Category == GhostOrbitCategory.Critical)
            parts.Add(GhostOrbitModel.Status(target));

        return string.Join(" · ", parts);
    }

    private void GoToLink()
    {
        var link = _orbit.WatchedLink();
        if (link.Valid)
            _orbit.Orbit(link);
    }
}

/// <summary>The clamps that hold the bar on the casing over it, drawn over the join. The futurist skin's are clear.</summary>
public sealed class GhostOrbitClamps : Control
{
    private const float Inset = 18;

    private readonly GhostOrbitLook _look;
    private readonly Control _upper;
    private readonly Control _lower;

    public GhostOrbitClamps(GhostOrbitLook look, Control upper, Control lower)
    {
        _look = look;
        _upper = upper;
        _lower = lower;
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(Robust.Client.Graphics.DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (!_upper.VisibleInTree || !_lower.VisibleInTree)
            return;

        var clamp = _look.Clamp;
        var width = clamp.Width * UIScale;
        var height = clamp.Height * UIScale;
        var origin = GlobalPixelPosition;
        var lower = _lower.GlobalPixelRect;
        var join = (_upper.GlobalPixelRect.Bottom + lower.Top) / 2f - origin.Y;
        var left = lower.Left - origin.X + Inset * UIScale;
        var right = lower.Right - origin.X - Inset * UIScale - width;
        foreach (var x in new[] { left, right })
        {
            handle.DrawTextureRect(clamp, UIBox2.FromDimensions(x, join - height / 2f, width, height));
        }
    }
}
