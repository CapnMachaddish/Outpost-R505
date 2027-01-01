using Content.Server.CrewManifest;
using Content.Server.GameTicking;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Companies;
using Content.Shared._WG.FactionLock;
using Content.Shared._WG.LobbyManifest;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Access.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.StatusIcon;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.LobbyManifest;

/// <summary>
/// Answers the lobby's crew manifest (#1432): every character a player has in the round, by name, role and faction.
/// NPCs, ghosts and admin observers are left out, and so is where anyone is or what they are doing. As on the game's own
/// crew manifest, a character is whoever their ID card says, so a disguise holds.
/// </summary>
public sealed partial class WGLobbyManifestSystem : EntitySystem
{
    [Dependency] private CrewManifestSystem _crewManifest = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedJobSystem _jobs = default!;

    /// <summary>How often one player may ask, so an open window can't be used to load the server.</summary>
    private static readonly TimeSpan RequestCooldown = TimeSpan.FromSeconds(2);

    private readonly Dictionary<NetUserId, TimeSpan> _nextRequest = new();

    /// <summary>How long one list serves everyone who asks.</summary>
    private static readonly TimeSpan ListLifetime = TimeSpan.FromSeconds(2);

    /// <summary>Companies whose members are listed as Vagrants, by their ID card alone.</summary>
    private static readonly HashSet<string> CovertCompanies = new(StringComparer.Ordinal)
    {
        "Underground",
        "WGUnderground",
    };

    private static readonly ProtoId<JobIconPrototype> UnknownIcon = "JobIconUnknown";

    private List<WGLobbyManifestEntry>? _list;
    private TimeSpan _listExpires;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGLobbyManifestRequestEvent>(OnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _nextRequest.Clear();
            _list = null;
        });
    }

    private void OnRequest(WGLobbyManifestRequestEvent ev, EntitySessionEventArgs args)
    {
        if (!Answers(args.SenderSession))
            return;

        var user = args.SenderSession.UserId;
        if (_nextRequest.TryGetValue(user, out var next) && _timing.RealTime < next)
            return;

        _nextRequest[user] = _timing.RealTime + RequestCooldown;
        var started = _ticker.RunLevel != GameRunLevel.PreRoundLobby;
        RaiseNetworkEvent(new WGLobbyManifestEvent(started ? CurrentList() : new List<WGLobbyManifestEntry>(), started),
            args.SenderSession.Channel);
    }

    /// <summary>
    /// Whether a player may see the manifest: only from the lobby, so nobody in the round, alive or a ghost, can ask for it
    /// with a modified client. A player reconnecting to the round has no body while their data loads, so their game status
    /// counts too, which is kept while they are gone. One the round has no status for isn't in the lobby yet.
    /// </summary>
    public bool Answers(ICommonSession session)
    {
        return session.AttachedEntity == null
            && _ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status)
            && status != PlayerGameStatus.JoinedGame;
    }

    /// <summary>The list as of the last couple of seconds.</summary>
    private List<WGLobbyManifestEntry> CurrentList()
    {
        if (_list == null || _timing.RealTime >= _listExpires)
        {
            _list = Entries();
            _listExpires = _timing.RealTime + ListLifetime;
        }

        return _list;
    }

    /// <summary>The manifest: one entry per player-owned character body, disconnected players included.</summary>
    public List<WGLobbyManifestEntry> Entries()
    {
        var entries = new List<WGLobbyManifestEntry>();
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (mind.UserId == null
                || mind.OwnedEntity is not { } body
                || !HasComp<MobStateComponent>(body)
                || HasComp<GhostComponent>(body))
                continue;

            var company = CompOrNull<CompanyComponent>(body)?.CompanyName.Id;
            var covert = company != null && CovertCompanies.Contains(company);

            JobPrototype? job = null;
            if (!covert)
                _jobs.MindTryGetJob(mindId, out job);

            var name = Name(body);
            string? title = null;
            ProtoId<JobIconPrototype>? cardIcon = null;
            var companyRank = 0;
            if (_idCard.TryFindIdCard(body, out var card))
            {
                if (!string.IsNullOrWhiteSpace(card.Comp.FullName))
                    name = card.Comp.FullName;
                title = card.Comp.LocalizedJobTitle;
                if (card.Comp.JobIcon != UnknownIcon)
                    cardIcon = card.Comp.JobIcon;
                if (_prototype.TryIndex(_crewManifest.GetJobFromID(card.Comp), out var shown))
                    job = shown;
                if (TryComp<WGCompanyRankIconComponent>(card, out var rankIcon))
                    companyRank = rankIcon.RankId;
            }

            var role = !string.IsNullOrWhiteSpace(title) ? title
                : job?.LocalizedName ?? Loc.GetString("wg-lobby-manifest-unknown-role");
            var (faction, color) = Faction(covert ? null : company);
            entries.Add(new WGLobbyManifestEntry(name, role, faction, job?.RealDisplayWeight ?? int.MinValue,
                cardIcon ?? job?.Icon, companyRank, color));
        }

        return entries;
    }

    /// <summary>
    /// A company's faction name and colour, or the Vagrant label and no colour. The colour is the family's root company's
    /// when it is one (TSF, PDV), else the company's own, as in the ghost warp menu.
    /// </summary>
    private (string Name, Color? Color) Faction(string? company)
    {
        var faction = WGCompanyFamily.Of(company);
        if (company == null || faction.Length == 0)
            return (Loc.GetString("wg-lobby-manifest-vagrant"), null);

        var source = _prototype.TryIndex<CompanyPrototype>(faction, out var root) ? root
            : _prototype.TryIndex<CompanyPrototype>(company, out var own) ? own
            : null;
        return (WGFactionLockPolicy.DisplayName(faction, _prototype), source?.Color);
    }
}
