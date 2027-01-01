using System.Linq;
using Content.Client._WG.ActionOrder;
using Content.Shared._WG.ActionOrder;
using Content.Shared.Actions;
using static Content.Client.Actions.ActionsSystem;

namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    /// <summary>Actions that arrived since the last frame, waiting to be put in their place.</summary>
    private readonly List<EntityUid> _wgWaiting = new();

    /// <summary>The layout key each action was given, so one of several alike keeps its own place.</summary>
    private readonly Dictionary<EntityUid, string> _wgKeys = new();

    /// <summary>Forgets the player's layout and fills the bar as it is by default.</summary>
    public void WgResetLayout()
    {
        WgSaveLayout(new WGActionLayout());
        LoadDefaultActions();
        WgShowBar();
    }

    /// <summary>Puts an action in its place on the next frame, when the item it comes from is known.</summary>
    private void WgPlaceLater(EntityUid actionId)
    {
        _wgWaiting.Add(actionId);
    }

    /// <summary>Puts every action the player has in its place on the next frame.</summary>
    private void WgPlaceAllLater()
    {
        if (_actionsSystem == null)
            return;

        var actions = _actionsSystem.GetClientActions().ToList();
        actions.Sort(ActionComparer);
        _wgWaiting.Clear();
        _wgWaiting.AddRange(actions.Select(action => action.Id));
    }

    /// <summary>Puts the waiting actions in their saved places, and takes off those the player removed.</summary>
    private void WgPlaceWaiting()
    {
        if (_wgWaiting.Count == 0 || _actionsSystem == null)
            return;

        var waiting = _wgWaiting.Distinct().ToList();
        _wgWaiting.Clear();

        var layout = WGActionLayout.Parse(_wgCfg.GetCVar(WGActionOrderCVars.Layout));
        if (!_wgCfg.GetCVar(WGActionOrderCVars.Remember) || layout.IsEmpty)
            return;

        var present = _actionsSystem.GetClientActions().ToDictionary(action => action.Id, action => action.Comp);
        var keys = WgEnsureKeys(present, waiting);
        var placed = new List<(EntityUid Id, int Rank)>();
        foreach (var id in waiting)
        {
            if (!present.TryGetValue(id, out var action) || !keys.TryGetValue(id, out var key))
                continue;

            if (layout.Removed.Contains(key) && !WgPutsOnBar(action))
                _actions.RemoveAll(other => other == id);
            else if (layout.Rank(key) is { } rank && (_actions.Contains(id) || layout.Order.Contains(key)))
                placed.Add((id, rank));
        }

        foreach (var (id, _) in placed)
        {
            _actions.RemoveAll(other => other == id);
        }

        foreach (var (id, rank) in placed.OrderBy(entry => entry.Rank))
        {
            var before = _actions.FindLastIndex(other => other is { } otherId
                && keys.TryGetValue(otherId, out var key)
                && layout.Rank(key) <= rank);
            _actions.Insert(before + 1, id);
        }

        WgShowBar();
    }

    /// <summary>Saves the bar after its player changed it.</summary>
    private void WgRememberLayout()
    {
        if (_actionsSystem == null || !_wgCfg.GetCVar(WGActionOrderCVars.Remember))
            return;

        var present = _actionsSystem.GetClientActions().ToDictionary(action => action.Id, action => action.Comp);
        var keys = WgEnsureKeys(present, _actions.OfType<EntityUid>());
        var bar = new List<string>();
        foreach (var slot in _actions)
        {
            if (slot is not { } id || !present.ContainsKey(id))
                continue;

            // Mapping and decal tools have no prototype, and their bar replaces the player's own.
            if (!keys.TryGetValue(id, out var key))
                return;

            bar.Add(key);
        }

        var layout = WGActionLayout.Parse(_wgCfg.GetCVar(WGActionOrderCVars.Layout));
        var offBar = new List<string>();
        foreach (var (id, action) in present)
        {
            if (_actions.Contains(id) || !keys.TryGetValue(id, out var key))
                continue;

            if (action.AutoPopulate || layout.Order.Contains(key))
                offBar.Add(key);
        }

        layout.Remember(bar, offBar);
        WgSaveLayout(layout);
    }

    private void WgSaveLayout(WGActionLayout layout)
    {
        _wgCfg.SetCVar(WGActionOrderCVars.Layout, layout.Format());
        _wgCfg.SaveToFile();
    }

    private void WgShowBar()
    {
        if (_actionsSystem != null)
            _container?.SetActionData(_actionsSystem, _actions.ToArray());
    }

    /// <summary>Gives each action that has a prototype its layout key, numbering those alike from the first given.</summary>
    private Dictionary<EntityUid, string> WgEnsureKeys(
        Dictionary<EntityUid, BaseActionComponent> present,
        IEnumerable<EntityUid> first)
    {
        foreach (var gone in _wgKeys.Keys.Where(id => !_entMan.EntityExists(id)).ToList())
        {
            _wgKeys.Remove(gone);
        }

        var keys = new Dictionary<EntityUid, string>();
        var taken = new HashSet<string>();
        var unnumbered = new List<(EntityUid Id, string Key)>();
        foreach (var id in first.Where(present.ContainsKey).Concat(present.Keys).Distinct())
        {
            if (WgBaseKey(id, present[id]) is not { } key)
                continue;

            // An entity ID can be used again, and an action can move to another item.
            if (_wgKeys.TryGetValue(id, out var known) && WGActionLayout.IsCopyOf(known, key) && taken.Add(known))
                keys[id] = known;
            else
                unnumbered.Add((id, key));
        }

        foreach (var (id, key) in unnumbered)
        {
            var number = 1;
            while (!taken.Add(WGActionLayout.Copy(key, number)))
            {
                number++;
            }

            keys[id] = _wgKeys[id] = WGActionLayout.Copy(key, number);
        }

        return keys;
    }

    private string? WgBaseKey(EntityUid id, BaseActionComponent action)
    {
        if (WgPrototype(id) is not { } prototype)
            return null;

        var container = action.Container is { } item && item != _playerManager.LocalEntity ? WgPrototype(item) : null;
        return WGActionLayout.Key(prototype, container);
    }

    private string? WgPrototype(EntityUid uid)
    {
        return _entMan.TryGetComponent(uid, out MetaDataComponent? meta) ? meta.EntityPrototype?.ID : null;
    }
}
