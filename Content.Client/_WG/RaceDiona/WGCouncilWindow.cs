using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.RaceDiona;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.RaceDiona;

/// <summary>
/// The seats of a council, and what can be done with the body. It is built anew only when something in it has changed, so a button that
/// waits for its second press isn't taken away.
/// </summary>
public sealed class WGCouncilWindow : FancyWindow
{
    private static readonly int[] Times = { 5, 15, 30, 0 };

    private readonly BoxContainer _root;
    private string? _shown;

    public event Action<BoundUserInterfaceMessage>? OnSend;

    public WGCouncilWindow()
    {
        Title = Loc.GetString("wg-diona-council-title");
        SetSize = new Vector2(520, 560);
        MinSize = new Vector2(420, 320);
        _root = WGCouncilControls.Column();
        ContentsContainer.AddChild(new ScrollContainer { HScrollEnabled = false, Children = { _root } });
    }

    public void UpdateState(WGCouncilState state)
    {
        var looks = $"{state.Borrower} {state.Inward} {state.Asked} "
                    + string.Join(";", state.Seats.Select(seat => $"{seat.Part} {seat.Status} {seat.Hushed} {seat.Walks} {seat.Owner} {seat.Offerable}"));
        if (looks == _shown)
            return;

        _shown = looks;
        _root.RemoveAllChildren();
        if (state.Borrower)
        {
            _root.AddChild(WGCouncilControls.Say(Loc.GetString("wg-diona-council-borrower-intro")));
            _root.AddChild(Send("wg-diona-council-borrower-back", new WGGiveBodyBackMessage()));
            return;
        }

        _root.AddChild(WGCouncilControls.Say(Loc.GetString("wg-diona-council-intro")));
        foreach (var seat in state.Seats)
        {
            AddSeat(seat);
        }

        _root.AddChild(Send(state.Inward ? "wg-diona-council-button-outward" : "wg-diona-council-button-inward", new WGSpeakInwardMessage()));

        var taken = state.Seats.Where(seat => seat.Offerable).ToList();
        if (taken.Count == 0)
            return;

        _root.AddChild(new Label { Text = Loc.GetString("wg-diona-council-hand-title"), StyleClasses = { "LabelHeading" } });
        _root.AddChild(WGCouncilControls.Say(Loc.GetString("wg-diona-council-hand-intro")));
        if (state.Asked != null)
        {
            _root.AddChild(WGCouncilControls.Say(Loc.GetString("wg-diona-council-hand-asked")));
            return;
        }

        foreach (var seat in taken)
        {
            AddOffer(seat.Part);
        }
    }

    private void AddSeat(WGSeatInfo seat)
    {
        var status = seat.Owner ? "former" : seat.Status.ToString().ToLowerInvariant();
        var row = WGCouncilControls.Row();
        row.AddChild(new Label
        {
            Text = $"{Loc.GetString(PartKey(seat.Part))}: {Loc.GetString($"wg-diona-council-status-{status}")}",
            HorizontalExpand = true,
            ClipText = true,
        });
        _root.AddChild(row);

        var buttons = WGCouncilControls.Row();
        if (seat.Status == WGSeatStatus.Closed)
        {
            buttons.AddChild(Send("wg-diona-council-button-open", new WGSeatOrderMessage(seat.Part, WGSeatOrder.Open)));
        }
        else
        {
            if (!seat.Owner)
                buttons.AddChild(Send("wg-diona-council-button-empty", new WGSeatOrderMessage(seat.Part, WGSeatOrder.Empty)));
            buttons.AddChild(Send(seat.Hushed ? "wg-diona-council-button-unhush" : "wg-diona-council-button-hush", new WGSeatOrderMessage(seat.Part, WGSeatOrder.Hush)));
            var walks = Send("wg-diona-council-button-walk", new WGSeatOrderMessage(seat.Part, WGSeatOrder.Walk));
            walks.ToggleMode = true;
            walks.Pressed = seat.Walks;
            walks.ToolTip = Loc.GetString("wg-diona-council-button-walk-tooltip");
            buttons.AddChild(walks);
        }

        _root.AddChild(buttons);
    }

    private void AddOffer(WGNymphPart part)
    {
        _root.AddChild(new Label { Text = Loc.GetString(PartKey(part)), StyleClasses = { "LabelSubText" } });
        var times = new GridContainer { Columns = 2 };
        foreach (var minutes in Times)
        {
            var button = new Button
            {
                Text = minutes == 0 ? Loc.GetString("wg-diona-council-hand-open") : Loc.GetString("wg-diona-council-hand-minutes", ("minutes", minutes)),
                HorizontalExpand = true,
            };
            button.OnPressed += _ => OnSend?.Invoke(new WGOfferBodyMessage(part, minutes, false));
            times.AddChild(button);
        }

        _root.AddChild(times);
        var good = new WGWarnButton { Text = Loc.GetString("wg-diona-council-hand-good"), Warning = Loc.GetString("wg-diona-council-hand-good-warning") };
        good.OnConfirmed += _ => OnSend?.Invoke(new WGOfferBodyMessage(part, 0, true));
        _root.AddChild(good);
    }

    private static string PartKey(WGNymphPart part)
    {
        return $"wg-diona-council-part-{part.ToString().ToLowerInvariant()}";
    }

    private Button Send(string text, BoundUserInterfaceMessage message)
    {
        var button = new Button { Text = Loc.GetString(text) };
        button.OnPressed += _ => OnSend?.Invoke(message);
        return button;
    }
}

/// <summary>What a mind in a seat has been offered, or the way back to a body it has lent.</summary>
public sealed class WGCouncilSeatWindow : FancyWindow
{
    private readonly BoxContainer _root;

    public event Action<BoundUserInterfaceMessage>? OnSend;

    public WGCouncilSeatWindow()
    {
        Title = Loc.GetString("wg-diona-council-seat-title");
        SetSize = new Vector2(420, 220);
        MinSize = new Vector2(320, 160);
        _root = WGCouncilControls.Column();
        ContentsContainer.AddChild(_root);
    }

    public void UpdateState(WGCouncilSeatState state)
    {
        _root.RemoveAllChildren();
        if (state.CanTakeBack)
        {
            var back = new Button { Text = Loc.GetString("wg-diona-council-seat-back") };
            back.OnPressed += _ => OnSend?.Invoke(new WGTakeBodyBackMessage());
            _root.AddChild(back);
            return;
        }

        if (!state.Offered)
        {
            _root.AddChild(WGCouncilControls.Say(Loc.GetString("wg-diona-council-seat-nothing", ("body", state.Body))));
            return;
        }

        var key = state.ForGood ? "wg-diona-council-seat-given" : state.Minutes == 0 ? "wg-diona-council-seat-lent-open" : "wg-diona-council-seat-lent";
        _root.AddChild(WGCouncilControls.Say(Loc.GetString(key, ("body", state.Body), ("minutes", state.Minutes))));
        var buttons = WGCouncilControls.Row();
        if (state.ForGood)
        {
            var yes = new WGWarnButton { Text = Loc.GetString("wg-diona-council-seat-yes"), Warning = Loc.GetString("wg-diona-council-seat-given-warning") };
            yes.OnConfirmed += _ => OnSend?.Invoke(new WGAnswerOfferMessage(true));
            buttons.AddChild(yes);
        }
        else
        {
            var yes = new Button { Text = Loc.GetString("wg-diona-council-seat-yes") };
            yes.OnPressed += _ => OnSend?.Invoke(new WGAnswerOfferMessage(true));
            buttons.AddChild(yes);
        }

        var no = new Button { Text = Loc.GetString("wg-diona-council-seat-no") };
        no.OnPressed += _ => OnSend?.Invoke(new WGAnswerOfferMessage(false));
        buttons.AddChild(no);
        _root.AddChild(buttons);
    }
}

/// <summary>What both windows are made of.</summary>
internal static class WGCouncilControls
{
    public static BoxContainer Column()
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            HorizontalExpand = true,
        };
    }

    public static BoxContainer Row()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
    }

    public static RichTextLabel Say(string text)
    {
        var label = new RichTextLabel();
        label.SetMessage(text);
        return label;
    }
}
