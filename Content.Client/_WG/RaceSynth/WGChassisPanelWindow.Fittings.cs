using Content.Client._WG.Wolfmed.Autodoc;
using Content.Shared._WG.RaceSynth;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.Synthetics;

/// <summary>
/// The FITTINGS tab: the parts only a Synth or an IPC has, and the programs a core runs. It is added with the first state
/// that has any, so no other chassis shows it. Each part builds and fills its own section in its own file.
/// </summary>
public sealed partial class WGChassisPanelWindow
{
    /// <summary>The player had this tab open last, so the next panel opens on it.</summary>
    private static bool _fittingsOpen;

    private TerminalScroll? _fittingsScroll;

    /// <summary>Raised with a message for the server from any control on the tab.</summary>
    public event Action<BoundUserInterfaceMessage>? OnFitting;

    /// <summary>Whether the panel has the tab.</summary>
    public bool HasFittings => _fittingsScroll != null;

    partial void BuildSoftware(BoxContainer tab);
    partial void BuildSpareBay(BoxContainer host);
    partial void BuildCoil(BoxContainer host);
    partial void BuildConverter(BoxContainer host);
    partial void UpdateSoftware(WGSynthPanelState state);
    partial void UpdateSpareBay(WGSynthPanelState state);
    partial void UpdateCoil(WGSynthPanelState state);
    partial void UpdateConverter(WGSynthPanelState state);

    private void UpdateFittings(WGSynthPanelState? state)
    {
        if (state == null)
            return;

        if (_fittingsScroll == null)
            AddFittingsTab();

        UpdateSoftware(state);
        UpdateSpareBay(state);
        UpdateCoil(state);
        UpdateConverter(state);
    }

    private void AddFittingsTab()
    {
        var host = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 2,
        };

        BuildSoftware(host);
        BuildSpareBay(host);
        BuildCoil(host);
        BuildConverter(host);

        _fittingsScroll = new TerminalScroll { HScrollEnabled = false, MinHeight = TabMinHeight };
        _fittingsScroll.AddChild(host);
        Tabs.AddChild(_fittingsScroll);
        TabContainer.SetTabTitle(_fittingsScroll, Loc.GetString("wg-synth-ui-tab"));

        var index = Tabs.ChildCount - 1;
        var reopen = _fittingsOpen;
        Tabs.OnTabChanged += tab => _fittingsOpen = tab == index;
        if (reopen)
            Tabs.CurrentTab = index;
    }

    /// <summary>A line of readout that wraps nothing and takes the mouse, so it can have a tip.</summary>
    internal static Label FittingLine(BoxContainer host, Color? colour = null, bool bold = false)
    {
        var line = Text(string.Empty, 11, colour ?? Amber, bold);
        line.HorizontalExpand = true;
        line.ClipText = true;
        Hoverable(line);
        host.AddChild(line);
        return line;
    }

    /// <summary>A row for a section's buttons.</summary>
    internal static BoxContainer FittingRow(BoxContainer host)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Margin = new Thickness(0, 2, 0, 4),
        };
        host.AddChild(row);
        return row;
    }

    private Button FittingButton(BoxContainer row, string text, string tip, Func<BoundUserInterfaceMessage?> message)
    {
        return SectionButton(row, text, tip, () =>
        {
            if (message() is { } sent)
                OnFitting?.Invoke(sent);
        });
    }

    /// <summary>A flat button with a tip, for a section on any window.</summary>
    internal static Button SectionButton(BoxContainer row, string text, string tip, Action press)
    {
        var button = FlatButton(Loc.GetString(text));
        button.MinWidth = 130;
        button.ToolTip = Wrap(tip);
        button.OnPressed += _ => press();
        row.AddChild(button);
        return button;
    }
}
