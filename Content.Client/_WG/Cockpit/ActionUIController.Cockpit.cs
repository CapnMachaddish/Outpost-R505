using Content.Client._WG.Cockpit;
using Content.Shared._WG.Cockpit;
using Robust.Client.Input;
using Robust.Shared.Input;

namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    /// <summary>The key of the latest key press, seen before the engine hands it to any bind.</summary>
    private Keyboard.Key _wgPressedKey = Keyboard.Key.Unknown;

    /// <summary>Starts noting which key each press is for. Safe to call more than once.</summary>
    private void WgWatchPressedKeys()
    {
        _input.FirstChanceOnKeyEvent -= WgNotePressedKey;
        _input.FirstChanceOnKeyEvent += WgNotePressedKey;
    }

    private void WgNotePressedKey(KeyEventArgs args, KeyEventType type)
    {
        if (type == KeyEventType.Down)
            _wgPressedKey = args.Key;
    }

    /// <summary>
    /// Whether a hotbar key press belongs to a cockpit fire group bound to the same keys, so the hotbar lets it pass.
    /// Both binds sit at the same priority, and which one the engine tries first depends on the saved keybinds.
    /// </summary>
    /// <remarks>
    /// The press is the fire group's only when its key is one of that fire-group bind's keys, so a fire-group key
    /// held from earlier never takes another hotbar key, whichever order the keys went down in.
    /// </remarks>
    private bool WgYieldsToFireGroup(BoundKeyFunction hotbar)
    {
        if (_wgPressedKey == Keyboard.Key.Unknown || !UIManager.GetUIController<WGCockpitUIController>().Active)
            return false;

        var hotbarBinds = _input.GetKeyBindings(hotbar);
        foreach (var group in WGCockpitKeys.WeaponGroups)
        {
            if (!_input.Contexts.ActiveContext.FunctionExistsHierarchy(group))
                continue;

            foreach (var bind in _input.GetKeyBindings(group))
            {
                if (!WgHasKey(bind, _wgPressedKey) || !WgHeld(bind))
                    continue;

                foreach (var own in hotbarBinds)
                {
                    if (WgSameKeys(own, bind))
                        return true;
                }
            }
        }

        return false;
    }

    private static bool WgHasKey(IKeyBinding bind, Keyboard.Key key)
    {
        return bind.BaseKey == key || bind.Mod1 == key || bind.Mod2 == key || bind.Mod3 == key;
    }

    private static bool WgSameKeys(IKeyBinding a, IKeyBinding b)
    {
        return a.BaseKey == b.BaseKey && a.Mod1 == b.Mod1 && a.Mod2 == b.Mod2 && a.Mod3 == b.Mod3;
    }

    /// <summary>Whether every key of the bind is down.</summary>
    private bool WgHeld(IKeyBinding bind)
    {
        foreach (var key in new[] { bind.BaseKey, bind.Mod1, bind.Mod2, bind.Mod3 })
        {
            if (key != Keyboard.Key.Unknown && !_input.IsKeyDown(key))
                return false;
        }

        return true;
    }
}