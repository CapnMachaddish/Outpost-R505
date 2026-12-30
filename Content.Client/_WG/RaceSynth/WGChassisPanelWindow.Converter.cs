using System.Linq;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.Workshop;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.Synthetics;

/// <summary>The converter's section: the store, and a row to print or forget for each learned pattern.</summary>
public sealed partial class WGChassisPanelWindow
{
    private const float SheetUnits = 100f;

    private readonly List<PatternRow> _patternRows = new();
    private Label _converterStock = default!;
    private Label _converterState = default!;
    private Label _converterCount = default!;
    private BoxContainer _patternHost = default!;
    private Button _converterEmpty = default!;

    /// <summary>The learned patterns' print buttons, in the order the state listed them.</summary>
    public IEnumerable<BaseButton> PrintControls => _patternRows.Select(row => row.Print);

    partial void BuildConverter(BoxContainer host)
    {
        host.AddChild(Heading(Loc.GetString("wg-converter-ui-heading")));
        _converterStock = FittingLine(host, bold: true);
        _converterStock.ToolTip = Wrap(Loc.GetString("wg-converter-ui-tip-stock"));
        _converterState = FittingLine(host);

        var row = FittingRow(host);
        _converterEmpty = FittingButton(row, "wg-converter-ui-empty", Loc.GetString("wg-converter-ui-tip-empty"), () => new WGConverterEmptyMessage());

        _converterCount = FittingLine(host, AmberDim);
        _patternHost = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 2 };
        host.AddChild(_patternHost);
    }

    partial void UpdateConverter(WGSynthPanelState state)
    {
        var converter = state.Converter;
        _converterState.Visible = _converterCount.Visible = converter != null;
        SetEnabled(_converterEmpty, converter != null && converter.Stock.Any(material => material.Amount >= SheetUnits));
        SyncPatterns(converter);
        if (converter == null)
        {
            _converterStock.Text = Loc.GetString("wg-converter-ui-none");
            _converterStock.FontColorOverride = AmberDim;
            return;
        }

        _converterStock.Text = Loc.GetString("wg-converter-ui-stock",
            ("total", Sheets(converter.Stock.Sum(material => material.Amount))),
            ("max", Sheets(converter.MaxStock)),
            ("materials", Materials(converter.Stock)));
        _converterStock.FontColorOverride = Amber;

        var printing = converter.Printing.Length > 0;
        _converterState.Text = printing
            ? Loc.GetString("wg-converter-ui-printing", ("item", converter.Printing.ToUpperInvariant()), ("seconds", (int) MathF.Ceiling(converter.Remaining)))
            : Loc.GetString("wg-converter-ui-idle");
        _converterState.FontColorOverride = printing ? Good : AmberDim;

        var count = Loc.GetString("wg-converter-ui-patterns", ("count", converter.Patterns.Count), ("max", converter.MaxPatterns));
        _converterCount.Text = converter.Patterns.Count > 0 ? count : Loc.GetString("wg-converter-ui-no-patterns");
    }

    /// <summary>Rows are rebuilt only when the patterns themselves change, so a press is never lost to an update.</summary>
    private void SyncPatterns(WGConverterEntry? converter)
    {
        var patterns = converter?.Patterns ?? new List<WGConverterPattern>();
        if (!_patternRows.Select(row => row.Recipe).SequenceEqual(patterns.Select(pattern => pattern.Recipe)))
        {
            _patternHost.RemoveAllChildren();
            _patternRows.Clear();
            foreach (var pattern in patterns)
                _patternRows.Add(AddPattern(pattern.Recipe, converter!.PrintCharge));
        }

        for (var i = 0; i < patterns.Count; i++)
        {
            var row = _patternRows[i];
            row.Name.Text = patterns[i].Name.ToUpperInvariant();
            row.Cost.Text = Loc.GetString("wg-converter-ui-cost",
                ("materials", Materials(patterns[i].Cost)), ("seconds", MathF.Round(patterns[i].Seconds, 1)));
            row.Cost.FontColorOverride = patterns[i].CanPrint ? AmberDim : Alert;
            SetEnabled(row.Print, patterns[i].CanPrint && converter!.Printing.Length == 0);
        }
    }

    private PatternRow AddPattern(string recipe, float charge)
    {
        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true, SeparationOverride = 6 };
        _patternHost.AddChild(line);

        var name = Text(string.Empty, 11, bold: true);
        name.SetWidth = 240;
        name.ClipText = true;
        line.AddChild(name);

        var cost = Text(string.Empty, 11, AmberDim);
        cost.HorizontalExpand = true;
        cost.ClipText = true;
        line.AddChild(cost);

        var print = FittingButton(line, "wg-converter-ui-print", Loc.GetString("wg-converter-ui-tip-print", ("charge", charge)), () => new WGConverterPrintMessage(recipe));
        var forget = FittingButton(line, "wg-converter-ui-forget", Loc.GetString("wg-converter-ui-tip-forget"), () => new WGConverterForgetMessage(recipe));
        print.MinWidth = forget.MinWidth = 80;
        return new PatternRow(recipe, name, cost, print);
    }

    private static float Sheets(int amount) => MathF.Round(amount / SheetUnits, 1);

    private static string Materials(IEnumerable<WGConverterMaterial> materials) => string.Join(", ", materials.Select(material =>
        Loc.GetString("wg-converter-ui-material", ("name", material.Name.ToUpperInvariant()), ("sheets", Sheets(material.Amount)))));

    private sealed class PatternRow(string recipe, Label name, Label cost, Button print)
    {
        public readonly string Recipe = recipe;
        public readonly Label Name = name;
        public readonly Label Cost = cost;
        public readonly Button Print = print;
    }
}
