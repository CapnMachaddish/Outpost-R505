using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Ghost;
using Content.Shared.Ghost;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Ghost;

/// <summary>
/// Keeps the Now Watching bar at the bottom of the screen, whether the ghost menu is open or not, for a player who wants it
/// apart from the menu.
/// </summary>
public sealed partial class GhostOrbitBarSystem : EntitySystem
{
    [Dependency] private GhostOrbitSystem _orbit = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>The bar's width, and how far it stays off the bottom while there are no ghost buttons to stand on.</summary>
    private const float Width = 440;
    private const float Bottom = 120;

    private GhostOrbitBar? _bar;
    private bool _separate;
    private bool _dirty;
    private Vector2 _place;

    /// <summary>The bar while it is on screen.</summary>
    public GhostOrbitBar? Bar => _bar is { Parent: not null } ? _bar : null;

    public override void Initialize()
    {
        base.Initialize();
        _orbit.Changed += OnChanged;
        Subs.CVar(_cfg, WGGhostMenuCVars.AfterWarp, OnAfterWarp, true);
        Subs.CVar(_cfg, WolfgateCVars.UiStyle, OnSkin);
        Subs.CVar(_cfg, WGGhostMenuCVars.TextScale, _ => Drop());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _orbit.Changed -= OnChanged;
        Drop();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_separate || !_orbit.Watched.Valid || !HasComp<GhostComponent>(_player.LocalEntity))
        {
            Drop();
            return;
        }

        if (Bar == null)
            Raise();

        Place();
        var window = Window();
        var shown = window is { IsOpen: true };
        if (_bar is not { } bar || !_dirty && bar.ListShown == shown)
            return;

        _dirty = false;
        bar.ListShown = shown;
        bar.Refresh(Loc.GetString(shown ? "wg-ghost-orbit-close-list" : "wg-ghost-orbit-open-list"));
    }

    private void OnChanged() => _dirty = true;

    private void OnAfterWarp(int value) => _separate = (GhostMenuAfterWarp) value == GhostMenuAfterWarp.SeparateBar;

    private void OnSkin(string skin) => Drop();

    private GhostOrbitWindow? Window() => _ui.GetActiveUIWidgetOrNull<GhostGui>()?.TargetWindow;

    private void Raise()
    {
        _bar = new GhostOrbitBar(new GhostOrbitLook(EntityManager), _orbit) { SetWidth = Width };
        _bar.Folded += ToggleWindow;
        _ui.PopupRoot.AddChild(_bar);
        LayoutContainer.SetAnchorPreset(_bar, LayoutContainer.LayoutPreset.CenterBottom);
        LayoutContainer.SetGrowHorizontal(_bar, LayoutContainer.GrowDirection.Both);
        LayoutContainer.SetGrowVertical(_bar, LayoutContainer.GrowDirection.Begin);
        _place = Vector2.Zero;
        _dirty = true;
    }

    /// <summary>Puts the bar over the middle of the ghost buttons, wherever the screen has them now.</summary>
    private void Place()
    {
        if (_bar is not { } bar)
            return;

        var room = _ui.PopupRoot.Size;
        var place = GhostOrbitRoom.Buttons(_ui) is { } buttons
            ? new Vector2(buttons.Center.X - room.X / 2f, buttons.Top - GhostOrbitRoom.Gap - room.Y)
            : new Vector2(0f, -Bottom);
        if (place == _place)
            return;

        _place = place;
        LayoutContainer.SetMarginLeft(bar, place.X);
        LayoutContainer.SetMarginRight(bar, place.X);
        LayoutContainer.SetMarginTop(bar, place.Y);
        LayoutContainer.SetMarginBottom(bar, place.Y);
    }

    private void Drop()
    {
        _bar?.Orphan();
        _bar = null;
    }

    private void ToggleWindow()
    {
        if (Window() is not { } window)
            return;

        if (window.IsOpen)
            window.Close();
        else
            window.OpenDocked();
    }
}
