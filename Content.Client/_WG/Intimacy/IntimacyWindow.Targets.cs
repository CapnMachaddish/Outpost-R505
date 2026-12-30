using System.Linq;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

internal sealed partial class IntimacyWindow
{
    private static readonly ConceptionRoute[] Routes =
        { ConceptionRoute.Vaginal, ConceptionRoute.Anal, ConceptionRoute.Oral, ConceptionRoute.Maw };

    private GenitalSlotFlags _focus;
    private GenitalSlotFlags _partnerFocus;

    /// <summary>Local highlight only, never included in the other player's view.</summary>
    internal NetEntity? SelectedVessel => _view is { MayClimax: true } view
        && view.Planned.Command == IntimacyCommand.FillVessel ? view.Planned.Vessel : null;

    private static string SiteName(GenitalSlotFlags site) => Loc.GetString($"wg-intimacy-site-{site}");
    private static string RouteName(ConceptionRoute route) => Loc.GetString(route switch
    {
        ConceptionRoute.Vaginal => "wg-intimacy-vaginal",
        ConceptionRoute.Anal => "wg-intimacy-anal",
        ConceptionRoute.Maw => "wg-intimacy-maw",
        _ => "wg-intimacy-oral",
    });

    /// <summary>The countdown names the outcome this participant will get.</summary>
    private void ShowCountdown(IntimacyView view, float remaining)
    {
        _climaxTimer.Text = Loc.GetString(view.Planned.Command == IntimacyCommand.FinishConceive
            ? "wg-intimacy-countdown-pregnancy" : "wg-intimacy-countdown",
            ("seconds", (int) Math.Ceiling(remaining)), ("destination", FinishName(view, view.Planned)));
        _climaxTimer.ToolTip = Loc.GetString("wg-intimacy-countdown-hint");
    }

    private GenitalSlotFlags Options(IntimacyView view, bool partner) => view.Phase == IntimacyPhase.Active
        ? partner ? view.NextPartnerFocus : view.NextFocus
        : partner ? view.PartnerFocus : view.Focus;

    /// <summary>The saved pick when both are possible. The server infers a single option.</summary>
    private GenitalSlotFlags Focus(IntimacyView view, bool partner)
    {
        if (Options(view, partner) != (GenitalSlotFlags.Penis | GenitalSlotFlags.Vagina))
            return GenitalSlotFlags.None;
        var picked = partner ? _partnerFocus : _focus;
        return picked == GenitalSlotFlags.None ? GenitalSlotFlags.Penis : picked;
    }

    /// <summary>One selector per participant, only when their anatomy offers a choice.</summary>
    private void FocusPicker(IntimacyView view, bool partner)
    {
        var selected = Focus(view, partner);
        if (selected == GenitalSlotFlags.None)
            return;

        _focusRow.AddChild(new Label { Text = Loc.GetString(partner ? "wg-intimacy-other-site" : "wg-intimacy-my-site") });
        var picker = new OptionButton { Name = partner ? "PartnerFocus" : "MyFocus", HorizontalExpand = true };
        picker.AddItem(SiteName(GenitalSlotFlags.Penis), (int) GenitalSlotFlags.Penis);
        picker.AddItem(SiteName(GenitalSlotFlags.Vagina), (int) GenitalSlotFlags.Vagina);
        picker.SelectId((int) selected);
        picker.OnItemSelected += args =>
        {
            picker.SelectId(args.Id);
            if (partner)
                _partnerFocus = (GenitalSlotFlags) args.Id;
            else
                _focus = (GenitalSlotFlags) args.Id;
        };
        _focusRow.AddChild(picker);
    }

    private static string FinishName(IntimacyView view, InteractionFinish finish) => finish.Command switch
    {
        IntimacyCommand.SelfFace => Loc.GetString("wg-intimacy-self-face"),
        IntimacyCommand.FinishOnFloor => Loc.GetString("wg-intimacy-floor", ("units", view.FloorUnits)),
        IntimacyCommand.FinishExternal => Loc.GetString("wg-intimacy-partner-body"),
        IntimacyCommand.FinishFace => Loc.GetString("wg-intimacy-partner-face"),
        IntimacyCommand.FinishInternal => Loc.GetString("wg-intimacy-partner-route", ("route", RouteName(finish.Route))),
        IntimacyCommand.FinishConceive => Loc.GetString("wg-intimacy-conceive-route", ("route", RouteName(finish.Route))),
        IntimacyCommand.FinishEggs => Loc.GetString("wg-intimacy-finish-eggs"),
        IntimacyCommand.FillVessel when view.Vessels.FirstOrDefault(v => v.Id == finish.Vessel) is { Units: > 0 } vessel
            => Loc.GetString("wg-intimacy-vessel", ("name", vessel.Name), ("units", vessel.Units)),
        _ => Loc.GetString(view.DepositsFluid ? "wg-intimacy-self-body" : "wg-intimacy-self-only"),
    };

    private string _finishKey = string.Empty;

    /// <summary>The destination can be set at any time. The countdown only needs it when it runs out.</summary>
    private void UpdateFinish(IntimacyView view)
    {
        _finishPlate.Visible = view.MayClimax && !view.Single;
        _climaxRemaining = view.ClimaxIn;
        _climaxTimer.Visible = _climaxRemaining > 0 && _climaxRemaining < _remaining;
        if (_climaxTimer.Visible)
            ShowCountdown(view, _climaxRemaining);
        var key = string.Join('|', new object?[] { view.MayClimax, view.CanClimax, view.Finish, view.Planned, view.HoldBackCost,
            view.DepositsFluid, view.CanSelfFace, view.FloorUnits, view.CanFinishExternal, view.CanFinishFace, view.Routes,
            view.FinishRoutes, view.CanFinishEggs, string.Join(',', view.Vessels) });
        if (key == _finishKey)
            return;
        _finishKey = key;
        _finishRow.RemoveAllChildren();
        if (!view.MayClimax)
            return;

        var choices = new List<InteractionFinish> { new(IntimacyCommand.None), new(IntimacyCommand.Climax) };
        if (view.CanSelfFace)
            choices.Add(new InteractionFinish(IntimacyCommand.SelfFace));
        if (view.FloorUnits > 0)
            choices.Add(new InteractionFinish(IntimacyCommand.FinishOnFloor));
        if (view.CanFinishExternal)
            choices.Add(new InteractionFinish(IntimacyCommand.FinishExternal));
        if (view.CanFinishFace)
            choices.Add(new InteractionFinish(IntimacyCommand.FinishFace));
        if (view.CanFinishEggs)
            choices.Add(new InteractionFinish(IntimacyCommand.FinishEggs));
        foreach (var route in Routes)
        {
            if ((view.Routes & route) != 0)
                choices.Add(new InteractionFinish(IntimacyCommand.FinishConceive, route));
            if ((view.FinishRoutes & route) != 0)
                choices.Add(new InteractionFinish(IntimacyCommand.FinishInternal, route));
        }
        foreach (var vessel in view.Vessels)
            choices.Add(new InteractionFinish(IntimacyCommand.FillVessel, Vessel: vessel.Id));

        var picker = new OptionButton
        {
            Name = "ClimaxDestination", HorizontalExpand = true, ToolTip = Loc.GetString("wg-intimacy-destination-hint"),
        };
        for (var i = 0; i < choices.Count; i++)
            picker.AddItem(i == 0 ? Loc.GetString("wg-intimacy-destination-auto") : FinishName(view, choices[i]), i);
        picker.SelectId(Math.Max(0, choices.IndexOf(view.Finish)));
        picker.OnItemSelected += args =>
        {
            picker.SelectId(args.Id);
            _send(new IntimacyRequest(Revision, IntimacyCommand.SetFinish, finish: choices[args.Id]));
        };
        _finishRow.AddChild(new Label { Text = Loc.GetString("wg-intimacy-destination"), VerticalAlignment = VAlignment.Center });
        _finishRow.AddChild(picker);

        var plan = view.Planned;
        void Send() => _send(new IntimacyRequest(Revision, plan.Command, route: plan.Route, vessel: plan.Vessel));
        Button finish;
        if (plan.Command is IntimacyCommand.FinishConceive or IntimacyCommand.FinishEggs)
        {
            var warn = new WGWarnButton { Warning = Loc.GetString(plan.Command == IntimacyCommand.FinishEggs
                ? "wg-intimacy-finish-eggs-warning" : "wg-intimacy-conceive-warning") };
            warn.OnConfirmed += _ => Send();
            finish = warn;
        }
        else
        {
            finish = new Button
            {
                ToolTip = Loc.GetString(plan.Command switch
                {
                    IntimacyCommand.FinishOnFloor => "wg-intimacy-spill-warning",
                    IntimacyCommand.FillVessel => "wg-intimacy-fill-warning",
                    _ => view.Solo ? "wg-intimacy-climax-solo-hint" : "wg-intimacy-climax-hint",
                }),
            };
            finish.OnPressed += _ => Send();
        }
        finish.Name = "FinishNow";
        finish.Text = Loc.GetString("wg-intimacy-climax");
        finish.Disabled = !view.CanClimax;
        _finishRow.AddChild(finish);

        var hold = new Button
        {
            Name = "HoldBack",
            Text = Loc.GetString("wg-intimacy-hold-back"),
            ToolTip = Loc.GetString("wg-intimacy-hold-back-hint", ("cost", view.HoldBackCost)),
            Disabled = view.HoldBackCost == 0,
        };
        hold.OnPressed += _ => _send(new IntimacyRequest(Revision, IntimacyCommand.HoldBack));
        _finishRow.AddChild(hold);
    }
}
