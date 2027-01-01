using System.Linq;
using Content.Client._WG.RaceSynth;
using Content.Shared._WG.RaceSynth;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Synthetics;

/// <summary>The programs on the panel of a chassis whose core runs any.</summary>
public sealed partial class WGChassisPanelWindow
{
    private WGSoftwareSection? _software;

    /// <summary>Whether the section shows at all.</summary>
    public bool HasSoftware => _software is { Visible: true };

    /// <summary>The library's load and close buttons, in the order the state listed the programs.</summary>
    public IEnumerable<BaseButton> ProgramControls => _software?.ProgramControls ?? Enumerable.Empty<BaseButton>();

    partial void BuildSoftware(BoxContainer tab)
    {
        _software = new WGSoftwareSection();
        _software.OnMessage += message => OnFitting?.Invoke(message);
        tab.AddChild(_software);
    }

    partial void UpdateSoftware(WGSynthPanelState state) => _software?.Update(state.Software);
}
