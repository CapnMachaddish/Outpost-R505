using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Shards;
using Content.Server._WG.SideServer;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Crossing;
using Content.Shared._WG.SideServer;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Crossing;

/// <summary>
/// Takes people from this server to the other one on its database, with all they wear and carry, and takes in those who come from
/// there. From the moment the record is written until they are unpacked, the record is all there is of them.
/// </summary>
public sealed partial class WGCrossingSystem : EntitySystem
{
    [Dependency] private CryoSleepSystem _cryo = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserDbDataManager _userDb = default!;
    [Dependency] private WGShardSystem _shards = default!;
    [Dependency] private WGSideServerManager _side = default!;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan RoomEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(1);

    /// <summary>How long somebody who is unpacked waits for the place where they come out, before they are packed up again.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>People on the record who are to be unpacked here.</summary>
    private readonly Dictionary<NetUserId, WolfgateCrossing> _expected = new();

    /// <summary>Those of them who have left only now, from here. They are taken back in when they ask to join.</summary>
    private readonly HashSet<NetUserId> _justLeft = new();

    /// <summary>Those who know that the place where they come out isn't ready yet.</summary>
    private readonly HashSet<NetUserId> _told = new();

    private readonly HashSet<NetUserId> _unpacking = new();
    private readonly HashSet<NetUserId> _leaving = new();
    private TimeSpan _nextLook;
    private TimeSpan _nextRoom;
    private Task _room = Task.CompletedTask;
    private bool _enabled;

    /// <summary>How the other server was doing a few seconds ago.</summary>
    public WGOtherSide There { get; private set; }

    /// <summary>Whether people can leave for the other server at the moment.</summary>
    public bool Open => _enabled && _side.Active && There is { HasRoom: true, Address: not null };

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGCrossingCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<PlayerBeforeSpawnEvent>(OnBeforeSpawn);
        SubscribeLocalEvent<WGJourneysOpenEvent>(OnJourneysOpen);
        _userDb.AddOnLoadPlayer(Find);
        _players.PlayerStatusChanged += OnPlayerStatus;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatus;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_side.Active)
            return;

        if (_timing.RealTime >= _nextRoom && _room.IsCompleted && _side.Known)
        {
            _nextRoom = _timing.RealTime + RoomEvery;
            _room = TellRoom();
        }

        if (_expected.Count == 0 || _timing.RealTime < _nextLook)
            return;

        _nextLook = _timing.RealTime + LookEvery;
        foreach (var (user, crossing) in _expected.ToList())
        {
            if (!_justLeft.Contains(user) && !_unpacking.Contains(user) && _players.TryGetSessionById(user, out var player))
                TryTakeIn(player, crossing);
        }
    }

    /// <summary>Whether somebody has said that they go and is about to.</summary>
    public bool IsLeaving(NetUserId user) => _leaving.Contains(user);

    /// <summary>Has the other server asked at once. For tests.</summary>
    internal void AskNow() => _nextRoom = default;

    /// <summary>Tells the other server how full this one is, and asks the same of it.</summary>
    private async Task TellRoom()
    {
        try
        {
            var address = _cfg.GetCVar(WGCrossingCVars.Address).Trim();
            await _db.SetRoom(_players.PlayerCount, _enabled ? _cfg.GetCVar(CCVars.SoftMaxPlayers) : 0, address.Length == 0 ? null : address);
            There = await _db.LookOver();
        }
        catch (Exception e)
        {
            There = default;
            Log.Error($"Could not ask how the other server is doing: {e.Message}");
        }
    }

    #region Leaving

    /// <summary>
    /// Takes somebody off this server with all they can take, and has their game go on at the other one. What can't come stays on the
    /// ground. Until the record is written, whatever goes wrong leaves them where they are.
    /// </summary>
    /// <param name="planet">The planet they are on. They come out on the same one.</param>
    public async Task<bool> Leave(EntityUid who, string planet)
    {
        if (WhyNot(who) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), who, who);
            return false;
        }

        var player = Comp<ActorComponent>(who).PlayerSession;
        var user = player.UserId;
        _leaving.Add(user);
        try
        {
            return await Go(player, who, planet);
        }
        catch (Exception e)
        {
            Log.Error($"{player} could not leave for the other server: {e}");
            if (!TerminatingOrDeleted(who))
                _popup.PopupEntity(Loc.GetString("wg-crossing-no-busy"), who, who);
            return false;
        }
        finally
        {
            _leaving.Remove(user);
        }
    }

    private async Task<bool> Go(ICommonSession player, EntityUid who, string planet)
    {
        var user = player.UserId;
        var slot = _prefs.GetPreferences(user).SelectedCharacterIndex;
        var profiles = await _db.GetProfileIdsAsync(user.UserId);
        // That took a moment, in which anything can have happened to them.
        _leaving.Remove(user);
        if (TerminatingOrDeleted(who) || WhyNot(who) != null || !profiles.TryGetValue(slot, out var profile) || There.Address is not { } address)
            return false;

        _leaving.Add(user);

        // For all that looks after a body, such as its augments, this is what cryo sleep is. A body that only vanished would count as dead.
        RaiseLocalEvent(who, new CryosleepBeforeMindRemovedEvent(who, user), true);
        var left = StaysBehind(who);
        if (TerminatingOrDeleted(who) || !PutDown(who, left) || HasOthers(who))
        {
            StayAfterAll(who, user);
            if (!TerminatingOrDeleted(who))
                _popup.PopupEntity(Loc.GetString("wg-crossing-no-carrying"), who, who);
            return false;
        }

        if (left.Count > 0)
            _popup.PopupCoordinates(Loc.GetString("wg-crossing-dropped", ("items", string.Join(", ", left.Select(item => Name(item)))), ("count", left.Count)), Transform(who).Coordinates, player, PopupType.Medium);
        if (CompOrNull<PullerComponent>(who)?.Pulling is { } pulled && TryComp<PullableComponent>(pulled, out var pullable))
            _pulling.TryStopPull(pulled, pullable);

        var at = Transform(who).Coordinates;
        var from = _transform.ToMapCoordinates(at);
        var leaving = new WGCrossingLeavingEvent(who, from);
        RaiseLocalEvent(ref leaving);
        Task<byte[]> packing;
        try
        {
            packing = _shards.Pack(who);
        }
        catch
        {
            StayAfterAll(who, user);
            throw;
        }

        // What they have from here on would be there twice, so nobody can get at them.
        var hold = _maps.CreateMap();
        _maps.SetPaused(hold, true);
        _transform.SetCoordinates(who, new EntityCoordinates(hold, default));
        var gone = false;
        try
        {
            var body = Comp<WGShardSleeperComponent>(who).Body;
            var crossing = new WolfgateCrossing { Id = Guid.NewGuid(), UserId = user.UserId, ProfileId = profile, Planet = planet, Body = body, Data = await packing };
            gone = await Write(crossing);
            if (!gone)
                return false;

            _adminLogger.Add(LogType.Respawn, LogImpact.Medium, $"{player.Name} left for the other server from {planet} with {Name(who)}, {crossing.Data.Length / 1024} KB.");
            _shards.Gone(user, body);
            _cryo.WgGiveBackJob(who, user);
            _expected[user] = crossing;
            _justLeft.Add(user);
            var ev = new WGCrossingLeftEvent(who, user, planet, from);
            RaiseLocalEvent(ref ev);
            Send(player, address);
            return true;
        }
        finally
        {
            if (!gone && !TerminatingOrDeleted(who))
            {
                _transform.SetCoordinates(who, at);
                StayAfterAll(who, user);
            }

            if (!TerminatingOrDeleted(hold))
                Del(hold);
        }
    }

    private void StayAfterAll(EntityUid who, NetUserId user)
    {
        if (!TerminatingOrDeleted(who))
            RaiseLocalEvent(who, new CryosleepWakeUpEvent(who, user), true);
    }

    /// <summary>Writes the record. If the answer got lost, it is asked for until there is one: here and there must never both have them.</summary>
    private async Task<bool> Write(WolfgateCrossing crossing)
    {
        try
        {
            return await _db.LeaveFor(crossing);
        }
        catch (Exception e)
        {
            Log.Error($"Nobody knows whether {crossing.UserId} has left. Asking the database: {e.Message}");
        }

        while (true)
        {
            await Task.Delay(AskAgain);
            try
            {
                return await _db.HasLeft(crossing.Id);
            }
            catch (Exception e)
            {
                Log.Error($"Still no answer: {e.Message}");
            }
        }
    }

    /// <summary>Has a player's game go on at the other server. They wait in the lobby until it does.</summary>
    /// <param name="address">Where that is. Asked for before they left, as it may not be known by now.</param>
    private void Send(ICommonSession player, string address)
    {
        if (player.Status == SessionStatus.Disconnected)
            return;

        RaiseNetworkEvent(new WGCrossingGoEvent(address), player);

        // Without a lobby they would be back at once.
        if (_ticker is { LobbyEnabled: true, DummyTicker: false })
            _ticker.Respawn(player);
        else
            _minds.WipeMind(player);
    }

    #endregion

    #region Arriving

    /// <summary>Looks for somebody who joins on the record, once their account is this server's.</summary>
    private async Task Find(ICommonSession player, CancellationToken cancel)
    {
        if (!_side.Active)
            return;

        if (await _db.FindArrival(player.UserId, cancel) is { } crossing && !cancel.IsCancellationRequested)
            _expected[player.UserId] = crossing;
    }

    /// <summary>Some are still here whose bodies went with the last round. Their journeys are open again.</summary>
    private void OnJourneysOpen(ref WGJourneysOpenEvent args) => FindAgain();

    private async void FindAgain()
    {
        try
        {
            foreach (var player in _players.Sessions.Where(player => player.Status == SessionStatus.InGame && !_expected.ContainsKey(player.UserId)).ToList())
            {
                if (await _db.FindArrival(player.UserId) is { } crossing && player.Status == SessionStatus.InGame)
                    _expected.TryAdd(player.UserId, crossing);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Could not ask who has to be unpacked again. They are found when they connect: {e.Message}");
        }
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        // The other server may have them by the time they are back.
        _expected.Remove(args.Session.UserId);
        _justLeft.Remove(args.Session.UserId);
        _told.Remove(args.Session.UserId);
    }

    /// <summary>Nobody gets a new body while theirs is on the record.</summary>
    private void OnBeforeSpawn(PlayerBeforeSpawnEvent args)
    {
        if (!args.Handled && TakesBack(args.Player.UserId))
            args.Handled = true;
    }

    /// <summary>Whether somebody who asks for a body gets the one on the record. Whoever has only just left is taken back in with that.</summary>
    public bool TakesBack(NetUserId user)
    {
        if (!_expected.ContainsKey(user))
            return false;

        _justLeft.Remove(user);
        return true;
    }

    private void TryTakeIn(ICommonSession player, WolfgateCrossing crossing)
    {
        if (player.Status != SessionStatus.InGame || !_userDb.IsLoadComplete(player) || HasBody(player.UserId)
            || _ticker is { DummyTicker: false, RunLevel: not GameRunLevel.InRound })
            return;

        // Where somebody was who never got over, only their body knows.
        var home = crossing.FromServerId == _side.ServerId;
        if (!home && WhereTo(player, crossing, home, default) == null)
            return;

        _unpacking.Add(player.UserId);
        _shards.Unpack(crossing.Data,
            $"{player}, who comes from the other server",
            body => WhereTo(player, crossing, home, body),
            _ => Claim(player, crossing),
            Patience,
            (how, body) => OnUnpacked(player, crossing, home, how, body));
    }

    private EntityCoordinates? WhereTo(ICommonSession player, WolfgateCrossing crossing, bool home, EntityUid body)
    {
        var ev = new WGCrossingArrivalEvent(player, crossing.Planet, home, body);
        RaiseLocalEvent(ref ev);
        if (ev.Where == null && player.Status != SessionStatus.Disconnected && _told.Add(player.UserId))
            _chat.DispatchServerMessage(player, Loc.GetString("wg-crossing-wait"));
        return ev.Where;
    }

    private void OnUnpacked(ICommonSession player, WolfgateCrossing crossing, bool home, WGUnpacked how, EntityUid? unpacked)
    {
        _unpacking.Remove(player.UserId);

        // It is tried again as long as they are connected. If they aren't, it was given up with that.
        if (how == WGUnpacked.NoPlace || how != WGUnpacked.Here && player.Status == SessionStatus.Disconnected)
            return;

        _expected.Remove(player.UserId);
        if (how == WGUnpacked.Elsewhere)
        {
            Log.Warning($"{player} has been unpacked elsewhere since.");
            return;
        }

        if (unpacked is not { } body)
        {
            Log.Error($"{player} can't be unpacked. The record {crossing.Id} keeps what they have.");
            if (player.Status != SessionStatus.Disconnected)
                _chat.DispatchServerMessage(player, Loc.GetString("wg-crossing-lost"));
            return;
        }

        _shards.Came(body, crossing.Id);

        // That job was on the other server, or they have given it back.
        RemComp<PlayerJobComponent>(body);
        try
        {
            Wake(player, crossing, home, body);
        }
        catch (Exception e)
        {
            Log.Error($"{player} came from the other server, but could not be put into their body: {e}");
        }
    }

    /// <summary>
    /// Notes that somebody is here now, and selects their character. False if they are somewhere else. Until there is an
    /// answer they stay out of reach, as what somebody took off them would be there twice.
    /// </summary>
    private async Task<bool> Claim(ICommonSession player, WolfgateCrossing crossing)
    {
        // They have gone again, perhaps to the other server.
        if (player.Status == SessionStatus.Disconnected)
            return false;

        // Where rounds end there is no file that could have them.
        if (!await Insist(() => _db.Arrive(crossing.Id, !_shards.Enabled), $"note the arrival of {player}"))
            return false;

        return await Insist(async () =>
            {
                await Select(player, crossing.ProfileId);
                return true;
            },
            $"select the character of {player}");
    }

    /// <summary>Asks the database until it answers.</summary>
    private async Task<bool> Insist(Func<Task<bool>> ask, string what)
    {
        while (true)
        {
            try
            {
                return await ask();
            }
            catch (Exception e)
            {
                Log.Error($"Could not {what}: {e.Message}");
            }

            await Task.Delay(AskAgain);
        }
    }

    /// <summary>Their money and boxes go by the character that is selected.</summary>
    private async Task Select(ICommonSession player, int profile)
    {
        foreach (var (slot, id) in await _db.GetProfileIdsAsync(player.UserId.UserId))
        {
            if (id == profile)
                await _prefs.WGSelect(player, slot);
        }
    }
    private void Wake(ICommonSession player, WolfgateCrossing crossing, bool home, EntityUid body)
    {
        // Also if they have left again: then they sleep here like anybody who leaves.
        if (!_minds.TryGetMind(player.UserId, out var mind, out _))
            mind = _minds.CreateMind(player.UserId, Name(body));
        _minds.TransferTo(mind.Value, body, ghostCheckOverride: true, createGhost: false);
        if (player.Status == SessionStatus.InGame)
            _ticker.PlayerJoinGame(player, silent: true);

        _adminLogger.Add(LogType.Respawn, LogImpact.Medium, $"{player.Name} came from {(home ? "here and is back" : "the other server")} on {crossing.Planet} with {ToPrettyString(body):entity}.");
        var ev = new WGCrossingCameEvent(body, player.UserId, crossing.Planet, home);
        RaiseLocalEvent(ref ev);
    }

    private bool HasBody(NetUserId user)
    {
        return _minds.TryGetMind(user, out _, out var mind) && mind.OwnedEntity is { } body && !TerminatingOrDeleted(body) && !HasComp<GhostComponent>(body);
    }

    #endregion
}
