using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Contracts;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>The server side of the admin contracts window: checks permission, acts, and replies with the state.</summary>
public sealed partial class WGContractAdminSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    /// <summary>The most characters one admin may have looked up at once.</summary>
    private const int MaxLookedUp = 12;

    /// <summary>Characters not in the round that each admin has looked up, shown with those who are.</summary>
    private readonly Dictionary<NetUserId, List<WGContractHolder>> _lookedUp = new();

    /// <summary>Bumped each round, so a look-up that finishes after a restart is dropped.</summary>
    private int _round;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGContractAdminRequest>(OnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _lookedUp.Clear();
            _round++;
        });
    }

    /// <summary>Opens the window on an admin's client.</summary>
    public void Open(ICommonSession session)
    {
        RaiseNetworkEvent(new WGContractAdminOpenEvent(), session);
    }

    private void OnRequest(WGContractAdminRequest request, EntitySessionEventArgs args)
    {
        if (!_admins.HasAdminFlag(args.SenderSession, AdminFlags.Admin))
            return;

        if (request.Action == WGContractAdminAction.LookUp)
        {
            _ = LookUp(request, args.SenderSession);
            return;
        }

        var message = Handle(request, args.SenderSession) ?? string.Empty;
        Reply(args.SenderSession, message, request.Action == WGContractAdminAction.Refresh && request.Value == 1);
    }

    private void Reply(ICommonSession session, string message, bool full = false)
    {
        var state = BuildState(full, _lookedUp.GetValueOrDefault(session.UserId));
        state.Message = message;
        RaiseNetworkEvent(state, session);
    }

    /// <summary>Finds a character who isn't in the round, reads their stored standing and stories, and lists them.</summary>
    private async Task LookUp(WGContractAdminRequest request, ICommonSession session)
    {
        var player = request.Prototype?.Trim() ?? string.Empty;
        var character = request.Character?.Trim() ?? string.Empty;
        if (player.Length == 0 || character.Length == 0)
        {
            Reply(session, Loc.GetString("wg-contract-admin-lookup-needs"));
            return;
        }

        var round = _round;
        WGContractHolder holder;
        try
        {
            if (await _locator.LookupIdByNameOrIdAsync(player) is not { } located)
            {
                if (round == _round)
                    Reply(session, Loc.GetString("cmd-wg_contracts-no-player", ("player", player)));
                return;
            }

            holder = new WGContractHolder(located.UserId, character);
            await _contracts.LoadStanding(holder);
            await _contracts.LoadStories(holder);
        }
        catch (Exception e)
        {
            Log.Error($"Could not look up the contract standing of {character} ({player}) for {session.Name}: {e}");
            if (round == _round)
                Reply(session, Loc.GetString("wg-contract-admin-lookup-failed", ("character", character)));
            return;
        }

        // The round ended while the player was found: the list it would join is gone.
        if (round != _round)
            return;

        var list = _lookedUp.GetOrNew(session.UserId);
        if (!list.Contains(holder))
        {
            list.Insert(0, holder);
            if (list.Count > MaxLookedUp)
                list.RemoveAt(list.Count - 1);
        }

        _adminLog.Add(LogType.AdminCommands, LogImpact.Low, $"{session.Name} looked up the contract standing of {character} ({holder.User})");
        Reply(session, Loc.GetString(_contracts.StandingLoaded(holder) ? "wg-contract-admin-lookup-done" : "wg-contract-admin-loading",
            ("character", character)));
    }

    /// <summary>Carries out one request. Returns what it did or why it did nothing; null for a plain refresh.</summary>
    private string? Handle(WGContractAdminRequest request, ICommonSession session)
    {
        var admin = session.Name;
        var holder = request.Character is { Length: > 0 }
            ? new WGContractHolder(new NetUserId(request.User), request.Character)
            : (WGContractHolder?) null;
        switch (request.Action)
        {
            case WGContractAdminAction.SetStanding when holder is { } who:
                return _contracts.AdminSetStanding(who, request.Contractor, request.Value, admin) ?? Done();
            case WGContractAdminAction.AddStanding when holder is { } who:
                return _contracts.AdminAddStanding(who, request.Contractor, request.Value, admin) ?? Done();
            case WGContractAdminAction.SetFavours when holder is { } who:
                return _contracts.AdminSetFavours(who, request.Contractor, request.Value, admin) ?? Done();
            case WGContractAdminAction.SetStory when holder is { } who:
                return _contracts.AdminSetStory(who, request.Prototype, request.Value, admin) ?? Done();

            case WGContractAdminAction.Post:
                if (!_proto.HasIndex<WGContractPrototype>(request.Prototype))
                    return Loc.GetString("cmd-contractpost-failed", ("template", request.Prototype));
                var posted = _contracts.PostCustom(request.Prototype,
                    new WGContractCustomOffer(request.Title, request.Briefing, request.Reward, request.Minutes, request.Copies), holder);
                if (posted.Count == 0)
                    return Loc.GetString("cmd-contractpost-failed", ("template", request.Prototype));
                _adminLog.Add(LogType.AdminCommands, LogImpact.Low,
                    $"{admin} posted {posted.Count} of {request.Prototype} as #{posted[0].Id} \"{_contracts.Title(posted[0])}\" for {posted[0].Reward}{(holder is { } kept ? $", kept for {kept.Character}" : string.Empty)}");
                return Loc.GetString("wg-contract-admin-posted", ("count", posted.Count), ("id", posted[0].Id),
                    ("title", _contracts.Title(posted[0])), ("reward", posted[0].Reward));

            case WGContractAdminAction.Forget when holder is { } who:
                _lookedUp.GetValueOrDefault(session.UserId)?.Remove(who);
                return Done();

            case WGContractAdminAction.Withdraw:
                if (!_contracts.Withdraw(request.Value))
                    return Loc.GetString("wg-contract-admin-not-offer", ("id", request.Value));
                _adminLog.Add(LogType.AdminCommands, LogImpact.Low, $"{admin} withdrew contract #{request.Value}");
                return Done();

            case WGContractAdminAction.ShortHanded:
            case WGContractAdminAction.SaleDay:
                if (!_proto.HasIndex<WGContractorPrototype>(request.Prototype))
                    return Loc.GetString("wg-contract-admin-unknown-contractor", ("id", request.Prototype));
                if (request.Action == WGContractAdminAction.ShortHanded)
                    _contracts.SetShortHanded(request.Prototype);
                else
                    _contracts.SetSaleDay(request.Prototype);
                _adminLog.Add(LogType.AdminCommands, LogImpact.Low, $"{admin} set {request.Action} to {request.Prototype}");
                return Done();

            case WGContractAdminAction.StartSector:
                if (!_contracts.StartSectorStory(request.Prototype, request.Value))
                    return Loc.GetString("wg-contract-admin-unknown-story", ("id", request.Prototype));
                _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{admin} started sector story {request.Prototype} at chapter {request.Value}");
                return Done();
            case WGContractAdminAction.AdvanceSector:
                if (!_contracts.AdvanceSectorStory(request.Prototype))
                    return Loc.GetString("wg-contract-admin-not-running", ("id", request.Prototype));
                _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{admin} moved sector story {request.Prototype} on");
                return Done();
            case WGContractAdminAction.StopSector:
                if (!_contracts.StopSectorStory(request.Prototype))
                    return Loc.GetString("wg-contract-admin-not-running", ("id", request.Prototype));
                _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{admin} stopped sector story {request.Prototype}");
                return Done();

            case WGContractAdminAction.Refresh:
                return null;
            default:
                return Loc.GetString("wg-contract-admin-pick-character");
        }

        string Done() => Loc.GetString("wg-contract-admin-done");
    }

    /// <summary>The state; with <paramref name="full"/>, the per-round lists too. Away characters are listed last.</summary>
    public WGContractAdminState BuildState(bool full, List<WGContractHolder>? lookedUp = null)
    {
        var state = new WGContractAdminState
        {
            ShortHanded = _contracts.ShortHanded,
            SaleDay = _contracts.SaleDay,
        };

        var contractors = _proto.EnumeratePrototypes<WGContractorPrototype>().OrderBy(c => c.ID).ToList();
        var online = _contracts.HoldersInRound().ToHashSet();
        foreach (var holder in online.Concat(lookedUp?.Where(h => !online.Contains(h)) ?? Enumerable.Empty<WGContractHolder>()))
        {
            var character = new WGContractAdminCharacter
            {
                User = holder.User.UserId,
                Player = _contracts.PlayerName(holder),
                Character = holder.Character,
                Online = online.Contains(holder),
                Loaded = _contracts.StandingLoaded(holder),
                Owed = _contracts.Owed(holder),
                Stories = _contracts.StoriesOf(holder).ToDictionary(),
                Live = _contracts.ActiveFor(holder).Select(_contracts.Title).ToList(),
            };

            foreach (var contractor in contractors)
            {
                var points = _contracts.Standing(holder, contractor.ID);
                var favours = _contracts.Favours(holder, contractor.ID);
                var streak = _contracts.Streak(holder, contractor.ID);
                if (points == 0 && favours == 0 && streak == 0)
                    continue;

                character.Standing.Add(new WGContractAdminStanding
                {
                    Contractor = contractor.ID,
                    Points = points,
                    Rank = Loc.GetString(_contracts.RankName(_contracts.RankOf(points))),
                    Favours = favours,
                    Streak = streak,
                });
            }

            state.Characters.Add(character);
        }

        state.Characters.Sort((a, b) => a.Online != b.Online
            ? b.Online.CompareTo(a.Online)
            : string.Compare(a.Character, b.Character, StringComparison.OrdinalIgnoreCase));
        foreach (var contract in _contracts.All.OrderBy(c => c.Status).ThenBy(c => c.Id))
        {
            state.Offers.Add(new WGContractAdminOffer
            {
                Id = contract.Id,
                Title = _contracts.Title(contract),
                Contractor = _proto.Index(contract.Prototype).Contractor,
                Reward = contract.Reward,
                Status = contract.Status.ToString(),
                Holder = contract.Character.Length > 0 ? contract.Character : contract.ReservedCharacter ?? string.Empty,
            });
        }

        var running = _contracts.SectorStories.ToDictionary(s => s.Story);
        foreach (var story in _proto.EnumeratePrototypes<WGContractStoryPrototype>().OrderBy(s => s.Order))
        {
            var entry = new WGContractAdminStory
            {
                Id = story.ID,
                Name = Loc.GetString(story.Name),
                Contractor = story.Contractor,
                Chapters = story.Chapters.Count,
                Sector = story.Sector,
                Admin = story.Admin,
            };
            if (running.TryGetValue(story.ID, out var run))
            {
                entry.Running = true;
                entry.Chapter = run.Chapter;
                entry.Done = run.Completions;
                entry.Needed = Math.Max(1, story.Chapters[Math.Min(run.Chapter, story.Chapters.Count - 1)].Needed);
                entry.Participants = run.Participants;
            }

            state.Stories.Add(entry);
        }

        if (!full)
            return state;

        foreach (var contractor in contractors)
        {
            state.Contractors.Add(new WGContractAdminContractor
            {
                Id = contractor.ID,
                Name = Loc.GetString(contractor.Name),
                Color = contractor.Color,
            });
        }

        foreach (var template in _proto.EnumeratePrototypes<WGContractPrototype>().OrderBy(t => t.Tier).ThenBy(t => t.ID))
        {
            state.Templates.Add(new WGContractAdminTemplate
            {
                Id = template.ID,
                Title = _contracts.TemplateTitle(template),
                Contractor = template.Contractor,
                Tier = template.Tier,
                Kind = template.Objective.GetType().Name.Replace("WGContract", string.Empty),
            });
        }

        return state;
    }
}
