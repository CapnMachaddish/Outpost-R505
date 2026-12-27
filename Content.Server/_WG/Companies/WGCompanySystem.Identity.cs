using System.Linq;
using Content.Server._NF.Station.Components;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Managers;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Radio;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Shared._WG.Companies;
using Content.Shared._WG.Roles;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Companies;

public sealed partial class WGCompanySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private INetConfigurationManager _clientConfig = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private StationJobsSystem _stationJobs = default!;
    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private WGRoundSetupSystem _roundSetup = default!;

    /// <summary>The shared input channel, routed to a separate group for each company.</summary>
    public const string CompanyChannel = WGCompanyRadioComponent.Channel;

    /// <summary>The same for ranks with the Command radio permission.</summary>
    public const string CompanyCommandChannel = WGCompanyRadioComponent.CommandChannel;

    /// <summary>Rank titles waiting for a member who chose Join as rank to finish spawning.</summary>
    private readonly Dictionary<NetUserId, string> _rankJoins = new();
    /// <summary>Records made since the last spawn finished.</summary>
    private readonly List<(StationRecordKey Key, GeneralStationRecord Record, HumanoidCharacterProfile Profile)> _newRecords = new();
    /// <summary>Company id and member profile by the body of each member playing their member character.</summary>
    private readonly Dictionary<EntityUid, (int Company, int Profile)> _companyBodies = new();
    private TimeSpan _nextRadioSync;

    private void InitializeIdentity()
    {
        SubscribeLocalEvent<RadioSendAttemptEvent>(OnRadioSend);
        SubscribeLocalEvent<AfterGeneralRecordCreatedEvent>(OnRecordCreated, after: new[] { typeof(Content.Server._WG.Roles.CustomJobTitleSystem) });
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnRadioReceive);
        SubscribeLocalEvent<WGCompanyIdComponent, ExaminedEvent>(OnIdExamined);
        SubscribeLocalEvent<WGCompanyPropertyComponent, LazyParts.WGPartMadeEvent>(OnPropertyPartMade);
        // After every other price handler, so nothing adds value back on top.
        SubscribeLocalEvent<WGCompanyPropertyComponent, PriceCalculationEvent>(OnPropertyPrice, after: new[]
        {
            typeof(PricingSystem), typeof(CargoSystem), typeof(Content.Server.Atmos.Piping.Unary.EntitySystems.GasCanisterSystem),
            typeof(Content.Server.Armor.ArmorSystem), typeof(Content.Server.Anomaly.Effects.AnomalyCoreSystem),
            typeof(Content.Server.Atmos.EntitySystems.GasTankSystem), typeof(Content.Server.Materials.MaterialStorageSystem),
            typeof(Content.Server.Nyanotrasen.Kitchen.EntitySystems.DeepFryerSystem), typeof(Content.Server.VendingMachines.VendingMachineSystem),
            typeof(Content.Server.Power.EntitySystems.BatterySystem), typeof(Content.Server.Weapons.Ranged.Systems.GunSystem),
            typeof(Content.Server.Xenoarchaeology.Artifact.XenoArtifactSystem), typeof(Content.Server._Mono.ScuttleDevice.ScuttleDeviceSystem),
            typeof(Content.Server._Mono.Cargo.DriftingPriceSystem), typeof(Content.Server._WG.Drydock.WGDrydockSystem),
        });
    }

    /// <summary>The slot of a character being spawned. Buying a paid loadout replaces the stored profile mid-spawn, so the
    /// spawned copy may no longer be in the preferences; spawns always use the selected character.</summary>
    public static int? SpawnedSlot(PlayerPreferences prefs, HumanoidCharacterProfile profile)
    {
        if (prefs.IndexOfCharacter(profile) is >= 0 and var slot)
            return slot;
        return prefs.SelectedCharacter.Name == profile.Name ? prefs.SelectedCharacterIndex : null;
    }

    /// <summary>The rank title a character shows in this job: only in their rank's own job or the overflow job, which says nothing else about them.</summary>
    public string? RankTitleFor(ICommonSession session, HumanoidCharacterProfile profile, string? job)
    {
        if (!ShowsRankTitle(session) || _preferences.GetPreferencesOrNull(session.UserId) is not { } prefs ||
            SpawnedSlot(prefs, profile) is not { } slot)
            return null;
        return RankTitleFor(session.UserId, slot, job);
    }

    /// <summary>Whether the player shows their company rank as their title, a switch in the Company window.</summary>
    public bool ShowsRankTitle(ICommonSession session) => _clientConfig.GetClientCVar(session.Channel, WGCompanyCVars.ShowRankTitle);

    private string? RankTitleFor(NetUserId user, int slot, string? job)
    {
        if (!IsVagrantJob(job) || !_profileIds.TryGetValue(user, out var ids) || !ids.TryGetValue(slot, out var id) || CompanyOf(id) is not { } company)
            return null;
        var member = company.Members[id];
        if (job != BaseJob(company, member) && job != WGCompanyPolicy.OverflowJob)
            return null;
        return TitleOf(company, member) is { Length: > 0 } title ? title : null;
    }

    /// <summary>Holds records made during a spawn, the sector-wide one included, until the spawn finishes and the rank title is known.</summary>
    private void OnRecordCreated(AfterGeneralRecordCreatedEvent args) => _newRecords.Add((args.Key, args.Record, args.Profile));

    /// <summary>Marks the member's ID with their company and shows their rank in place of the job's title.</summary>
    private void ApplyMemberIdentity(ICommonSession session, EntityUid body, int slot, string? job, (StationRecordKey Key, GeneralStationRecord Record)[] records)
    {
        var title = (_rankJoins.Remove(session.UserId, out var joined) ? joined : null) ?? RankTitleFor(session.UserId, slot, job);
        if (!ShowsRankTitle(session))
            title = null;
        if (!_profileIds.TryGetValue(session.UserId, out var ids) || !ids.TryGetValue(slot, out var profile) ||
            CompanyOf(profile) is not { } company)
            return;
        var member = company.Members[profile];
        var rank = TitleOf(company, member);
        // Also finds a cyborg's issued card, which it doesn't wear.
        if (!_shipKeys.TryGetCard(body, out var cardUid) || !TryComp<IdCardComponent>(cardUid, out var cardComp))
            return;
        Entity<IdCardComponent> card = (cardUid, cardComp);
        CaptureMemberKey(profile, card);
        var marker = EnsureComp<WGCompanyIdComponent>(card);
        marker.CompanyId = company.Id;
        marker.Company = company.Name;
        marker.Tag = company.Tag;
        marker.Rank = rank;
        Dirty(card, marker);
        // A station job, or a player who hides their rank, keeps its own title and icon; the rank's icon goes with the rank's title.
        if (title == null)
            return;
        if (IconRankOf(company, member) is { } iconRank)
        {
            var icon = EnsureComp<WGCompanyRankIconComponent>(card);
            icon.RankId = iconRank.Id;
            Dirty(card, icon);
        }
        var shownJob = job ?? BaseJob(company, member);
        if (_minds.TryGetMind(body, out var mind, out _) && _prototypes.TryIndex<JobPrototype>(shownJob, out _))
        {
            var custom = EnsureComp<CustomJobTitleComponent>(mind);
            custom.Job = shownJob;
            custom.Title = title;
        }
        _idCards.TryChangeJobTitle(card, title);
        marker.Title = card.Comp.LocalizedJobTitle ?? title;
        Dirty(card, marker);
        // A false sector record names a fake job, so it keeps that job's title.
        foreach (var (key, record) in records)
        {
            if (record.JobPrototype != shownJob)
                continue;
            record.JobTitle = title;
            _records.Synchronize(key);
        }
    }

    private void OnIdExamined(Entity<WGCompanyIdComponent> card, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-company-id-examine", ("tag", card.Comp.Tag), ("company", card.Comp.Company), ("rank", card.Comp.Rank)));
    }

    /// <summary>The job a member spawns as: their rank's base job, or the owner rank's for the owner.</summary>
    private static string BaseJob(Company company, Member member) => IconRankOf(company, member)?.BaseJob ?? "Contractor";

    /// <summary>Late-joins a member as their rank: the base job's equipment and access, the rank title on ID and records.</summary>
    private string? JoinAsRank(ICommonSession session, Company company, Member member, Character character)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || _ticker.DisallowLateJoin || _ticker.UserHasJoinedGame(session))
            return "wg-company-error-join-closed";
        if (_preferences.GetPreferencesOrNull(session.UserId)?.SelectedCharacterIndex != character.Slot)
            return "wg-company-error-character";
        var job = BaseJob(company, member);
        if (!IsVagrantJob(job))
            return "wg-company-error-job";
        var bans = _bans.GetJobBans(session.UserId);
        var allowed = new IsJobAllowedEvent(session, new ProtoId<JobPrototype>(job));
        RaiseLocalEvent(ref allowed);
        if (bans == null || bans.Contains(job) || allowed.Cancelled)
            return "wg-company-error-job";
        var query = EntityQueryEnumerator<StationJobsComponent, StationSpawningComponent>();
        EntityUid? station = null;
        // Several stations take contractors, so the one first in the lobby's picker, Central, gets the member.
        while (query.MoveNext(out var candidate, out _, out _))
        {
            if (_roundSetup.IsStandardStation(candidate) && !HasComp<ExtraShuttleInformationComponent>(candidate) &&
                _stationJobs.TryGetJobSlot(candidate, job, out var slots) && slots != 0 &&
                (station is not { } best || _roundSetup.LobbyOrder(candidate) < _roundSetup.LobbyOrder(best)))
                station = candidate;
        }
        if (station == null)
            return "wg-company-error-no-slot";
        _rankJoins[session.UserId] = TitleOf(company, member) is { Length: > 0 } joinTitle ? joinTitle : job;
        _ticker.MakeJoinGame(session, station.Value, job);
        if (_ticker.UserHasJoinedGame(session))
            return null;
        _rankJoins.Remove(session.UserId);
        return "wg-company-error-failed";
    }

    /// <summary>Whether a session spawned a character and still plays its mind. A ghost role takes a new mind, so its body is not the member's character.</summary>
    private bool PlaysSpawnedCharacter(ICommonSession session) =>
        _spawnedMinds.TryGetValue(session.UserId, out var spawned) &&
        _minds.TryGetMind(session, out var mind, out _) && mind == spawned;

    /// <summary>The body a session plays as its member character in a Vagrant job, alive or critical, AFK or not.</summary>
    private (EntityUid Body, Company Company, Member Member)? MemberBody(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame || !_spawnedSlots.TryGetValue(session.UserId, out var slot) ||
            !PlaysSpawnedCharacter(session) || !IsPlayingVagrant(session) ||
            session.AttachedEntity is not { } body || HasComp<GhostComponent>(body) ||
            !TryComp<MobStateComponent>(body, out var state) || state.CurrentState == MobState.Dead ||
            !_profileIds.TryGetValue(session.UserId, out var ids) || !ids.TryGetValue(slot, out var profile) ||
            CompanyOf(profile) is not { } company)
            return null;
        return (body, company, company.Members[profile]);
    }

    /// <summary>Gives each playing member the company channel, and the command one if their rank opens it, and takes them from everyone else.</summary>
    private void SyncCompanyRadios()
    {
        if (_timing.CurTime < _nextRadioSync)
            return;
        _nextRadioSync = _timing.CurTime + TimeSpan.FromSeconds(1);
        var bodies = new Dictionary<EntityUid, (int Company, int Profile)>();
        foreach (var session in _players.Sessions)
        {
            if (MemberBody(session) is not { } found)
                continue;
            bodies[found.Body] = (found.Company.Id, found.Member.Profile);
            InstallCompanyRadio(found.Body, Has(found.Company, found.Member, WGCompanyPermissions.CommandRadio));
        }
        foreach (var body in _companyBodies.Keys.Where(body => !bodies.ContainsKey(body)).ToArray())
            RemoveCompanyRadio(body);
        _companyBodies.Clear();
        foreach (var (body, member) in bodies)
            _companyBodies[body] = member;
    }

    /// <summary>
    /// The company this body speaks for, if its character is still a member and has the permission asked for. Both are read
    /// as they are now, so a kick or a rank change counts before the next radio sync.
    /// </summary>
    private int? CompanyForBody(EntityUid body, WGCompanyPermissions permission = WGCompanyPermissions.None) =>
        !TerminatingOrDeleted(body) && _companyBodies.TryGetValue(body, out var entry) && !HasComp<GhostComponent>(body) &&
        (!TryComp<MobStateComponent>(body, out var state) || state.CurrentState != MobState.Dead) &&
        _companies.TryGetValue(entry.Company, out var company) && company.Members.TryGetValue(entry.Profile, out var member) &&
        Has(company, member, permission) ? entry.Company : null;

    private static bool IsCompanyChannel(string channel) => channel is CompanyChannel or CompanyCommandChannel;

    /// <summary>The company whose members this body reaches on a company channel, or null if it can't use the channel.</summary>
    private int? CompanyOnChannel(string channel, EntityUid body) =>
        CompanyForBody(body, channel == CompanyCommandChannel ? WGCompanyPermissions.CommandRadio : WGCompanyPermissions.None);

    private void OnRadioSend(ref RadioSendAttemptEvent args)
    {
        if (IsCompanyChannel(args.Channel.ID) && CompanyOnChannel(args.Channel.ID, args.RadioSource) == null)
            args.Cancelled = true;
    }

    private void OnRadioReceive(ref RadioReceiveAttemptEvent args)
    {
        // Ghosts hear every company, so staff can moderate the channel.
        if (IsCompanyChannel(args.Channel.ID) && !HasComp<GhostComponent>(args.RadioReceiver) &&
            (CompanyOnChannel(args.Channel.ID, args.RadioSource) is not { } company ||
             CompanyOnChannel(args.Channel.ID, args.RadioReceiver) != company))
            args.Cancelled = true;
    }

    /// <summary>Names the speaker's company channel, or their command one.</summary>
    public string CompanyRadioName(EntityUid source, string channel = CompanyChannel)
    {
        var command = channel == CompanyCommandChannel;
        return CompanyForBody(source) is { } id && _companies.TryGetValue(id, out var company)
            ? Loc.GetString(command ? "wg-company-command-radio-channel" : "wg-company-radio-channel", ("tag", company.Tag))
            : Loc.GetString(command ? "wg-company-command-radio" : "wg-company-radio");
    }

    private void InstallCompanyRadio(EntityUid body, bool command)
    {
        var owned = EnsureComp<WGCompanyRadioComponent>(body);
        if (owned.Command != command)
        {
            owned.Command = command;
            Dirty(body, owned);
        }
        if (!TryComp<IntrinsicRadioTransmitterComponent>(body, out var transmitter))
        {
            transmitter = AddComp<IntrinsicRadioTransmitterComponent>(body);
            transmitter.Channels.Clear();
            owned.AddedTransmitter = true;
        }
        transmitter.Channels.Add(CompanyChannel);
        if (command)
            transmitter.Channels.Add(CompanyCommandChannel);
        else
            transmitter.Channels.Remove(CompanyCommandChannel);
        if (!HasComp<IntrinsicRadioReceiverComponent>(body))
        {
            AddComp<IntrinsicRadioReceiverComponent>(body);
            owned.AddedReceiver = true;
        }
        if (!TryComp<ActiveRadioComponent>(body, out var active))
        {
            active = AddComp<ActiveRadioComponent>(body);
            owned.AddedActive = true;
        }
        active.Channels.Add(CompanyChannel);
        if (command)
            active.Channels.Add(CompanyCommandChannel);
        else
            active.Channels.Remove(CompanyCommandChannel);
    }

    private void RemoveCompanyRadio(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<WGCompanyRadioComponent>(body, out var owned))
            return;
        if (TryComp<IntrinsicRadioTransmitterComponent>(body, out var transmitter))
        {
            transmitter.Channels.Remove(CompanyChannel);
            transmitter.Channels.Remove(CompanyCommandChannel);
            if (owned.AddedTransmitter && transmitter.Channels.Count == 0)
                RemComp<IntrinsicRadioTransmitterComponent>(body);
        }
        if (TryComp<ActiveRadioComponent>(body, out var active))
        {
            active.Channels.Remove(CompanyChannel);
            active.Channels.Remove(CompanyCommandChannel);
            if (active.Channels.Count == 0 && !active.ReceiveAllChannels)
            {
                if (owned.AddedActive)
                    RemComp<ActiveRadioComponent>(body);
                if (owned.AddedReceiver)
                    RemComp<IntrinsicRadioReceiverComponent>(body);
            }
        }
        RemComp<WGCompanyRadioComponent>(body);
    }

    /// <summary>The company of a session's current character, or null.</summary>
    public int? CompanyIdOf(ICommonSession session) => CurrentCharacter(session) is { } character ? CompanyOf(character.ProfileId)?.Id : null;

    /// <summary>The company of a session's current character, or null while that character serves a faction this round.</summary>
    public int? ActiveCompanyIdOf(ICommonSession session) =>
        CurrentCharacter(session) is { } character ? ActiveCompanyOf(character.ProfileId) : null;

    /// <summary>A character's company, or null while it serves a faction this round.</summary>
    public int? ActiveCompanyOf(int profileId) => IsFactionProfile(profileId) ? null : CompanyOf(profileId)?.Id;

    /// <summary>Whether the session's current character may run crews under this company.</summary>
    public bool CanFieldCrew(ICommonSession session, int companyId) =>
        CurrentCharacter(session) is { } character && CompanyOf(character.ProfileId) is { } company && company.Id == companyId &&
        Has(company, company.Members[character.ProfileId], WGCompanyPermissions.FieldCrew);

    /// <summary>The rank title and base job a session's current character joins as; the owner uses the top rank's job.</summary>
    public (string Title, string Job)? RankFor(ICommonSession session)
    {
        if (CurrentCharacter(session) is not { } character || CompanyOf(character.ProfileId) is not { } company)
            return null;
        var member = company.Members[character.ProfileId];
        return (TitleOf(company, member), BaseJob(company, member));
    }

    /// <summary>The session's current character's rank in this company, or 0 if they aren't in it.</summary>
    public int RankIdFor(ICommonSession session, int companyId) =>
        CurrentCharacter(session) is { } character && CompanyOf(character.ProfileId) is { } company && company.Id == companyId &&
        IconRankOf(company, company.Members[character.ProfileId]) is { } rank ? rank.Id : 0;

    /// <summary>Adds the company on the target's ID to their examine card.</summary>
    public void FillExamineCard(EntityUid target, Content.Shared._WG.ExamineCard.ExamineCardEvent card)
    {
        if (!_shipKeys.TryGetCard(target, out var id) || !TryComp<WGCompanyIdComponent>(id, out var marker))
            return;
        card.Company = $"[{marker.Tag}] {marker.Company}";
        card.CompanyRank = marker.Rank;
        var company = _companies.Values.FirstOrDefault(entry => entry.Tag == marker.Tag);
        if (company == null)
            return;
        card.CompanyId = company.Id;
        card.CompanyLogoVersion = company.Logo == null ? 0 : company.LogoVersion;
        if (TryComp<WGCompanyRankIconComponent>(id, out var rankIcon) && FindRank(rankIcon.RankId) is { } rank)
        {
            card.CompanyRankId = rank.Id;
            card.CompanyIconVersion = rank.Icon == null ? 0 : rank.IconVersion;
        }
    }

    /// <summary>Public identity of a company, for crew rows and ship IFF.</summary>
    public (string Name, string Tag, Color Colour)? CompanyIdentity(int companyId) =>
        _companies.TryGetValue(companyId, out var company) ? (company.Name, company.Tag, company.Colour) : null;
}
