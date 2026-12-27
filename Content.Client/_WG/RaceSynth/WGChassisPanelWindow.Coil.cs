using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.Synthetics;

/// <summary>The energy coil's section: how full it is, whether it is dangerous, and what it runs.</summary>
public sealed partial class WGChassisPanelWindow
{
    private const int CoilGaugeWidth = 20;

    private Label _coilCharge = default!;
    private Label _coilState = default!;
    private Label _coilUse = default!;
    private Button _coilToCell = default!;

    /// <summary>Moves charge from the coil into the chassis's own cell.</summary>
    public BaseButton CoilToCellControl => _coilToCell;

    partial void BuildCoil(BoxContainer host)
    {
        host.AddChild(Heading(Loc.GetString("wg-coil-ui-heading")));
        _coilCharge = FittingLine(host, bold: true);
        _coilCharge.ToolTip = Wrap(Loc.GetString("wg-coil-ui-tip-charge"));
        _coilState = FittingLine(host);
        _coilUse = FittingLine(host, Cyan);

        var row = FittingRow(host);
        _coilToCell = FittingButton(row, "wg-coil-ui-to-cell", Loc.GetString("wg-coil-ui-tip-to-cell"), () => new WGCoilToCellMessage());
    }

    partial void UpdateCoil(WGSynthPanelState state)
    {
        var coil = state.Coil;
        _coilState.Visible = coil != null;
        SetEnabled(_coilToCell, coil is { Charge: > 0f });
        if (coil == null)
        {
            _coilCharge.Text = Loc.GetString("wg-coil-ui-none");
            _coilCharge.FontColorOverride = AmberDim;
            _coilUse.Visible = false;
            return;
        }

        var share = coil.MaxCharge > 0f ? coil.Charge / coil.MaxCharge : 0f;
        _coilCharge.Text = Loc.GetString("wg-coil-ui-charge",
            ("gauge", Gauge(share, CoilGaugeWidth)),
            ("charge", (int) MathF.Round(coil.Charge)),
            ("max", (int) coil.MaxCharge));
        _coilCharge.FontColorOverride = coil.Hot ? Alert : Cyan;
        _coilState.Text = Loc.GetString(coil.Hot ? "wg-coil-ui-hot" : "wg-coil-ui-cold");
        _coilState.FontColorOverride = coil.Hot ? Alert : Good;

        _coilUse.Visible = coil.Feeding.Length > 0 || coil.WeaponWait > 0f;
        _coilUse.Text = coil.Feeding.Length > 0
            ? Loc.GetString("wg-coil-ui-feeding", ("machine", coil.Feeding.ToUpperInvariant()))
            : Loc.GetString("wg-coil-ui-weapon", ("seconds", (int) MathF.Ceiling(coil.WeaponWait)));
    }
}
