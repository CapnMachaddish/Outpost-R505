using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.BankLedger;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;

namespace Content.Client._WG.BankLedger;

/// <summary>
/// A player's bank ledger for staff (#1347): every stored row of one of their characters, and that character's company
/// as its owner would see it.
/// </summary>
public sealed class WGBankLedgerAdminWindow : DefaultWindow
{
    private static readonly Color In = Color.FromHex("#7FD67F");
    private static readonly Color Out = Color.FromHex("#E07C6C");

    /// <summary>Raised to ask the server for a character's ledger; null is the one the player is on.</summary>
    public event Action<int?>? OnRequested;

    public readonly NetUserId Player;

    private readonly Label _summary = new() { HorizontalExpand = true };
    private readonly OptionButton _characters = new() { MinWidth = 220 };
    private readonly TabContainer _tabs = new() { VerticalExpand = true };
    private readonly BoxContainer _personal = Column();
    private readonly BoxContainer _company = Column();
    private readonly Button _retry = new() { Text = Loc.GetString("wg-bank-ledger-admin-retry"), Visible = false };

    /// <summary>The character asked for last. Answers about any other come too late to show.</summary>
    private int? _requested;

    public WGBankLedgerAdminWindow(NetUserId player, string name)
    {
        Player = player;
        Title = Loc.GetString("wg-bank-ledger-admin-title", ("player", name));
        MinSize = new Vector2(560, 420);
        SetSize = new Vector2(680, 560);

        var top = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        top.AddChild(_summary);
        top.AddChild(_retry);
        top.AddChild(_characters);
        _retry.OnPressed += _ => Request(_requested);
        _characters.OnItemSelected += args =>
        {
            _characters.SelectId(args.Id);
            if (args.Id != _requested)
                Request(args.Id);
        };

        _tabs.AddChild(Scroll(_personal));
        _tabs.AddChild(Scroll(_company));
        TabContainer.SetTabTitle(_tabs.GetChild(0), Loc.GetString("wg-bank-ledger-personal"));
        TabContainer.SetTabTitle(_tabs.GetChild(1), Loc.GetString("wg-bank-ledger-company"));
        _tabs.SetTabVisible(1, false);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        body.AddChild(top);
        body.AddChild(_tabs);
        Contents.AddChild(body);
    }

    /// <summary>Asks for a character's ledger, by slot; null is the one the player is on.</summary>
    public void Request(int? slot)
    {
        _requested = slot;
        _retry.Visible = false;
        _summary.Text = Loc.GetString("wg-bank-ledger-loading");
        OnRequested?.Invoke(slot);
    }

    /// <summary>Shows what the server sent.</summary>
    public void Update(WGBankLedgerAdminEvent view)
    {
        if (view.Requested != _requested)
            return;

        _retry.Visible = view.Failed;
        if (view.Failed)
        {
            // What is on screen belongs to another character, or is out of date.
            _summary.Text = Loc.GetString("wg-bank-ledger-admin-failed");
            _personal.RemoveAllChildren();
            _company.RemoveAllChildren();
            return;
        }

        _characters.Clear();
        foreach (var character in view.Characters)
            _characters.AddItem(Loc.GetString("wg-bank-ledger-admin-character", ("name", character.Name), ("slot", character.Slot)),
                character.Slot);
        _characters.SelectId(view.Slot);
        _summary.Text = Loc.GetString("wg-bank-ledger-admin-summary", ("player", view.PlayerName),
            ("balance", Money(view.Balance)), ("rows", view.Personal.Count));

        _personal.RemoveAllChildren();
        if (view.Personal.Count == 0)
            _personal.AddChild(new Label { Text = Loc.GetString("wg-bank-ledger-empty"), FontColorOverride = Color.Gray });
        foreach (var row in view.Personal)
        {
            var what = Loc.GetString("wg-bank-ledger-kind-" + row.Kind.ToString().ToLowerInvariant());
            if (row.Note.Length > 0)
                what = Loc.GetString("wg-bank-ledger-kind-note", ("kind", what), ("note", row.Note));
            _personal.AddChild(Row(row.Time, what, row.Amount, row.BalanceAfter));
        }

        _company.RemoveAllChildren();
        _tabs.SetTabVisible(1, view.Company != null);
        // The tab strip is only rebuilt on a measure, which a visibility change doesn't trigger.
        _tabs.InvalidateMeasure();
        if (view.Company is not { } company)
        {
            _tabs.CurrentTab = 0;
            return;
        }

        _company.AddChild(new Label
        {
            Text = Loc.GetString("wg-bank-ledger-admin-company", ("name", company.Name), ("tag", company.Tag),
                ("balance", Money(company.Balance)), ("members", company.Members.Count)),
        });
        foreach (var member in company.Members)
        {
            _company.AddChild(new Label
            {
                Text = Loc.GetString(member.Owner ? "wg-bank-ledger-admin-owner" : "wg-bank-ledger-admin-member",
                    ("name", member.Name), ("rank", member.Rank)),
                FontColorOverride = Color.LightGray,
                Margin = new Thickness(12, 0, 0, 0),
            });
        }
        _company.AddChild(new Control { MinHeight = 8 });

        if (company.Ledger.Count == 0)
            _company.AddChild(new Label { Text = Loc.GetString("wg-bank-ledger-empty"), FontColorOverride = Color.Gray });
        foreach (var entry in company.Ledger)
        {
            var what = Loc.GetString("wg-company-ledger-kind-" + entry.Kind.ToString().ToLowerInvariant());
            var who = string.Join(", ", new[] { entry.Actor, entry.Note }.Where(s => s.Length > 0));
            if (who.Length > 0)
                what = Loc.GetString("wg-bank-ledger-kind-note", ("kind", what), ("note", who));
            _company.AddChild(Row(entry.Time, what, entry.Amount, entry.BalanceAfter));
        }
    }

    private static Control Row(DateTime time, string what, long amount, long balance)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        row.AddChild(new Label
        {
            Text = time.ToLocalTime().ToString("dd MMM HH:mm", CultureInfo.CurrentCulture),
            MinWidth = 95,
            FontColorOverride = Color.Gray,
        });
        row.AddChild(new Label { Text = what, HorizontalExpand = true, ClipText = true });
        row.AddChild(new Label
        {
            Text = (amount > 0 ? "+" : string.Empty) + Money(amount),
            MinWidth = 90,
            Align = Label.AlignMode.Right,
            FontColorOverride = amount >= 0 ? In : Out,
        });
        row.AddChild(new Label { Text = Money(balance), MinWidth = 100, Align = Label.AlignMode.Right });
        return row;
    }

    private static string Money(long amount) => amount.ToString("N0", CultureInfo.CurrentCulture);

    private static BoxContainer Column()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2, Margin = new Thickness(4) };
    }

    private static ScrollContainer Scroll(Control content)
    {
        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        scroll.AddChild(content);
        return scroll;
    }
}
