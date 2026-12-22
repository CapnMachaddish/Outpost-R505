using System.Linq;
using System.Numerics;
using Content.Client._WG.CombatConsole;
using Content.Client.Shuttles.UI;
using Content.Client.UserInterface.Controls;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.Cockpit;
using Content.Shared._WG.ShipCombat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using static Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Cockpit;

public sealed partial class WGCockpitView
{
    private Control _gunneryModes = default!;
    private Control _gunneryDeck = default!;
    private Control _gunneryContents = default!;

    /// <summary>The Cruise, Drive and Park row, which sits in the flight panel on FLIGHT and under the weapon bank on GUNS.</summary>
    private Control _driveModes = default!;
    private Control _driveHome = default!;
    private Control _gunneryDrive = default!;
    private Button _flightMode = default!;
    private Button _gunsMode = default!;
    private WGCockpitGunneryPanel? _gunneryPanel;
    private WGCockpitFireInput _gunneryInput = default!;
    private WGCockpitAimPreview _aimPreview = default!;
    private WGCockpitAimLines _aimLines = default!;
    private NetEntity? _gunneryConsole;
    private bool _showGunnery;
    private bool _gunneryControlling;

    /// <summary>Set on a fresh gun bank until its remembered selection has been put back.</summary>
    private bool _gunneryRecall;

    private void InitializeGunnery(MainViewport viewport)
    {
        var modes = new ButtonGroup();
        _flightMode = Button("wg-cockpit-mode-flight", true);
        _flightMode.Name = "CockpitModeFlight";
        _gunsMode = Button("wg-cockpit-mode-guns", true);
        _gunsMode.Name = "CockpitModeGuns";
        _gunsMode.ToolTip = Loc.GetString("wg-cockpit-mode-guns-help");
        _flightMode.Group = _gunsMode.Group = modes;
        _flightMode.AddStyleClass("WgCompact");
        _gunsMode.AddStyleClass("WgCompact");
        _flightMode.Pressed = true;
        _flightMode.OnPressed += _ => SelectGunnery(false);
        _gunsMode.OnPressed += _ => SelectGunnery(true);
        _gunneryModes = Row(_flightMode, _gunsMode);
        _gunneryModes.Name = "CockpitGunneryModes";
        _gunneryModes.Visible = false;
        _gunneryContents = new Control { HorizontalExpand = true, VerticalExpand = true };
        _gunneryDeck = Panel("wg-cockpit-gunnery", _gunneryContents, true);
        _gunneryDeck.Name = "CockpitGunnery";
        _gunneryDeck.Visible = false;
        AddChild(_gunneryModes);
        AddChild(_gunneryDeck);
        var helm = _console.FindControl<NavScreen>("NavContainer");
        _driveModes = helm.FindControl<BoxContainer>("DampenerModeButtons");
        _driveHome = _driveModes.Parent!;
        _gunneryDrive = new BoxContainer { Name = "CockpitGunneryDrive", Visible = false };
        AddChild(_gunneryDrive);
        var navigation = helm.FindControl<ShuttleNavControl>("NavRadar");
        _gunneryInput = new WGCockpitFireInput(viewport, navigation, () => _gunneryControlling && !_restored,
            () => _gunneryPanel?.HasSelectedWeapons == true, AimGunnery, _lease);
        AddChild(_gunneryInput);
        _aimPreview = new WGCockpitAimPreview(() => _gunneryControlling ? _gunneryInput.AimTarget : null,
            weapon => _gunneryPanel?.IsSelected(weapon) == true);
        _aimLines = new WGCockpitAimLines(navigation, _aimPreview) { Name = "CockpitAimLines" };
        navigation.AddChild(_aimLines);
        LayoutContainer.SetAnchorPreset(_aimLines, LayoutContainer.LayoutPreset.Wide);
        _lease.Remember(() =>
        {
            _aimLines.Orphan();
        });
        var overlays = IoCManager.Resolve<IOverlayManager>();
        var aimOverlay = new WGCockpitAimOverlay(_aimPreview, viewport.Viewport);
        overlays.RemoveOverlay<WGCockpitAimOverlay>();
        overlays.AddOverlay(aimOverlay);
        _lease.Remember(() =>
        {
            if (overlays.TryGetOverlay<WGCockpitAimOverlay>(out var current) && current == aimOverlay)
                overlays.RemoveOverlay(aimOverlay);
        });
        _console.WgCockpitGunneryUpdated += UpdateGunnery;
        _lease.Remember(() =>
        {
            _console.WgCockpitGunneryUpdated -= UpdateGunnery;
            _console.WgSendCockpitGunnery(new WGCockpitGunnerySessionMessage(false));
        });
    }

    /// <summary>
    /// Updates the reachable gun bank and re-evaluates gun control. A fresh bank takes back the selection the pilot
    /// last had on that console.
    /// </summary>
    public void UpdateGunnery(WGCockpitGunneryStateMessage message)
    {
        if (_restored)
            return;
        var available = message.Console != null && message.State is { Connected: true };
        var console = available ? message.Console : null;
        if (_gunneryConsole != console)
        {
            _gunneryInput.Cancel();
#pragma warning disable CS0618 // Gunnery rows are torn down, not parked.
            _gunneryContents.DisposeAllChildren();
#pragma warning restore CS0618
            _gunneryPanel = null;
            _gunneryConsole = console;
        }
        if (available)
        {
            if (_gunneryPanel == null)
            {
                _gunneryPanel = new WGCockpitGunneryPanel();
                _gunneryPanel.Command += SendGunnery;
                _gunneryPanel.SelectionChanged += RememberGunnery;
                _gunneryContents.AddChild(_gunneryPanel);
                _gunneryRecall = true;
            }
            _gunneryPanel.UpdateState(message.State);
            // Once the bank lists its weapons, so there are keys to press.
            if (_gunneryRecall && message.State!.FireControllables.Length > 0)
            {
                _gunneryRecall = false;
                _gunneryPanel.Select(GunneryMemory().Recall(console!.Value));
            }
        }
        _aimPreview.UpdateWeapons(available ? message.State!.FireControllables : null);
        var visibilityChanged = _gunneryModes.Visible != available;
        _gunneryModes.Visible = available;
        if (!available && _showGunnery)
            SelectGunnery(false);
        else
        {
            SyncGunneryControl();
            if (visibilityChanged)
                InvalidateMeasure();
        }
    }

    /// <summary>Shows the weapon bank or the flight instruments; selected weapons stay armed on FLIGHT.</summary>
    public void SelectGunnery(bool selected)
    {
        var showing = selected && _gunneryConsole != null;
        if (_showGunnery != showing)
            _gunneryInput.Cancel();
        _showGunnery = showing;
        _flightMode.Pressed = !_showGunnery;
        _gunsMode.Pressed = _showGunnery;
        _left.Visible = _camera.Visible = _flight.Visible = !_showGunnery;
        _gunneryDeck.Visible = _gunneryDrive.Visible = _showGunnery;
        var drive = _showGunnery ? _gunneryDrive : _driveHome;
        if (_driveModes.Parent != drive)
        {
            drive.AddChild(Detach(_driveModes));
            _driveModes.SetPositionFirst();
        }
        SyncGunneryControl();
        InvalidateMeasure();
    }

    /// <summary>Selects a saved fire group from its hotkey; on FLIGHT the guns take control at once.</summary>
    public void RecallWeaponGroup(int slot)
    {
        if (!_restored && _gunneryPanel?.RecallGroup(slot) == true)
            SyncGunneryControl();
    }

    /// <summary>Holds gun control while GUNS is open or any weapon is selected, and tells the server when that changes.</summary>
    private void SyncGunneryControl()
    {
        if (_restored)
            return;
        var controlling = _gunneryConsole != null && (_showGunnery || _gunneryPanel?.HasSelectedWeapons == true);
        if (_gunneryControlling == controlling)
            return;
        _gunneryControlling = controlling;
        _gunneryInput.Cancel();
        _console.WgSendCockpitGunnery(new WGCockpitGunnerySessionMessage(true, controlling));
    }

    private static WGCockpitGunneryMemorySystem GunneryMemory()
    {
        return IoCManager.Resolve<IEntityManager>().System<WGCockpitGunneryMemorySystem>();
    }

    /// <summary>Keeps the pilot's selection for this console, to put back when the bank is next built.</summary>
    private void RememberGunnery()
    {
        if (_gunneryConsole is { } console && _gunneryPanel is { } panel)
            GunneryMemory().Remember(console, panel.PressedWeapons);
    }

    private void SendGunnery(BoundUserInterfaceMessage command)
    {
        if (!_restored && _gunneryControlling && _gunneryConsole is { } console)
            _console.WgSendCockpitGunnery(new WGCockpitGunneryCommandMessage(console, command));
    }

    private void AimGunnery(EntityCoordinates coordinates, bool fire)
    {
        if (!_gunneryControlling || _gunneryConsole == null || _gunneryPanel == null || !_gunneryPanel.HasSelectedWeapons)
            return;
        var entities = IoCManager.Resolve<IEntityManager>();
        var netCoordinates = entities.GetNetCoordinates(coordinates);
        var selected = fire ? _gunneryPanel.SelectedWeapons : new List<NetEntity>();
        SendGunnery(new FireControlConsoleFireMessage(selected, netCoordinates));
        // Selected guns with a turn rate follow the cursor before firing.
        if (!fire)
            SendGunnery(new WGTurretAimMessage(_gunneryPanel.SelectedWeapons, netCoordinates));
    }

    private float MeasureGunnery(float width, float height)
    {
        if (!_gunneryModes.Visible)
            return 0;
        _gunneryModes.Measure(new Vector2(width, height));
        var modesHeight = _gunneryModes.DesiredSize.Y + 6;
        if (_showGunnery)
        {
            _gunneryDrive.Measure(new Vector2(width, height));
            _gunneryDeck.Measure(new Vector2(width, Math.Max(80, height - modesHeight - DriveHeight)));
        }
        return modesHeight;
    }

    private float ArrangeGunnery(float width, float top, float height)
    {
        if (!_gunneryModes.Visible)
            return 0;
        var modesHeight = _gunneryModes.DesiredSize.Y;
        _gunneryModes.Arrange(UIBox2.FromDimensions(new Vector2(8, top), new Vector2(width, modesHeight)));
        if (_showGunnery)
        {
            var deckHeight = Math.Max(80, height - modesHeight - 6 - DriveHeight);
            _gunneryDeck.Arrange(UIBox2.FromDimensions(new Vector2(8, top + modesHeight + 6), new Vector2(width, deckHeight)));
            _gunneryDrive.Arrange(UIBox2.FromDimensions(new Vector2(8, top + modesHeight + 12 + deckHeight),
                new Vector2(width, _gunneryDrive.DesiredSize.Y)));
        }
        return modesHeight + 6;
    }

    /// <summary>What the drive row and the gap above it take from the weapon bank; nothing on a station, which has no modes.</summary>
    private float DriveHeight => _gunneryDrive.DesiredSize.Y > 0 ? _gunneryDrive.DesiredSize.Y + 6 : 0;
}
