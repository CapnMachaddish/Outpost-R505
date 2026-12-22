using Content.Client._WG.ThrusterControl;
using Content.Shared._WG.ThrusterControl;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Shuttles.UI;

public sealed partial class ShuttleConsoleWindow
{
    private WGEnginePage _wgEngines = default!;

    /// <summary>The pilot switches one engine, a bank, or every engine when neither is given.</summary>
    public event Action<bool, WGEngineBank?, NetEntity?>? EngineSwitchRequested;

    /// <summary>Adds the Engines tab and its page.</summary>
    private void WgEnginesInitialize()
    {
        var button = new Button
        {
            Name = "EngineModeButton", Text = Loc.GetString("wg-engines-tab"), ToggleMode = true,
            HorizontalExpand = true, VerticalExpand = true, Group = NavModeButton.Group,
        };
        button.AddStyleClass("ButtonSquare");
        button.OnPressed += _ => SwitchMode(ShuttleConsoleMode.Engines);
        ModeButtons.AddChild(button);
        _wgEngines = new WGEnginePage { Visible = false };
        _wgEngines.SwitchRequested += (enabled, bank, engine) => EngineSwitchRequested?.Invoke(enabled, bank, engine);
        Contents.AddChild(_wgEngines);
    }

    /// <summary>Shows the engines of the ship this console flies.</summary>
    public void UpdateEngines(WGEngineEntry[] engines) => _wgEngines.UpdateState(engines);
}
