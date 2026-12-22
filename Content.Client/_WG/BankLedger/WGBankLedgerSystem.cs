using Content.Shared._WG.BankLedger;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._WG.BankLedger;

/// <summary>
/// Opens the bank ledger from the PDA balance and fills it from the server (#1347), and opens staff ledger windows for
/// other players from the Player Panel.
/// </summary>
public sealed partial class WGBankLedgerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long to wait for an answer before asking again. The server drops requests less than a second apart.</summary>
    private static readonly TimeSpan AskInterval = TimeSpan.FromSeconds(2);

    /// <summary>Whether the open window still waits for its rows.</summary>
    private bool _waiting;
    private TimeSpan _nextAsk;
    private WGBankLedgerWindow? _window;
    private readonly Dictionary<NetUserId, WGBankLedgerAdminWindow> _adminWindows = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGBankLedgerEvent>(OnLedger);
        SubscribeNetworkEvent<WGBankLedgerAdminEvent>(OnAdminLedger);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
        foreach (var window in new List<WGBankLedgerAdminWindow>(_adminWindows.Values))
            window.Close();
    }

    /// <summary>Opens the ledger, or brings it forward, and asks for the newest rows.</summary>
    public void Open()
    {
        if (_window == null)
        {
            _window = new WGBankLedgerWindow();
            _window.OnClose += () => _window = null;
            _window.OpenCentered();
        }
        else
        {
            _window.MoveToFront();
        }

        _waiting = true;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_window == null || !_waiting || _timing.RealTime < _nextAsk)
            return;

        _nextAsk = _timing.RealTime + AskInterval;
        RaiseNetworkEvent(new WGBankLedgerRequestEvent());
    }

    /// <summary>Opens a player's ledger for staff, or brings it forward, and asks the server for it.</summary>
    public void OpenAdmin(NetUserId player, string name)
    {
        if (_adminWindows.TryGetValue(player, out var window))
        {
            window.MoveToFront();
        }
        else
        {
            window = new WGBankLedgerAdminWindow(player, name);
            window.OnClose += () => _adminWindows.Remove(player);
            window.OnRequested += slot => RaiseNetworkEvent(new WGBankLedgerAdminRequestEvent(player, slot));
            _adminWindows[player] = window;
            window.OpenCentered();
        }

        window.Request(null);
    }

    private void OnLedger(WGBankLedgerEvent ev)
    {
        _waiting = false;
        _window?.Update(ev);
    }

    private void OnAdminLedger(WGBankLedgerAdminEvent ev)
    {
        if (_adminWindows.TryGetValue(ev.Player, out var window))
            window.Update(ev);
    }
}
