using System.Linq;
using Content.Shared._WG.PlayerPanel;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Client._WG.PlayerPanel;

/// <summary>A tool pinned to the Quick Actions.</summary>
/// <param name="Warns">It asked for a second press when it was pinned.</param>
public sealed record WGPlayerPanelFavorite(string Key, string Name, bool Warns);

/// <summary>
/// What the Player Panel remembers on the client: which bodies are players', for the right-click menu, the players
/// looked at last and pinned, and the favorite tools. Only the tools outlive the game.
/// </summary>
public sealed partial class WGPlayerPanelClientSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private const int MaxRecent = 6;
    private const char Between = ';';
    private const char BeforeName = '|';
    private const string Warning = "!";

    private readonly HashSet<NetEntity> _bodies = new();
    private readonly HashSet<NetEntity> _visited = new();
    private readonly List<NetUserId> _recent = new();
    private readonly HashSet<NetUserId> _pinned = new();

    /// <summary>The players opened last, the latest first.</summary>
    public IReadOnlyList<NetUserId> Recent => _recent;

    /// <summary>Raised when a tool was pinned or taken off.</summary>
    public event Action? FavoritesChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPlayerPanelBodiesEvent>(OnBodies);
        SubscribeNetworkEvent<WGPlayerPanelVisitedEvent>(OnVisited);
    }

    private void OnBodies(WGPlayerPanelBodiesEvent ev)
    {
        if (ev.Full)
            _bodies.Clear();

        _bodies.UnionWith(ev.Bodies);
    }

    /// <summary>Whether a player has, or last had, this body. Only staff are told.</summary>
    public bool IsPlayers(EntityUid uid)
    {
        return _bodies.Contains(GetNetEntity(uid));
    }

    private void OnVisited(WGPlayerPanelVisitedEvent ev)
    {
        _visited.Clear();
        _visited.UnionWith(ev.Bodies);
    }

    /// <summary>Whether somebody else is in this body, which has a mind of its own.</summary>
    public bool IsVisited(EntityUid uid)
    {
        return _visited.Contains(GetNetEntity(uid));
    }

    /// <summary>Opens the panel on whoever has, or last had, this body.</summary>
    public void Open(EntityUid uid)
    {
        RaiseNetworkEvent(new WGPlayerPanelOpenEvent(GetNetEntity(uid)));
    }

    public void Opened(NetUserId user)
    {
        _recent.Remove(user);
        _recent.Insert(0, user);
        if (_recent.Count > MaxRecent)
            _recent.RemoveAt(MaxRecent);
    }

    public bool IsPinned(NetUserId user) => _pinned.Contains(user);

    /// <summary>Pins a player to the top of the list, or takes them off.</summary>
    public void TogglePin(NetUserId user)
    {
        if (!_pinned.Remove(user))
            _pinned.Add(user);
    }

    /// <summary>The tools pinned to the Quick Actions, in order.</summary>
    public List<WGPlayerPanelFavorite> Favorites()
    {
        var favorites = new List<WGPlayerPanelFavorite>();
        foreach (var entry in _cfg.GetCVar(WGPlayerPanelCVars.Favorites).Split(Between, StringSplitOptions.RemoveEmptyEntries))
        {
            var warns = entry.StartsWith(Warning, StringComparison.Ordinal);
            var text = warns ? entry.Substring(1) : entry;
            var split = text.IndexOf(BeforeName);
            if (split > 0)
                favorites.Add(new WGPlayerPanelFavorite(text.Substring(0, split), text.Substring(split + 1), warns));
        }

        return favorites;
    }

    public bool IsFavorite(string key)
    {
        return Favorites().Any(favorite => favorite.Key == key);
    }

    /// <summary>Pins a tool to the Quick Actions, or takes it off, and saves the choice.</summary>
    public void ToggleFavorite(WGPlayerPanelTool tool)
    {
        var favorites = Favorites();
        if (favorites.RemoveAll(favorite => favorite.Key == tool.Key) == 0)
            favorites.Add(new WGPlayerPanelFavorite(tool.Key, tool.Name, tool.Warns));

        var entries = new List<string>();
        foreach (var favorite in favorites)
        {
            entries.Add($"{(favorite.Warns ? Warning : string.Empty)}{favorite.Key}|{favorite.Name}");
        }

        _cfg.SetCVar(WGPlayerPanelCVars.Favorites, string.Join(";", entries));
        _cfg.SaveToFile();
        FavoritesChanged?.Invoke();
    }
}
