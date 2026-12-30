using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Guidebook;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Shared._WG.Mentors;
using Content.Shared.Guidebook;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary>
/// The Mentoring page from the Esc menu, one scrolling page of headed sections: progress toward the hours, what stops
/// an application, the Discord link, the Code of Conduct and the button that opens the form; for mentors their status
/// with Resign or Reactivate; for a waiting application, Withdraw; for staff with Moderator, Staff Testing.
/// </summary>
public sealed class MentoringWindow : DefaultWindow
{
    public static readonly ProtoId<GuideEntryPrototype> CodeOfConduct = "WGMentorCodeOfConduct";

    private static readonly MentorTier[] Tiers = { MentorTier.Trainee, MentorTier.Mentor, MentorTier.Senior };

    /// <summary>Apply for Mentor was pressed: open the form.</summary>
    public event Action? ApplyFormPressed;

    public event Action<MentorPageAction>? ActionPressed;

    /// <summary>Join or Leave in Staff Testing, with the tier picked.</summary>
    public event Action<MentorPageAction, MentorTier>? StaffActionPressed;

    private readonly Label _loading;
    private readonly BoxContainer _page = MentorUi.Column(4);
    private readonly Label _statusHeading;
    private readonly RichTextLabel _status = MentorUi.Text("");
    private readonly BoxContainer _progressBox = MentorUi.Column();
    private readonly ProgressBar _progress = new() { MinHeight = 14, HorizontalExpand = true, MinValue = 0 };
    private readonly Label _progressText = new() { StyleClasses = { "LabelSubText" } };
    private readonly BoxContainer _mentorActions = MentorUi.Row();
    private readonly WGWarnButton _resign = new();
    private readonly Button _reactivate = new();
    private readonly WGWarnButton _withdraw = new();

    private readonly BoxContainer _requirements = MentorUi.Column();
    private readonly BoxContainer _checklist = MentorUi.Column();

    private readonly BoxContainer _discordSection = MentorUi.Column();
    private readonly RichTextLabel _discord = MentorUi.Text("");
    private readonly Button _link = new();

    private readonly BoxContainer _codeBody = MentorUi.Column(4);
    private bool _codeLoaded;

    private readonly BoxContainer _applySection = MentorUi.Column(4);
    private readonly Button _openForm = new();

    private readonly BoxContainer _staffSection = MentorUi.Column(4);
    private readonly RichTextLabel _staffLeaveFirst = MentorUi.Text(Loc.GetString("wg-mentor-page-staff-leave-first"), MentorUi.Warm);
    private readonly OptionButton _staffTier = new() { HorizontalExpand = true };

    public MentoringWindow()
    {
        Title = Loc.GetString("wg-mentor-page-title");
        MinSize = new Vector2(460, 420);
        SetSize = new Vector2(560, 640);

        var root = MentorUi.Column(4);
        root.Margin = new Thickness(8, 4, 8, 8);
        root.AddChild(MentorUi.Text(Loc.GetString("wg-mentor-page-intro")));

        _loading = MentorUi.Note(Loc.GetString("wg-mentor-page-loading"));
        _loading.Margin = new Thickness(0, 8, 0, 0);
        root.AddChild(_loading);
        root.AddChild(_page);

        // Status, with progress toward the hours for applicants, Resign or Reactivate for mentors, Withdraw while waiting.
        _statusHeading = MentorUi.Heading("");
        _page.AddChild(_statusHeading);
        _page.AddChild(_status);
        _progressBox.AddChild(_progress);
        _progressBox.AddChild(_progressText);
        _page.AddChild(_progressBox);

        _reactivate.Text = Loc.GetString("wg-mentor-page-reactivate");
        _reactivate.StyleClasses.Add("OpenRight");
        _reactivate.OnPressed += _ => ActionPressed?.Invoke(MentorPageAction.Reactivate);
        _resign.Text = Loc.GetString("wg-mentor-page-resign");
        _resign.StyleClasses.Add("OpenLeft");
        _resign.OnConfirmed += _ => ActionPressed?.Invoke(MentorPageAction.Resign);
        _mentorActions.Margin = new Thickness(0, 4, 0, 0);
        _mentorActions.AddChild(_reactivate);
        _mentorActions.AddChild(_resign);
        _page.AddChild(_mentorActions);

        _withdraw.Text = Loc.GetString("wg-mentor-page-withdraw");
        _withdraw.Warning = Loc.GetString("wg-mentor-page-withdraw-warning");
        _withdraw.ToolTip = Loc.GetString("wg-mentor-page-withdraw-tooltip");
        _withdraw.StyleClasses.Add("OpenBoth");
        _withdraw.HorizontalAlignment = HAlignment.Left;
        _withdraw.Margin = new Thickness(0, 4, 0, 0);
        _withdraw.OnConfirmed += _ => ActionPressed?.Invoke(MentorPageAction.Withdraw);
        _page.AddChild(_withdraw);

        // What an application needs, met or not.
        _requirements.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-page-section-requirements")));
        _requirements.AddChild(_checklist);
        _page.AddChild(_requirements);

        // Discord.
        _discordSection.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-page-section-discord")));
        var discordRow = MentorUi.Row();
        discordRow.SeparationOverride = 6;
        discordRow.AddChild(_discord);
        _link.Text = Loc.GetString("wg-mentor-page-link");
        _link.StyleClasses.Add("OpenBoth");
        _link.VerticalAlignment = VAlignment.Center;
        _link.OnPressed += _ => ActionPressed?.Invoke(MentorPageAction.LinkDiscord);
        discordRow.AddChild(_link);
        _discordSection.AddChild(discordRow);
        _page.AddChild(_discordSection);

        // The Code of Conduct, read in place; its text loads the first time it opens.
        _page.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-page-section-code")));
        var guidebook = new Button
        {
            Text = Loc.GetString("wg-mentor-page-open-guidebook"),
            StyleClasses = { "OpenBoth" },
            HorizontalAlignment = HAlignment.Left,
        };
        guidebook.OnPressed += _ => IoCManager.Resolve<IUserInterfaceManager>()
            .GetUIController<GuidebookUIController>()
            .OpenGuidebook(selected: CodeOfConduct);
        _codeBody.AddChild(guidebook);
        var codeBody = new CollapsibleBody { Margin = new Thickness(8, 4, 0, 0) };
        codeBody.AddChild(_codeBody);
        var codeHeading = new CollapsibleHeading(Loc.GetString("wg-mentor-page-read-code"));
        codeHeading.OnToggled += args =>
        {
            if (args.Pressed)
                LoadCode();
        };
        _page.AddChild(new Collapsible(codeHeading, codeBody));

        // Applying: the form opens in its own window.
        _applySection.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-page-section-apply")));
        _openForm.Text = Loc.GetString("wg-mentor-page-open-form");
        _openForm.StyleClasses.Add("OpenBoth");
        _openForm.HorizontalAlignment = HAlignment.Left;
        _openForm.OnPressed += _ => ApplyFormPressed?.Invoke();
        _applySection.AddChild(_openForm);
        _page.AddChild(_applySection);

        // Staff Testing: join at a tier or leave, skipping the requirements and leaving no record.
        _staffSection.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-page-section-staff")));
        _staffSection.AddChild(MentorUi.Text(Loc.GetString("wg-mentor-page-staff-help"), Color.Gray));
        _staffSection.AddChild(_staffLeaveFirst);
        foreach (var tier in Tiers)
        {
            _staffTier.AddItem(TierName(tier), (int) tier);
        }

        _staffTier.OnItemSelected += args => _staffTier.SelectId(args.Id);
        var join = MentorUi.Action(Loc.GetString("wg-mentor-page-staff-join"));
        join.ToolTip = Loc.GetString("wg-mentor-page-staff-join-tooltip");
        join.OnPressed += _ => StaffActionPressed?.Invoke(MentorPageAction.StaffJoin, (MentorTier) _staffTier.SelectedId);
        var leave = MentorUi.Action(Loc.GetString("wg-mentor-page-staff-leave"));
        leave.ToolTip = Loc.GetString("wg-mentor-page-staff-leave-tooltip");
        leave.OnPressed += _ => StaffActionPressed?.Invoke(MentorPageAction.StaffLeave, (MentorTier) _staffTier.SelectedId);
        var staffRow = new GridContainer { Columns = 3, HorizontalExpand = true, Margin = new Thickness(0, 2, 0, 0) };
        staffRow.AddChild(_staffTier);
        staffRow.AddChild(join);
        staffRow.AddChild(leave);
        _staffSection.AddChild(staffRow);
        _page.AddChild(_staffSection);

        Contents.AddChild(MentorUi.Scroll(root));
        _page.Visible = false;
        _staffSection.Visible = false;
    }

    public void SetState(WGMentorPageStateEvent state)
    {
        var apply = state.Status == MentorPageStatus.Apply;
        var mentor = state.Status is MentorPageStatus.Active or MentorPageStatus.Inactive or MentorPageStatus.Suspended;

        // Mentors switched off: one line, nothing else.
        _loading.Visible = state.Status == MentorPageStatus.Disabled;
        _loading.Text = Loc.GetString("wg-mentor-page-disabled");
        _page.Visible = state.Status != MentorPageStatus.Disabled;

        _statusHeading.Text = Loc.GetString(apply ? "wg-mentor-page-section-progress" : "wg-mentor-page-section-status");
        _status.SetMessage(FormattedMessage.FromUnformatted(state.Status switch
        {
            MentorPageStatus.Apply => Loc.GetString("wg-mentor-page-progress",
                ("hours", (int) state.Hours), ("needed", (int) state.NeededHours)),
            MentorPageStatus.Pending => Loc.GetString("wg-mentor-page-pending"),
            MentorPageStatus.Active => Loc.GetString("wg-mentor-page-status", ("tier", TierName(state.Tier))),
            MentorPageStatus.Inactive => Loc.GetString("wg-mentor-page-inactive"),
            MentorPageStatus.Suspended => SuspendedText(state),
            _ => "",
        }));

        // Progress toward the hours.
        var enough = state.Hours >= state.NeededHours;
        _progressBox.Visible = apply && state.NeededHours > 0;
        _progress.MaxValue = Math.Max(state.NeededHours, 1);
        _progress.Value = Math.Min(state.Hours, _progress.MaxValue);
        _progress.ForegroundStyleBoxOverride = enough ? new StyleBoxFlat { BackgroundColor = MentorUi.Good } : null;
        _progressText.Text = Loc.GetString("wg-mentor-page-hours",
            ("hours", (int) state.Hours), ("needed", (int) state.NeededHours));

        // Resign or Reactivate; Withdraw.
        _mentorActions.Visible = mentor;
        _resign.Warning = Loc.GetString("wg-mentor-page-resign-warning", ("days", state.ReapplyDays));
        _resign.ToolTip = Loc.GetString("wg-mentor-page-resign-tooltip", ("days", state.ReapplyDays));
        _reactivate.Disabled = state.Status != MentorPageStatus.Inactive;
        _reactivate.ToolTip = Loc.GetString(state.Status == MentorPageStatus.Inactive
            ? "wg-mentor-page-reactivate-tooltip"
            : "wg-mentor-page-reactivate-unavailable");
        _withdraw.Visible = state.Status == MentorPageStatus.Pending;

        // The checklist: hours, bans and record always; a mentor ban or a reapply wait only when they apply.
        _requirements.Visible = apply;
        _checklist.RemoveAllChildren();
        Check(!state.Blocks.Contains(MentorBlock.Hours), MentorBlock.Hours, state,
            Loc.GetString("wg-mentor-page-met-hours", ("needed", (int) state.NeededHours)));
        Check(!state.Blocks.Contains(MentorBlock.Ban), MentorBlock.Ban, state, Loc.GetString("wg-mentor-page-met-ban"));
        Check(!state.Blocks.Contains(MentorBlock.Record), MentorBlock.Record, state,
            Loc.GetString("wg-mentor-page-met-record", ("days", state.CleanDays)));
        if (state.Blocks.Contains(MentorBlock.MentorBan))
            Check(false, MentorBlock.MentorBan, state, "");
        if (state.Blocks.Contains(MentorBlock.Reapply))
            Check(false, MentorBlock.Reapply, state, "");

        // Why the last application was turned down, while that is the latest word on it.
        if (apply && !string.IsNullOrWhiteSpace(state.DenialReason))
            _checklist.AddChild(MentorUi.Text(Loc.GetString("wg-mentor-page-denial-reason", ("reason", state.DenialReason)), MentorUi.Warm));

        // Discord.
        _discord.SetMessage(FormattedMessage.FromUnformatted(state.Discord == MentorDiscordState.Linked
            ? Loc.GetString("wg-mentor-page-discord-linked")
            : Loc.GetString("wg-mentor-page-discord-unlinked")));
        _discordSection.Visible = state.Discord != MentorDiscordState.Unavailable;
        _link.Visible = state.Discord == MentorDiscordState.Unlinked;

        // Apply for Mentor opens the form once nothing blocks an application. Staff may open it past the
        // requirements to test, with the checklist above still showing what a player would see.
        _applySection.Visible = apply;
        var blocked = state.Blocks.Count > 0;
        _openForm.Disabled = blocked && !state.StaffBypass;
        _openForm.ToolTip = !blocked ? null
            : Loc.GetString(state.StaffBypass ? "wg-mentor-page-apply-staff" : "wg-mentor-page-apply-blocked");

        // On the roster, Staff leave first to test applying.
        _staffSection.Visible = state.StaffBypass;
        _staffLeaveFirst.Visible = mentor;
    }

    private static string SuspendedText(WGMentorPageStateEvent state)
    {
        if (!state.SuspensionBanActive)
            return Loc.GetString("wg-mentor-suspended-ended");

        return state.SuspensionUntil is { } until
            ? Loc.GetString("wg-mentor-suspended-until", ("until", Local(until)))
            : Loc.GetString("wg-mentor-suspended-permanent");
    }

    /// <summary>One checklist line: green when met, warm with what's missing when not.</summary>
    private void Check(bool met, MentorBlock block, WGMentorPageStateEvent state, string metText)
    {
        var text = met ? metText : BlockText(block, state);
        var line = MentorUi.Text(Loc.GetString("wg-mentor-page-check", ("text", text)), met ? MentorUi.Good : MentorUi.Warm);
        _checklist.AddChild(line);
    }

    /// <summary>Adds the Code of Conduct's guidebook text above the guidebook button, once.</summary>
    private void LoadCode()
    {
        if (_codeLoaded)
            return;

        _codeLoaded = true;
        var document = MentorUi.Column(4);
        IoCManager.Resolve<DocumentParsingManager>().TryAddMarkup(document, CodeOfConduct);
        _codeBody.AddChild(document);
        document.SetPositionFirst();
    }

    private static string BlockText(MentorBlock block, WGMentorPageStateEvent state)
    {
        return block switch
        {
            MentorBlock.Hours => Loc.GetString("wg-mentor-page-no-hours", ("needed", (int) state.NeededHours)),
            MentorBlock.Ban => Loc.GetString("wg-mentor-page-no-ban"),
            MentorBlock.MentorBan => state.MentorBanUntil is { } until
                ? Loc.GetString("wg-mentor-page-no-mentor-ban", ("until", Local(until)))
                : Loc.GetString("wg-mentor-page-no-mentor-ban-permanent"),
            MentorBlock.Record => Loc.GetString("wg-mentor-page-no-record", ("days", state.CleanDays)),
            _ => Loc.GetString("wg-mentor-page-no-reapply",
                ("date", state.ReapplyAfter is { } after ? Local(after) : "")),
        };
    }

    /// <summary>A server time, which is UTC, in the player's own time zone.</summary>
    public static string Local(DateTime utc)
    {
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    }

    public static string TierName(MentorTier tier)
    {
        return Loc.GetString(tier switch
        {
            MentorTier.Senior => "wg-mentor-tier-senior",
            MentorTier.Mentor => "wg-mentor-tier-mentor",
            _ => "wg-mentor-tier-trainee",
        });
    }
}
