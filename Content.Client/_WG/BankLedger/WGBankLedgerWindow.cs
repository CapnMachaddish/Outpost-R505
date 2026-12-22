using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._WG.PdaUi;
using Content.Shared._WG.BankLedger;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.BankLedger;

/// <summary>
/// The bank ledger the PDA balance opens (#1347), in the PDA's own window and palette: the character's own account on
/// one tab, and their company's ledger on another while they are in one.
/// </summary>
public sealed class WGBankLedgerWindow : PdaOsWindow
{
    private readonly IResourceCache _cache;
    private readonly PdaIconButton _personalTab;
    private readonly PdaIconButton _companyTab;
    private readonly ScrollContainer _personalView;
    private readonly ScrollContainer _companyView;
    private readonly PdaSection _personal;
    private readonly PdaSection _company;

    public WGBankLedgerWindow()
    {
        _cache = IoCManager.Resolve<IResourceCache>();
        SetTitle(Loc.GetString("wg-bank-ledger-title"));
        Header.Visible = false;
        MinSize = new Vector2(480, 360);
        SetSize = new Vector2(540, 440);

        _personalTab = new PdaIconButton { LabelText = Loc.GetString("wg-bank-ledger-personal"), MinHeight = 24 };
        _companyTab = new PdaIconButton { LabelText = Loc.GetString("wg-bank-ledger-company"), MinHeight = 24, Visible = false };
        _personalTab.OnPressed += _ => Select(false);
        _companyTab.OnPressed += _ => Select(true);

        var tabStrip = PdaPalette.PanelTexture(_cache, "tab_panel.png", 3);
        tabStrip.SetContentMarginOverride(StyleBox.Margin.All, 0);
        var tabs = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(4, 0) };
        tabs.AddChild(_personalTab);
        tabs.AddChild(_companyTab);
        ContentsContainer.AddChild(new PanelContainer
        {
            PanelOverride = tabStrip,
            HorizontalExpand = true,
            SetHeight = 26,
            Children = { tabs },
        });

        _personal = new PdaSection { Title = Loc.GetString("wg-bank-ledger-personal"), VerticalExpand = true };
        _company = new PdaSection { Title = Loc.GetString("wg-bank-ledger-company"), VerticalExpand = true };
        _personalView = View(_personal);
        _companyView = View(_company);
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(6, 4, 6, 6),
        };
        body.AddChild(_personalView);
        body.AddChild(_companyView);
        ContentsContainer.AddChild(body);

        _personal.Body.AddChild(Notice(Loc.GetString("wg-bank-ledger-loading")));
        Select(false);
    }

    /// <summary>Shows the rows the server sent.</summary>
    public void Update(WGBankLedgerEvent ledger)
    {
        _personal.Body.RemoveAllChildren();
        if (ledger.Personal.Count == 0)
            _personal.Body.AddChild(Notice(Loc.GetString("wg-bank-ledger-empty")));

        foreach (var row in ledger.Personal)
        {
            var what = Loc.GetString("wg-bank-ledger-kind-" + row.Kind.ToString().ToLowerInvariant());
            if (row.Note.Length > 0)
                what = Loc.GetString("wg-bank-ledger-kind-note", ("kind", what), ("note", row.Note));
            _personal.Body.AddChild(Row(row.Time, what, row.Amount, row.BalanceAfter));
        }

        _companyTab.Visible = ledger.Company != null;
        _company.Body.RemoveAllChildren();
        if (ledger.Company is not { } company)
        {
            if (_companyView.Visible)
                Select(false);
            return;
        }

        if (company.Count == 0)
            _company.Body.AddChild(Notice(Loc.GetString("wg-bank-ledger-empty")));

        foreach (var entry in company)
        {
            var what = Loc.GetString("wg-company-ledger-kind-" + entry.Kind.ToString().ToLowerInvariant());
            var who = string.Join(", ", new[] { entry.Actor, entry.Note }.Where(s => s.Length > 0));
            if (who.Length > 0)
                what = Loc.GetString("wg-bank-ledger-kind-note", ("kind", what), ("note", who));
            _company.Body.AddChild(Row(entry.Time, what, entry.Amount, entry.BalanceAfter));
        }
    }

    private void Select(bool company)
    {
        _personalTab.IsCurrent = !company;
        _companyTab.IsCurrent = company;
        _personalView.Visible = !company;
        _companyView.Visible = company;
    }

    private Control Row(DateTime time, string what, long amount, long balance)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            MinHeight = 22,
            Margin = new Thickness(0, 0, 0, 2),
        };
        row.AddChild(Cell(time.ToLocalTime().ToString("dd MMM HH:mm", CultureInfo.CurrentCulture), 10, PdaPalette.TextMuted, 92));
        var detail = Cell(what, 11, PdaPalette.TextSoft, 0);
        detail.HorizontalExpand = true;
        detail.ClipText = true;
        row.AddChild(detail);
        var change = Cell((amount > 0 ? "+" : string.Empty) + amount.ToString("N0", CultureInfo.CurrentCulture), 11,
            amount >= 0 ? PdaPalette.Good : PdaPalette.Bad, 80);
        change.Align = Label.AlignMode.Right;
        row.AddChild(change);
        var after = Cell(balance.ToString("N0", CultureInfo.CurrentCulture), 11, PdaPalette.Text, 90);
        after.Align = Label.AlignMode.Right;
        row.AddChild(after);
        return row;
    }

    private Label Cell(string text, int size, Color color, float width)
    {
        return new Label
        {
            Text = text,
            FontOverride = PdaPalette.Mono(_cache, size),
            FontColorOverride = color,
            MinWidth = width,
            VerticalAlignment = VAlignment.Center,
        };
    }

    private static Label Notice(string text)
    {
        return new Label
        {
            Text = text,
            FontColorOverride = PdaPalette.TextMuted,
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(0, 8),
        };
    }

    private static ScrollContainer View(Control content)
    {
        var scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(content);
        return scroll;
    }
}
