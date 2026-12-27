using Content.Shared._WG.ThrusterControl;

namespace Content.Client.Shuttles.BUI;

public sealed partial class ShuttleConsoleBoundUserInterface
{
    private void WgEnginesOpen()
    {
        if (_window != null)
            _window.EngineSwitchRequested += (enabled, bank, engine) => SendMessage(new WGEngineSwitchMessage(enabled, bank, engine));
    }

    private void WgEnginesReceive(BoundUserInterfaceMessage message)
    {
        if (message is WGEngineListMessage list)
            _window?.UpdateEngines(list.Engines);
    }
}
