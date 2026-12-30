using System.Linq;
using Content.Shared._WG.RaceSynth.Software;
using Robust.Client.UserInterface.Controls;
using static Content.Client._WG.Synthetics.WGChassisPanelWindow;
using static Content.Client._WG.Wolfmed.Autodoc.AutodocStyle;

namespace Content.Client._WG.RaceSynth;

/// <summary>
/// The SOFTWARE section: a core's memory, a row for each program in its library, and what others offer over Trinary. The chassis
/// panel and the program window both hold one.
/// </summary>
public sealed class WGSoftwareSection : BoxContainer
{
    private const int MemoryGaugeWidth = 12;

    private readonly List<ProgramRow> _programRows = new();
    private readonly List<(NetEntity From, string Program)> _offerRows = new();
    private readonly Label _memory;
    private readonly Label _memoryState;
    private readonly Label _empty;
    private readonly Label _heatLimb;
    private readonly Label _copying;
    private readonly Label _offersHeading;
    private readonly Label _unlinked;
    private readonly BoxContainer _programHost;
    private readonly BoxContainer _offerHost;
    private readonly Button _heatNext;
    private readonly Button _copyStop;

    /// <summary>Raised with a message for the server from any control.</summary>
    public event Action<BoundUserInterfaceMessage>? OnMessage;

    /// <summary>The library's load and close buttons, in the order the state listed the programs.</summary>
    public IEnumerable<BaseButton> ProgramControls => _programRows.Select(row => row.Toggle);

    /// <summary>The library's offer buttons, in the same order.</summary>
    public IEnumerable<BaseButton> OfferControls => _programRows.Select(row => row.Offer);

    public WGSoftwareSection()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 2;

        AddChild(Heading(Loc.GetString("wg-software-ui-heading")));
        _memory = FittingLine(this, Cyan, true);
        _memoryState = FittingLine(this);

        _empty = FittingLine(this, AmberDim);
        _empty.Text = Loc.GetString("wg-software-ui-empty");
        _programHost = RowHost();

        _heatLimb = FittingLine(this, Cyan);
        _heatNext = SendButton(FittingRow(this), "wg-software-ui-heat-next", "wg-software-ui-tip-heat", () => new WGHeatLimbMessage());

        _copying = FittingLine(this, Good);
        _copyStop = SendButton(FittingRow(this), "wg-software-ui-stop", "wg-software-ui-tip-stop", () => new WGProgramStopMessage());

        _offersHeading = FittingLine(this, AmberDim);
        _offersHeading.Text = Loc.GetString("wg-software-ui-offers");
        _offerHost = RowHost();

        _unlinked = FittingLine(this, AmberDim);
        _unlinked.Text = Loc.GetString("wg-software-ui-unlinked");
        _unlinked.ToolTip = Wrap(Loc.GetString("wg-software-ui-tip-unlinked"));
    }

    /// <summary>Shows a core. Without one the whole section is gone.</summary>
    public void Update(WGSoftwareEntry? software)
    {
        Visible = software != null;
        SyncPrograms(software);
        SyncOffers(software);
        if (software == null)
            return;

        _empty.Visible = software.Programs.Count == 0;
        _heatLimb.Visible = _heatNext.Visible = software.HeatLimb != null;
        _copying.Visible = _copyStop.Visible = software.Copying.Length > 0;
        _offersHeading.Visible = software.Offers.Count > 0;
        _unlinked.Visible = !software.Linked;

        var share = software.Blocks > 0 ? software.Used / (float) software.Blocks : 0f;
        _memory.Text = Loc.GetString("wg-software-ui-memory",
            ("gauge", Gauge(share, MemoryGaugeWidth)), ("used", software.Used), ("max", software.Blocks));
        _memory.ToolTip = Wrap(Loc.GetString(software.Flesh ? "wg-software-ui-tip-memory-flesh" : "wg-software-ui-tip-memory"));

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

    private BoxContainer RowHost()
    {
        var rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 2 };
        AddChild(rows);
        return rows;
    }

    private Button SendButton(BoxContainer row, string text, string tip, Func<BoundUserInterfaceMessage> message)
    {
        return SectionButton(row, text, Loc.GetString(tip), () => OnMessage?.Invoke(message()));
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
            var refused = !program.Running && program.Refusal.Length > 0;
            row.Running = program.Running;
            row.Offered = program.Offered;
            row.State.Text = refused ? program.Refusal : Loc.GetString(program.Running ? "wg-software-ui-running" : "wg-software-ui-closed");
            row.State.FontColorOverride = program.Running ? Good : AmberDim;
            row.State.ToolTip = refused ? Wrap(program.RefusalTip) : null;
            row.Toggle.Text = Loc.GetString(program.Running ? "wg-software-ui-close" : "wg-software-ui-load");
            row.Offer.Text = Loc.GetString(program.Offered ? "wg-software-ui-unoffer" : "wg-software-ui-offer");
            row.Offer.Visible = software!.Linked || program.Offered;
            SetEnabled(row.Toggle, program.Running || !refused && program.Fits && software.Loading.Length == 0);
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
        state.ClipText = true;
        Hoverable(state);
        line.AddChild(state);

        ProgramRow row = default!;
        var toggle = SendButton(line, "wg-software-ui-load", "wg-software-ui-tip-load",
            () => row.Running ? new WGProgramCloseMessage(id) : new WGProgramLoadMessage(id));
        var offer = SendButton(line, "wg-software-ui-offer", "wg-software-ui-tip-offer",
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
            SendButton(line, "wg-software-ui-ask", "wg-software-ui-tip-ask", () => new WGProgramTakeMessage(from)).MinWidth = 80;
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
