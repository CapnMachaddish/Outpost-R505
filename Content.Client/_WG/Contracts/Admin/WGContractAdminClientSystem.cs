using Content.Shared._WG.Contracts;

namespace Content.Client._WG.Contracts.Admin;

/// <summary>Opens the admin contracts window when told, sends its requests, and keeps it refreshed while it is open.</summary>
public sealed class WGContractAdminClientSystem : EntitySystem
{
    private const float PollInterval = 2f;

    /// <summary>Raised with each state the server sends; the window subscribes while open.</summary>
    public event Action<WGContractAdminState>? Received;

    private float _pollTimer;
    private WGContractAdminWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGContractAdminState>(state => Received?.Invoke(state));
        SubscribeNetworkEvent<WGContractAdminOpenEvent>(_ => Open());
    }

    /// <summary>Opens the window, or brings it forward if it is open.</summary>
    public void Open()
    {
        if (_window is { IsOpen: true })
        {
            _window.MoveToFront();
            return;
        }

        _window = new WGContractAdminWindow();
        _window.OpenCentered();
    }

    /// <summary>Keeps the window last opened, from the admin menu as well, so the command brings it forward.</summary>
    public void Track(WGContractAdminWindow window)
    {
        _window = window;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (Received == null)
        {
            _pollTimer = 0f;
            return;
        }

        _pollTimer += frameTime;
        if (_pollTimer < PollInterval)
            return;

        _pollTimer = 0f;
        Send(new WGContractAdminRequest());
    }

    /// <summary>Sends a request to the server, which answers with the state.</summary>
    public void Send(WGContractAdminRequest request)
    {
        RaiseNetworkEvent(request);
    }
}
