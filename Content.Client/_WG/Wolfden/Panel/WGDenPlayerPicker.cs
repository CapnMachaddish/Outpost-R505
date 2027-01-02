using System.Linq;
using Content.Client.Administration.Systems;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Administration;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>A dropdown of everybody who is on the server, from the list staff have already. It asks the server for nothing.</summary>
public sealed partial class WGDenPlayerPicker : Control
{
    [Dependency] private IEntityManager _entMan = default!;

    private readonly WGDenPicker _list;

    public event Action? OnPicked;

    public WGDenPlayerPicker(float width)
    {
        IoCManager.InjectDependencies(this);
        _list = WGDenPanelDesk.Picker(width);
        _list.OnPicked += () => OnPicked?.Invoke();
        AddChild(_list);
        Fill(new List<PlayerInfo>());
    }

    /// <summary>The username of who is picked, or empty.</summary>
    public string Picked => _list.Picked;

    /// <summary>Picks nobody.</summary>
    public void Clear() => _list.Pick(string.Empty);

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (!_entMan.TrySystem<AdminSystem>(out var admins))
            return;

        admins.PlayerListChanged += Fill;
        Fill(admins.PlayerList.ToList());
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_entMan.TrySystem<AdminSystem>(out var admins))
            admins.PlayerListChanged -= Fill;
    }

    private void Fill(List<PlayerInfo> players)
    {
        _list.Fill(players.Where(player => player.Connected).OrderBy(player => player.Username, StringComparer.OrdinalIgnoreCase)
            .Select(player => new WGDenChoice(player.Username, player.CharacterName.Length > 0 ? $"{player.Username} ({player.CharacterName})" : player.Username)), "wg-den-panel-pick-player");
    }
}
