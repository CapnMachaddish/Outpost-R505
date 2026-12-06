// Copyright Rane (elijahrane@gmail.com) 2025
// All rights reserved. Relicensed under AGPL with permission

using Content.Shared._Mono.FireControl;
using Content.Shared._WG.ShipCombat; // WOLFGATE(ShipCombat)
using Content.Shared._WG.ShipShields; // WOLFGATE(ShipShields)
using Content.Shared._WG.AsteroidMining; // WOLFGATE(AsteroidMining)
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Map;

namespace Content.Client._Mono.FireControl.UI;

[UsedImplicitly]
public sealed partial class FireControlConsoleBoundUserInterface : BoundUserInterface // WOLFGATE(LockOn): the lock overlay and its middle-click input.
{
    [ViewVariables]
    private FireControlWindow? _window;

    public FireControlConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<FireControlWindow>();

        _window.OnServerRefresh += OnRefreshServer;
        _window.CombatMessage += SendMessage; // WOLFGATE(CombatConsole): send group and flare commands through the console UI.

        // WOLFGATE(LockOn): cursor tracking gets its own event so a throttled move never reads as a lock click.
        _window.Radar.OnRadarCursorMove += (coords) =>
        {
            var netCoords = EntMan.GetNetCoordinates(coords);
            SendCursorUpdateMessage(netCoords);
        };

        _window.Radar.OnRadarClick += (coords) =>
        {
            var netCoords = EntMan.GetNetCoordinates(coords);

            // Send empty list of weapons for cursor tracking only when not clicking
            // This allows guided missiles to follow the cursor without firing weapons
            if (!_window.Radar.IsMouseDown())
            {
                SendCursorUpdateMessage(netCoords);
            }
            else
            {
                // Normal fire message when actually clicking
                SendFireMessage(netCoords);
            }
        };

        _window.Radar.DefaultCursorShape = Control.CursorShape.Crosshair;

        // Add event handler for when weapons are selected/deselected
        _window.OnWeaponSelectionChanged += UpdateSelectedWeapons;
        WgLockOnOpen(); // WOLFGATE(LockOn): lock clicks and the shared lock overlay on the gunnery radar.
    }

    private void OnRefreshServer()
    {
        SendMessage(new FireControlConsoleRefreshServerMessage());
    }

    private void UpdateSelectedWeapons()
    {
        if (_window?.Radar is not FireControlNavControl navControl)
            return;

        var selectedWeapons = new HashSet<NetEntity>();
        foreach (var (netEntity, button) in _window.WeaponsList)
        {
            if (button.Pressed)
                selectedWeapons.Add(netEntity);
        }

        navControl.UpdateSelectedWeapons(selectedWeapons);
    }

    private void SendFireMessage(NetCoordinates coordinates)
    {
        if (_window == null)
            return;

        var selected = new List<NetEntity>();
        foreach (var button in _window.WeaponsList)
        {
            if (button.Value.Pressed)
                selected.Add(button.Key);
        }

        if (selected.Count > 0)
            SendMessage(new FireControlConsoleFireMessage(selected, coordinates));
    }

    private void SendCursorUpdateMessage(NetCoordinates coordinates)
    {
        // Send an empty weapon list to indicate this is just a cursor update, not a firing action
        SendMessage(new FireControlConsoleFireMessage(new List<NetEntity>(), coordinates));

        // WOLFGATE(ShipCombat) START: selected guns with a turn rate follow the cursor before firing.
        if (_window == null)
            return;

        var selected = new List<NetEntity>();
        foreach (var (weapon, button) in _window.WeaponsList)
        {
            if (button.Pressed)
                selected.Add(weapon);
        }

        if (selected.Count > 0)
            SendMessage(new WGTurretAimMessage(selected, coordinates));
        // WOLFGATE END
    }

    // WOLFGATE(ShipShields) START: shield state for the gunner's shield control
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is WGShipShieldHelmUpdateMessage update)
            _window?.WgUpdateShields(update.ShieldShunt);
        if (message is WGMiningBeamGunneryUpdateMessage mining) // WOLFGATE(AsteroidMining): the mining laser panel's scan
            _window?.WgUpdateMining(mining.State);
    }
    // WOLFGATE END

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not FireControlConsoleBoundInterfaceState castState)
            return;

        _window?.UpdateStatus(castState);
        if (_window?.Radar is FireControlNavControl navControl)
        {
            navControl.SetConsole(Owner);
            navControl.UpdateControllables(Owner, castState.FireControllables);

            // Update selected weapons when state updates
            UpdateSelectedWeapons();
        }
    }
}
