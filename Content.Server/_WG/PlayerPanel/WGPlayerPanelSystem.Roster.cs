using System.Linq;
using Content.Server._WG.AHelpTickets;
using Content.Server.Administration.Systems;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._Mono.Company;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerPanel;

public sealed partial class WGPlayerPanelSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private AdminSystem _adminSystem = default!;
    [Dependency] private AHelpTicketSystem _tickets = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedRoleSystem _roles = default!;

    /// <summary>Total damage from which somebody without Wolfmed counts as hurt.</summary>
    private const int HurtDamage = 25;

    private const string NoCompany = "None";

    private readonly Dictionary<NetUserId, WGPlayerPanelRow> _roster = new();

    /// <summary>
    /// Reads the list once for all open panels and sends them the rows that changed. Only runs while a panel is open.
    /// </summary>
    private void UpdateRoster()
    {
        var changed = new List<WGPlayerPanelRow>();
        var listed = new HashSet<NetUserId>();
        foreach (var user in _player.Sessions.Select(session => session.UserId).Concat(_adminSystem.RoundActivePlayers))
        {
            if (!listed.Add(user) || Subject(user) is not { } subject)
                continue;

            var row = Row(subject);
            if (_roster.TryGetValue(user, out var old) && old == row)
                continue;

            _roster[user] = row;
            changed.Add(row);
        }

        var gone = _roster.Keys.Where(user => !listed.Contains(user)).ToList();
        foreach (var user in gone)
        {
            _roster.Remove(user);
        }

        if (changed.Count == 0 && gone.Count == 0)
            return;

        var message = new WGPlayerPanelRosterMessage(false, changed, gone);
        foreach (var panel in _panels.Values)
        {
            panel.SendRoster(message);
        }
    }

    /// <summary>A player's row in the list.</summary>
    public WGPlayerPanelRow Row(WGPlayerPanelSubject subject)
    {
        var flags = WGPlayerPanelRowFlags.None;
        if (subject.Session is not { } session)
            flags |= WGPlayerPanelRowFlags.Disconnected;
        else if (_playTime.TryGetTrackerTimes(session, out var times)
                 && times.TryGetValue(PlayTimeTrackingShared.TrackerOverall, out var played)
                 && played <= TimeSpan.FromMinutes(_cfg.GetCVar(CCVars.NewPlayerThreshold)))
            flags |= WGPlayerPanelRowFlags.New;

        if (subject.Mind is { } mind && _roles.MindIsAntagonist(mind))
            flags |= WGPlayerPanelRowFlags.Antagonist;

        if (_tickets.GetOpenTicket(subject.User) != null)
            flags |= WGPlayerPanelRowFlags.Ticket;

        if (_history.Handover(subject.User) != null)
            flags |= WGPlayerPanelRowFlags.Handover;

        var (company, color) = CompanyOf(subject);
        return new WGPlayerPanelRow(
            subject.User,
            subject.Username,
            subject.Body is { } body ? Name(body) : string.Empty,
            JobOf(subject),
            subject.Body is { } aboard ? ShipOf(aboard) : string.Empty,
            company,
            color,
            StateOf(subject),
            flags);
    }

    /// <summary>The job of the player's mind, empty without one.</summary>
    public string JobOf(WGPlayerPanelSubject subject)
    {
        return _jobs.MindTryGetJob(subject.Mind, out _) ? _jobs.MindGetAdminJobName(subject.Mind) : string.Empty;
    }

    /// <summary>The company of the player's body, empty without one.</summary>
    public (string Name, Color? Color) CompanyOf(WGPlayerPanelSubject subject)
    {
        if (!TryComp<CompanyComponent>(subject.Body, out var company)
            || company.CompanyName.Id == NoCompany
            || !_proto.TryIndex(company.CompanyName, out var proto))
            return (string.Empty, null);

        return (Loc.GetString(proto.Name), proto.Color);
    }

    /// <summary>The ship, station or planet somebody is on; empty in open space.</summary>
    public string ShipOf(EntityUid body)
    {
        return Transform(body).GridUid is { } grid ? Name(grid) : string.Empty;
    }

    /// <summary>How the player is doing. A dead body counts over the ghost that left it.</summary>
    public WGPlayerPanelState StateOf(WGPlayerPanelSubject subject)
    {
        if (subject.Body is not { } body)
            return subject.Session?.AttachedEntity != null ? WGPlayerPanelState.Ghost : WGPlayerPanelState.None;

        if (_mobState.IsDead(body))
            return WGPlayerPanelState.Dead;

        if (_mobState.IsCritical(body))
            return WGPlayerPanelState.Critical;

        if (TryComp<WolfmedConsciousnessComponent>(body, out var consciousness))
            return consciousness.Reading.Condition == WolfmedCondition.Functional ? WGPlayerPanelState.Alive : WGPlayerPanelState.Hurt;

        return TryComp<DamageableComponent>(body, out var damage) && damage.TotalDamage.Float() >= HurtDamage
            ? WGPlayerPanelState.Hurt
            : WGPlayerPanelState.Alive;
    }
}
