using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.RaceSynth;

/// <summary>The programs of someone without a chassis panel: the panel's SOFTWARE section in a small terminal of its own.</summary>
public sealed class WGProgramsWindow : FancyWindow
{
    /// <summary>The section, whose controls raise the messages for the server.</summary>
    public readonly WGSoftwareSection Section = new();

    public WGProgramsWindow()
    {
        Title = Loc.GetString("wg-software-window");
        MinSize = new Vector2(480, 240);
        SetSize = new Vector2(620, 360);
        HelpGuidebookIds = new List<ProtoId<GuideEntryPrototype>> { "Protogen" };

        var scroll = new TerminalScroll { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(Section);
        var backdrop = new PanelContainer { PanelOverride = Box(Screen, Border, 8f), HorizontalExpand = true, VerticalExpand = true };
        backdrop.AddChild(scroll);
        ContentsContainer.AddChild(backdrop);
    }

    public void Update(WGProgramsState state) => Section.Update(state.Software);
}
