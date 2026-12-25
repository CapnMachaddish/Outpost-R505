using System.Linq;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.Software;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.Synthetics;

/// <summary>The core's section: its memory, a row for each program in the library, and what other Synths offer.</summary>
public sealed partial class WGChassisPanelWindow
{
    private const int MemoryGaugeWidth = 12;

    private readonly List<ProgramRow> _programRows = new();
    private readonly List<(NetEntity From, string Program)> _offerRows = new();
    private Label _memory = default!;
    private Label _memoryState = default!;
    private Label _heatLimb = default!;
    private Label _copying = default!;
    private Label _offersHeading = default!;
    private BoxContainer _programHost = default!;
    private BoxContainer _offerHost = default!;
    private Button _heatNext = default!;
    private Button _copyStop = default!;

    /// <summary>The library's load and close buttons, in the order the state listed the programs.</summary>
    public IEnumerable<BaseButton> ProgramControls => _programRows.Select(row => row.Toggle);

    partial void BuildSoftware(BoxContainer host)
    {
        host.AddChild(Heading(Loc.GetString("wg-software-ui-heading")));
        _memory = FittingLine(host, bold: true);
        _memory.ToolTip = Wrap(Loc.GetString("wg-software-ui-tip-memory"));
        _memoryState = FittingLine(host);

        _programHost = RowHost(host);

        _heatLimb = FittingLine(host, Cyan);
        _heatNext = FittingButton(FittingRow(host), "wg-software-ui-heat-next", Loc.GetString("wg-software-ui-tip-heat"), () => new WGHeatLimbMessage());

        _copying = FittingLine(host, Good);
        _copyStop = FittingButton(FittingRow(host), "wg-software-ui-stop", Loc.GetString("wg-software-ui-tip-stop"), () => new WGProgramStopMessage());

        _offersHeading = FittingLine(host, AmberDim);
        _offersHeading.Text = Loc.GetString("wg-software-ui-offers");
        _offerHost = RowHost(host);
    }

    partial void UpdateSoftware(WGSynthPanelState state)
    {
        var software = state.Software;
        SyncPrograms(software);
        SyncOffers(software);
        _memoryState.Visible = software != null;
        _heatLimb.Visible = _heatNext.Visible = software?.HeatLimb != null;
        _copying.Visible = _copyStop.Visible = software != null && software.Copying.Length > 0;
        _offersHeading.Visible = software != null && software.Offers.Count > 0;
        if (software == null)
        {
            _memory.Text = Loc.GetString("wg-software-ui-none");
            _memory.FontColorOverride = AmberDim;
            return;
        }

        var share = software.Blocks > 0 ? software.Used / (float) software.Blocks : 0f;
        _memory.Text = Loc.GetString("wg-software-ui-memory",
            ("gauge", Gauge(share, MemoryGaugeWidth)), ("used", software.Used), ("max", software.Blocks));
        _memory.FontColorOverride = Cyan;

        var loading = software.Loading.Length > 0;
        _memoryState.Text = loading
            ? Loc.GetString("wg-software-ui-loading", ("program", software.Loading.ToUpperInvariant()), ("seconds", (int) MathF.Ceiling(software.LoadLeft)))
            : Loc.GetString("wg-software-ui-idle");
        _memoryState.FontColorOverride = loading ? Good : AmberDim;

        if (software.HeatLimb is { } limb)
        {
            var name = limb.Length > 0 ? limb.ToUpperInvariant() : Loc.GetString("wg-software-ui-heat-none");
            _heatLimb.Text = Loc.GetString("wg-software-ui-heat", ("limb", name));
        }

        _copying.Text = Loc.GetString("wg-software-ui-copying", ("program", software.Copying.ToUpperInvariant()),
            ("name", software.CopyFrom.ToUpperInvariant()), ("seconds", (int) MathF.Ceiling(software.CopyLeft)));
    }

    private static BoxContainer RowHost(BoxContainer host)
    {
        var rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 2 };
        host.AddChild(rows);
        return rows;
    }

    /// <summary>Rows are rebuilt only when the library itself changes, so a press is never lost to an update.</summary>
    private void SyncPrograms(WGSoftwareEntry? software)
    {
        var programs = software?.Programs ?? new List<WGProgramEntry>();
        if (!_programRows.Select(row => row.Id).SequenceEqual(programs.Select(program => program.Id)))
        {
            _programHost.RemoveAllChildren();
            _programRows.Clear();
            foreach (var program in programs)
                _programRows.Add(AddProgram(program));
        }

        for (var i = 0; i < programs.Count; i++)
        {
            var row = _programRows[i];
            var program = programs[i];
            row.Running = program.Running;
            row.Offered = program.Offered;
            row.State.Text = Loc.GetString(program.Running ? "wg-software-ui-running" : "wg-software-ui-closed");
            row.State.FontColorOverride = program.Running ? Good : AmberDim;
            row.Toggle.Text = Loc.GetString(program.Running ? "wg-software-ui-close" : "wg-software-ui-load");
            row.Offer.Text = Loc.GetString(program.Offered ? "wg-software-ui-unoffer" : "wg-software-ui-offer");
            SetEnabled(row.Toggle, program.Running || program.Fits && software!.Loading.Length == 0);
        }
    }

    private ProgramRow AddProgram(WGProgramEntry program)
    {
        var id = program.Id;
        var line = FittingRow(_programHost);
        var name = Text(Loc.GetString("wg-software-ui-program", ("program", program.Name.ToUpperInvariant()), ("blocks", program.Blocks)), 11, bold: true);
        name.SetWidth = 200;
        name.ClipText = true;
        name.ToolTip = Wrap(program.Description);
        Hoverable(name);
        line.AddChild(name);

        var state = Text(string.Empty, 11, AmberDim);
        state.HorizontalExpand = true;
        line.AddChild(state);

        ProgramRow row = default!;
        var toggle = FittingButton(line, "wg-software-ui-load", Loc.GetString("wg-software-ui-tip-load"),
            () => row.Running ? new WGProgramCloseMessage(id) : new WGProgramLoadMessage(id));
        var offer = FittingButton(line, "wg-software-ui-offer", Loc.GetString("wg-software-ui-tip-offer"),
            () => new WGProgramOfferMessage(id, !row.Offered));
        toggle.MinWidth = 80;
        offer.MinWidth = 100;
        row = new ProgramRow(id, state, toggle, offer);
        return row;
    }

    private void SyncOffers(WGSoftwareEntry? software)
    {
        var offers = software?.Offers ?? new List<WGProgramOfferEntry>();
        if (_offerRows.SequenceEqual(offers.Select(offer => (offer.From, offer.Program))))
            return;

        _offerHost.RemoveAllChildren();
        _offerRows.Clear();
        foreach (var offer in offers)
        {
            var from = offer.From;
            _offerRows.Add((from, offer.Program));
            var line = FittingRow(_offerHost);
            var text = Text(Loc.GetString("wg-software-ui-offer-line", ("program", offer.Program.ToUpperInvariant()), ("name", offer.Name.ToUpperInvariant())), 11);
            text.HorizontalExpand = true;
            text.ClipText = true;
            line.AddChild(text);
            FittingButton(line, "wg-software-ui-ask", Loc.GetString("wg-software-ui-tip-ask"), () => new WGProgramTakeMessage(from)).MinWidth = 80;
        }
    }

    private sealed class ProgramRow(string id, Label state, Button toggle, Button offer)
    {
        public readonly string Id = id;
        public readonly Label State = state;
        public readonly Button Toggle = toggle;
        public readonly Button Offer = offer;
        public bool Running;
        public bool Offered;
    }
}
