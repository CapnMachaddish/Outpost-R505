using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.SpareBay;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.Synthetics;

/// <summary>The spare bay's section: the module, what it folds out, and the switch for it.</summary>
public sealed partial class WGChassisPanelWindow
{
    private Label _spareModule = default!;
    private Label _spareTools = default!;
    private Label _spareState = default!;
    private Button _spareFold = default!;
    private Button _sparePull = default!;
    private bool _spareOut;

    /// <summary>Folds the tools out or in.</summary>
    public BaseButton SpareFoldControl => _spareFold;

    partial void BuildSpareBay(BoxContainer host)
    {
        host.AddChild(Heading(Loc.GetString("wg-spare-ui-heading")));
        _spareModule = FittingLine(host, bold: true);
        _spareTools = FittingLine(host, AmberDim);
        _spareState = FittingLine(host);

        var row = FittingRow(host);
        _spareFold = FittingButton(row, "wg-spare-ui-fold-out", Loc.GetString("wg-spare-ui-tip-fold"), () => new WGSpareToolsMessage(!_spareOut));
        _sparePull = FittingButton(row, "wg-spare-ui-pull", Loc.GetString("wg-spare-ui-tip-pull"), () => new WGSparePullMessage());
    }

    partial void UpdateSpareBay(WGSynthPanelState state)
    {
        var spare = state.Spare;
        var fitted = spare is { Module.Length: > 0 };
        _spareOut = spare?.Out ?? false;

        _spareModule.Text = spare == null ? Loc.GetString("wg-spare-ui-no-cradle")
            : fitted ? Loc.GetString("wg-spare-ui-module", ("module", spare.Module.ToUpperInvariant()))
            : Loc.GetString("wg-spare-ui-no-module");
        _spareModule.FontColorOverride = fitted ? Amber : AmberDim;

        _spareTools.Visible = _spareState.Visible = fitted;
        if (spare != null && fitted)
        {
            var tools = string.Join(", ", spare.Tools).ToUpperInvariant();
            _spareTools.Text = Loc.GetString("wg-spare-ui-tools", ("tools", tools));
            _spareTools.ToolTip = Wrap(tools);
            _spareState.Text = spare.Out ? Loc.GetString("wg-spare-ui-state-out", ("rate", spare.DrawRate))
                : spare.Lock > 0f ? Loc.GetString("wg-spare-ui-state-locked", ("seconds", (int) MathF.Ceiling(spare.Lock)))
                : Loc.GetString("wg-spare-ui-state-in");
            _spareState.FontColorOverride = spare.Out ? Good : spare.Lock > 0f ? Alert : AmberDim;
        }

        _spareFold.Text = Loc.GetString(_spareOut ? "wg-spare-ui-fold-in" : "wg-spare-ui-fold-out");
        SetEnabled(_spareFold, fitted && (_spareOut || spare is { Lock: <= 0f }));
        SetEnabled(_sparePull, spare?.CanPull ?? false);
    }
}
