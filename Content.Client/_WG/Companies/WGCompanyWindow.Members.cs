using System.Linq;
using Content.Client._WG.RoundSetup;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Companies;
using Content.Shared._WG.FactionLock;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Companies;

public sealed partial class WGCompanyWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    [Dependency] private IConfigurationManager _config = default!;

    private Robust.Shared.Network.NetUserId? _inviteTarget;

    /// <summary>Kept between renders, so the tree stays where it was scrolled.</summary>
    private readonly WGCompanyRankTree _rankTree = new();
    private readonly WolfgateNestedScrollContainer _rankScroll = new()
        { HScrollEnabled = true, ReturnMeasure = true, MaxHeight = 330, HorizontalExpand = true };
    /// <summary>The selected rank and its fields, below the tree.</summary>
    private BoxContainer _rankDetails = Column(8);
    /// <summary>The rank picked in the tree; the owner's is the company id negated.</summary>
    private int? _selectedRank;
    /// <summary>Whether the fields of a new rank are open under the selected one.</summary>
    private bool _addingRank;

    private static bool Has(WGCompanyDetail own, WGCompanyPermissions permission) => (own.YourPermissions & permission) == permission;

    private static bool IsOwner(WGCompanyDetail own) => own.YourProfile == own.OwnerProfile;

    /// <summary>A member's place in the rank tree: null for the owner, otherwise their rank's id.</summary>
    private static int? RankPlace(WGCompanyDetail own, int profile, int? rank) =>
        profile == own.OwnerProfile ? null : own.Ranks.FirstOrDefault(entry => entry.Id == rank)?.Id ?? WGCompanyPolicy.NoRank;

    private static int? YourPlace(WGCompanyDetail own) => RankPlace(own, own.YourProfile, own.YourRank);

    /// <summary>The rank each rank answers to, by id.</summary>
    private static Dictionary<int, int?> RankParents(WGCompanyDetail own) => own.Ranks.ToDictionary(rank => rank.Id, rank => rank.ParentId);

    /// <summary>Whether your rank manages a place in the tree, as the server decides it.</summary>
    private static bool Outranks(WGCompanyDetail own, int? place) => WGCompanyPolicy.Outranks(RankParents(own), YourPlace(own), place);

    private static string RankTitle(WGCompanyDetail own, int profile, int? rank) => profile == own.OwnerProfile
        ? own.OwnerRank?.Title ?? Text("owner") : own.Ranks.FirstOrDefault(entry => entry.Id == rank)?.Title ?? string.Empty;

    private Control BuildOverview(WGCompanyState state, WGCompanyDetail own)
    {
        var page = Column(10);
        foreach (var notice in own.Notices)
            page.AddChild(Card(BuildNotice(own, notice)));
        var identity = Column(4);
        identity.AddChild(new Label { Text = $"[{own.Tag}] {own.Name}", FontColorOverride = own.Colour, StyleClasses = { "LabelHeading" } });
        identity.AddChild(new Label { Text = Text("owned-by", ("name", own.OwnerName)) });
        identity.AddChild(new Label { Text = Text("your-rank", ("rank", RankTitle(own, own.YourProfile, own.YourRank))) });
        if (own.Ranks.FirstOrDefault(rank => rank.Id == own.YourRank) is { Wage: > 0 } paid)
        {
            var minutes = Math.Max(1, (WGCompanyPolicy.PayrollHourSeconds - own.UnpaidSeconds + 59) / 60);
            identity.AddChild(new Label { Text = Text("your-wage", ("amount", Credits(paid.Wage)), ("minutes", minutes)) });
        }
        var showRank = new CheckBox { Text = Text("show-rank-title"), ToolTip = Text("show-rank-title-help"), Pressed = _config.GetCVar(WGCompanyCVars.ShowRankTitle) };
        showRank.OnToggled += args =>
        {
            _config.SetCVar(WGCompanyCVars.ShowRankTitle, args.Pressed);
            _config.SaveToFile();
        };
        identity.AddChild(showRank);
        if (own.Description.Length > 0)
            identity.AddChild(Paragraph(own.Description));
        if (state.CanJoinRound)
        {
            var join = new Button { Text = Text("join-as-rank", ("rank", RankTitle(own, own.YourProfile, own.YourRank))), StyleClasses = { "ButtonAccept" } };
            join.OnPressed += _ => Send(WGCompanyAction.JoinAsRank, own.Id);
            identity.AddChild(join);
        }
        page.AddChild(Card(Row(Logo(own.Id, own.LogoVersion, 96), identity)));

        var crews = Column(6);
        crews.AddChild(Heading("crews"));
        crews.AddChild(Paragraph(Text("crews-help")));
        var setup = UserInterfaceManager.GetUIController<WGRoundSetupUIController>();
        var crewButtons = Row(Button("crews-browse", setup.OpenCrews));
        if (Has(own, WGCompanyPermissions.FieldCrew))
            crewButtons.AddChild(Button("crews-start", setup.OpenCreate));
        crews.AddChild(crewButtons);
        page.AddChild(Card(crews));

        var money = Column(6);
        money.AddChild(Heading("account"));
        money.AddChild(new Label { Text = Text("balance", ("amount", Credits(own.Balance))) });
        if (own.Frozen)
            money.AddChild(Paragraph(Text("frozen")));
        money.AddChild(new Label { Text = Text("your-bank", ("amount", Credits(state.CharacterBalance ?? 0))) });
        var deposit = Number(Text("amount"));
        money.AddChild(Row(deposit, Button("deposit", () =>
            Send(new WGCompanyRequest(WGCompanyAction.Deposit) { CompanyId = own.Id, Amount = ParseNumber(deposit) }), own.Frozen)));
        if (Has(own, WGCompanyPermissions.Withdraw))
        {
            var withdraw = Number(Text("amount"));
            money.AddChild(Row(withdraw, Button("withdraw", () =>
                Send(new WGCompanyRequest(WGCompanyAction.Withdraw) { CompanyId = own.Id, Amount = ParseNumber(withdraw) }), own.Frozen)));
            if (!IsOwner(own) && own.Ranks.FirstOrDefault(rank => rank.Id == own.YourRank) is { } yours)
                money.AddChild(new Label { Text = Text("withdraw-left", ("amount", Credits(Math.Max(0, yours.WithdrawCap - own.WithdrawnToday)))) });
        }
        page.AddChild(Card(money));

        if (Has(own, WGCompanyPermissions.Invite))
            page.AddChild(Card(BuildInvite(state, own)));

        page.AddChild(IsOwner(own) && own.Members.Length > 1
            ? Paragraph(Text("owner-leave-help"))
            : Confirm(own.Members.Length == 1 ? "leave-disband" : "leave", () => Send(WGCompanyAction.Leave, own.Id)));
        return page;
    }

    /// <summary>A staff warning with the owner's button to acknowledge it, or why the company is locked.</summary>
    private Control BuildNotice(WGCompanyDetail own, WGCompanyNotice notice)
    {
        var card = Column(6);
        var locked = notice.Kind == WGCompanyNoticeKind.Lock;
        card.AddChild(Heading(locked ? "notice-lock" : "notice-warning"));
        card.AddChild(Paragraph(notice.Text));
        if (!locked && IsOwner(own))
            card.AddChild(Row(Button("notice-acknowledge", () => Send(WGCompanyAction.AcknowledgeNotice, own.Id, notice.Id))));
        return card;
    }

    private Control BuildInvite(WGCompanyState state, WGCompanyDetail own)
    {
        var invite = Column(6);
        invite.AddChild(Heading("invite"));
        var targets = state.InviteTargets;
        if (targets.Length == 0)
            invite.AddChild(Paragraph(Text("invite-none")));
        else
        {
            var picker = new OptionButton { HorizontalExpand = true };
            for (var i = 0; i < targets.Length; i++)
                picker.AddItem(targets[i].Name, i);
            var selected = Math.Max(0, Array.FindIndex(targets, target => target.User == _inviteTarget));
            picker.SelectId(selected);
            _inviteTarget = targets[selected].User;
            picker.OnItemSelected += args =>
            {
                picker.SelectId(args.Id);
                _inviteTarget = targets[args.Id].User;
            };
            invite.AddChild(Row(picker, Button("invite-send", () =>
                Send(new WGCompanyRequest(WGCompanyAction.Invite) { CompanyId = own.Id, TargetUser = _inviteTarget }))));
        }
        if (own.Applications.Length > 0)
        {
            invite.AddChild(Heading("applications"));
            foreach (var applicant in own.Applications)
            {
                var wanted = own.Ranks.FirstOrDefault(rank => rank.Id == applicant.RankId)?.Title ?? Text("apply-any-rank");
                var entry = Column(4);
                entry.AddChild(Row(new Label { Text = Text("application-header", ("name", applicant.Name), ("rank", wanted)), HorizontalExpand = true },
                    Button("accept", () => Send(WGCompanyAction.AcceptApplication, own.Id, applicant.Profile)),
                    Button("reject", () => Send(WGCompanyAction.RejectApplication, own.Id, applicant.Profile))));
                entry.AddChild(applicant.Message.Length > 0
                    ? Paragraph(applicant.Message)
                    : new Label { Text = Text("application-no-message"), FontColorOverride = Color.Gray });
                invite.AddChild(Card(entry));
            }
        }
        return invite;
    }

    private Control BuildMembers(WGCompanyDetail own)
    {
        var page = Column(6);
        page.AddChild(Heading("members-count", ("count", own.Members.Length)));
        LineEdit? note = null;
        if (IsOwner(own))
        {
            note = new LineEdit { PlaceHolder = Text("pay-note"), HorizontalExpand = true, IsValid = text => text.Length <= WGCompanyPolicy.MaximumPaymentNote };
            page.AddChild(Paragraph(Text("pay-help")));
            page.AddChild(note);
        }
        foreach (var member in own.Members)
        {
            var row = Row(new Label
            {
                Text = Text(member.Online ? "member-online" : "member-offline", ("name", member.Name)),
                HorizontalExpand = true, FontColorOverride = member.Online ? Color.LightGreen : null,
            });
            var canManage = member.Profile != own.YourProfile && Outranks(own, RankPlace(own, member.Profile, member.Rank));
            if (canManage && Has(own, WGCompanyPermissions.SetRanks))
            {
                var ranks = own.Ranks.Where(rank => Outranks(own, rank.Id)).ToArray();
                var picker = new OptionButton { MinWidth = 150 };
                foreach (var rank in ranks)
                    picker.AddItem(rank.Title, rank.Id);
                if (member.Rank is { } current && ranks.Any(rank => rank.Id == current))
                    picker.SelectId(current);
                picker.OnItemSelected += args => Send(new WGCompanyRequest(WGCompanyAction.SetMemberRank)
                    { CompanyId = own.Id, Target = member.Profile, RankId = args.Id });
                row.AddChild(picker);
            }
            else
                row.AddChild(new Label { Text = RankTitle(own, member.Profile, member.Rank), MinWidth = 150 });
            if (canManage && Has(own, WGCompanyPermissions.Kick))
                row.AddChild(Confirm("kick", () => Send(WGCompanyAction.Kick, own.Id, member.Profile)));
            if (IsOwner(own) && member.Profile != own.YourProfile)
            {
                var amount = Number(Text("amount"));
                row.AddChild(amount);
                row.AddChild(Button("pay", () => Send(new WGCompanyRequest(WGCompanyAction.Pay)
                {
                    CompanyId = own.Id, Target = member.Profile, Amount = ParseNumber(amount), Description = note?.Text,
                }), !member.Online || own.Frozen));
                row.AddChild(Confirm("transfer", () => Send(WGCompanyAction.Transfer, own.Id, member.Profile)));
            }
            page.AddChild(row);
        }
        return page;
    }

    /// <summary>The rank tree, with the selected rank's fields below it.</summary>
    private Control BuildRanks(WGCompanyDetail own)
    {
        var page = Column(8);
        page.AddChild(Paragraph(Text("ranks-help")));
        if (own.Ranks.Length > 0)
            page.AddChild(Paragraph(Text("ranks-start", ("rank", own.Ranks[^1].Title))));
        if (_selectedRank != -own.Id && own.Ranks.All(rank => rank.Id != _selectedRank))
        {
            _selectedRank = IsOwner(own) ? -own.Id : own.YourRank ?? -own.Id;
            _addingRank = false;
        }
        _rankTree.Show(own, _selectedRank);
        _rankScroll.Orphan();
        page.AddChild(Card(_rankScroll));
        _rankDetails = Column(8);
        page.AddChild(_rankDetails);
        FillRankDetails(own);
        return page;
    }

    private void SelectRank(int id)
    {
        _selectedRank = id;
        _addingRank = false;
        if (_state?.Own is { } own)
            FillRankDetails(own);
    }

    /// <summary>Shows the selected rank's fields, and the way to add one under it for those who may.</summary>
    private void FillRankDetails(WGCompanyDetail own)
    {
        _rankDetails.RemoveAllChildren();
        var rank = own.Ranks.FirstOrDefault(entry => entry.Id == _selectedRank);
        var editable = Has(own, WGCompanyPermissions.EditRanks);
        if (rank != null)
        {
            _rankDetails.AddChild(new Label { Text = rank.Title, StyleClasses = { "LabelHeading" } });
            _rankDetails.AddChild(Card(RankEditor(own, rank, rank.ParentId, editable && Outranks(own, rank.Id))));
        }
        else if (own.OwnerRank is { } ownerRank)
        {
            _rankDetails.AddChild(Heading("rank-owner"));
            _rankDetails.AddChild(Card(OwnerRankEditor(own, ownerRank)));
        }
        if (!editable || own.Ranks.Length >= WGCompanyPolicy.MaximumRanks ||
            !WGCompanyPolicy.CanPlaceUnder(RankParents(own), YourPlace(own), null, rank?.Id))
            return;
        if (!_addingRank)
        {
            _rankDetails.AddChild(Button("rank-add-under", () =>
            {
                _addingRank = true;
                FillRankDetails(own);
            }));
            return;
        }
        _rankDetails.AddChild(Heading("rank-new"));
        _rankDetails.AddChild(Card(RankEditor(own, null, rank?.Id, true)));
    }

    /// <summary>The owner's own title, base job and job icon; only the owner edits it.</summary>
    private Control OwnerRankEditor(WGCompanyDetail own, WGCompanyRank rank)
    {
        var editor = Column(6);
        var editable = IsOwner(own);
        var title = new LineEdit { Text = rank.Title, PlaceHolder = Text("rank-title"), HorizontalExpand = true, Editable = editable };
        var job = new OptionButton { MinWidth = 180, Disabled = !editable };
        var jobs = RankJobs();
        for (var i = 0; i < jobs.Length; i++)
            job.AddItem(_prototypes.Index<JobPrototype>(jobs[i]).LocalizedName, i);
        job.SelectId(Math.Max(0, Array.IndexOf(jobs, rank.BaseJob)));
        job.OnItemSelected += args => job.SelectId(args.Id);
        var custom = _system.GetRankIcon(rank.Id, rank.IconVersion);
        Control icon = custom != null
            ? new TextureRect { Texture = custom, SetSize = new System.Numerics.Vector2(24), Stretch = TextureRect.StretchMode.Scale, VerticalAlignment = VAlignment.Center }
            : WGRoundSetupCrewRow.JobIcon(rank.BaseJob);
        editor.AddChild(Row(icon, title, job));
        editor.AddChild(Paragraph(Text("rank-owner-help")));
        editor.AddChild(LoadoutRow(own, rank, editable));
        if (!editable)
            return editor;
        var actions = Row(Button("rank-save", () => Send(new WGCompanyRequest(WGCompanyAction.UpsertRank)
        {
            CompanyId = own.Id, RankId = rank.Id, Name = title.Text, BaseJob = jobs[job.SelectedId],
        })));
        if (!own.ArtLocked)
        {
            actions.AddChild(Button("rank-icon-edit", () => new WGCompanyLogoWindow(Text("rank-icon-title", ("rank", rank.Title)),
                WGCompanyPolicy.IconSize, _system.GetRankIconPixels(rank.Id),
                pixels => Send(new WGCompanyRequest(WGCompanyAction.SetRankIcon) { CompanyId = own.Id, RankId = rank.Id, Logo = pixels }))
                .OpenCentered()));
        }
        editor.AddChild(actions);
        return editor;
    }

    /// <summary>What the rank is issued at each spawn and what it costs, with an editor for those who may change it.</summary>
    private Control LoadoutRow(WGCompanyDetail own, WGCompanyRank rank, bool editable)
    {
        var loadouts = rank.Loadouts ?? Array.Empty<string>();
        var row = Row(new Label
        {
            Text = loadouts.Length == 0 ? Text("loadout-empty")
                : Text("loadout-summary", ("count", loadouts.Length), ("cost", Credits(WGCompanyLoadoutWindow.Cost(_prototypes, loadouts)))),
            HorizontalExpand = true, ToolTip = Text("loadout-tooltip"),
        });
        if (editable)
        {
            row.AddChild(Button("loadout-edit", () => new WGCompanyLoadoutWindow(Text("loadout-title", ("rank", rank.Title)), loadouts,
                picked => Send(new WGCompanyRequest(WGCompanyAction.SetRankLoadout) { CompanyId = own.Id, RankId = rank.Id, Loadouts = picked }))
                .OpenCentered()));
        }
        return row;
    }

    /// <summary>The base jobs a rank may take: ship crew jobs with no faction, as the server requires.</summary>
    private string[] RankJobs() => WGShipCrewJobs.Jobs
        .Where(id => _prototypes.TryIndex<JobPrototype>(id, out var job) && WGFactionLockPolicy.IsVagrant(job.AssignedCompany.Id))
        .ToArray();

    /// <summary>Picks the rank a rank answers to, null for the owner, from those the server would accept.</summary>
    private static OptionButton ParentPicker(WGCompanyDetail own, WGCompanyRank? rank, int? parent, bool editable)
    {
        var picker = new OptionButton { MinWidth = 180, Disabled = !editable, ToolTip = Text("rank-parent-help") };
        var parents = RankParents(own);
        if (parent == null || editable && IsOwner(own))
            picker.AddItem(RankTitle(own, own.OwnerProfile, null), 0);
        foreach (var above in own.Ranks)
        {
            if (above.Id == parent || editable && WGCompanyPolicy.CanPlaceUnder(parents, YourPlace(own), rank?.Id, above.Id))
                picker.AddItem(above.Title, above.Id);
        }
        picker.TrySelectId(parent ?? 0);
        picker.OnItemSelected += args => picker.SelectId(args.Id);
        return picker;
    }

    /// <summary>One rank's fields; read-only unless the member may edit it. A null rank is a new one under <paramref name="parent"/>.</summary>
    private Control RankEditor(WGCompanyDetail own, WGCompanyRank? rank, int? parent, bool editable)
    {
        var editor = Column(6);
        var title = new LineEdit { Text = rank?.Title ?? string.Empty, PlaceHolder = Text("rank-title"), HorizontalExpand = true, Editable = editable };
        var wage = Number(Text("rank-wage"), rank?.Wage ?? 0);
        var cap = Number(Text("rank-cap"), rank?.WithdrawCap ?? 0);
        wage.Editable = editable;
        cap.Editable = editable;
        var job = new OptionButton { MinWidth = 180, Disabled = !editable };
        var jobs = RankJobs();
        for (var i = 0; i < jobs.Length; i++)
            job.AddItem(_prototypes.Index<JobPrototype>(jobs[i]).LocalizedName, i);
        job.SelectId(Math.Max(0, Array.IndexOf(jobs, rank?.BaseJob ?? "Contractor")));
        job.OnItemSelected += args => job.SelectId(args.Id);
        var custom = rank != null ? _system.GetRankIcon(rank.Id, rank.IconVersion) : null;
        Control icon = custom != null
            ? new TextureRect { Texture = custom, SetSize = new System.Numerics.Vector2(24), Stretch = TextureRect.StretchMode.Scale,
                VerticalAlignment = VAlignment.Center, ToolTip = Text("rank-icon-custom") }
            : WGRoundSetupCrewRow.JobIcon(jobs[job.SelectedId]);
        editor.AddChild(Row(icon, title, job));
        var answersTo = ParentPicker(own, rank, parent, editable);
        editor.AddChild(Row(new Label { Text = Text("rank-parent") }, answersTo));
        editor.AddChild(Row(new Label { Text = Text("rank-wage") }, wage, new Label { Text = Text("rank-cap") }, cap));

        var permissions = rank?.Permissions ?? WGCompanyPermissions.None;
        var grid = new GridContainer { Columns = 3, HorizontalExpand = true };
        foreach (var flag in Enum.GetValues<WGCompanyPermissions>())
        {
            if (flag is WGCompanyPermissions.None or WGCompanyPermissions.All)
                continue;
            var box = new CheckBox
            {
                Text = Text("permission-" + flag.ToString().ToLowerInvariant()), Pressed = (permissions & flag) != 0,
                Disabled = !editable || !Has(own, flag), ToolTip = Text("permission-" + flag.ToString().ToLowerInvariant() + "-help"),
            };
            box.OnToggled += args => permissions = args.Pressed ? permissions | flag : permissions & ~flag;
            grid.AddChild(box);
        }
        editor.AddChild(grid);
        if (rank != null)
            editor.AddChild(LoadoutRow(own, rank, editable));
        if (rank != null && Has(own, WGCompanyPermissions.Design) && !own.ArtLocked && Outranks(own, rank.Id))
        {
            editor.AddChild(Button("rank-icon-edit", () => new WGCompanyLogoWindow(Text("rank-icon-title", ("rank", rank.Title)),
                WGCompanyPolicy.IconSize, _system.GetRankIconPixels(rank.Id),
                pixels => Send(new WGCompanyRequest(WGCompanyAction.SetRankIcon) { CompanyId = own.Id, RankId = rank.Id, Logo = pixels }))
                .OpenCentered()));
        }
        if (!editable)
            return editor;
        var actions = Row(Button(rank == null ? "rank-add" : "rank-save", () =>
        {
            if (rank == null)
                _addingRank = false;
            // An untouched picker sends no parent, so saving other fields can't undo a move made since the window was drawn.
            int? newParent = rank != null && answersTo.SelectedId == (parent ?? 0) ? null : answersTo.SelectedId;
            Send(new WGCompanyRequest(WGCompanyAction.UpsertRank)
            {
                CompanyId = own.Id, RankId = rank?.Id, ParentId = newParent, Name = title.Text, Wage = ParseNumber(wage),
                WithdrawCap = ParseNumber(cap), BaseJob = jobs[job.SelectedId], Permissions = permissions,
            });
        }));
        if (rank != null)
        {
            var siblings = own.Ranks.Where(entry => entry.ParentId == rank.ParentId).ToArray();
            if (siblings.Length > 1)
            {
                actions.AddChild(Button("rank-up", () => Send(new WGCompanyRequest(WGCompanyAction.MoveRank) { CompanyId = own.Id, RankId = rank.Id, Up = true }),
                    siblings[0].Id == rank.Id));
                actions.AddChild(Button("rank-down", () => Send(new WGCompanyRequest(WGCompanyAction.MoveRank) { CompanyId = own.Id, RankId = rank.Id }),
                    siblings[^1].Id == rank.Id));
            }
            actions.AddChild(Confirm("rank-remove", () => Send(new WGCompanyRequest(WGCompanyAction.RemoveRank) { CompanyId = own.Id, RankId = rank.Id })));
        }
        editor.AddChild(actions);
        return editor;
    }
}
