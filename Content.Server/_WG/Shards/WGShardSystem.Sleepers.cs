using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Shards;

/// <summary>
/// Whose body is in which zone. Somebody who leaves the server stays where they are, asleep, and goes to disk with the
/// zone. When they come back the zone wakes and they are in their body again, after a restart as well.
/// </summary>
/// <remarks>
/// A body can be in the files of two zones, when somebody went from one to the other and the server died before both were
/// saved. Its number tells. The newer file counts; out of the other zone the body is taken when that is loaded, with all
/// it carries.
/// </remarks>
public sealed partial class WGShardSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private UserDbDataManager _userDb = default!;
    [Dependency] private WGRoundSetupSystem _setup = default!;

    private static readonly Dictionary<Guid, Guid> NoPeople = new();

    /// <summary>The zone each player's body was last saved in.</summary>
    private readonly Dictionary<NetUserId, WGShard> _sleepers = new();

    /// <summary>Players who are back and wait for their zone, and whether it has been asked for.</summary>
    private readonly Dictionary<NetUserId, bool> _returning = new();

    /// <summary>Spawns that wait until the list of zones is read.</summary>
    private readonly Dictionary<NetUserId, Action> _early = new();

    private void InitializeSleepers()
    {
        _players.PlayerStatusChanged += OnPlayerStatus;
        SubscribeLocalEvent<PlayerBeforeSpawnEvent>(OnBeforeSpawn);
    }

    /// <summary>The zone a player's body is in, if it was on disk there last. The zone may be awake.</summary>
    public bool TryGetSleeper(NetUserId user, [NotNullWhen(true)] out WGShard? shard) => _sleepers.TryGetValue(user, out shard);

    /// <summary>
    /// Has a player put back into the body that sleeps in a zone, waking the zone if need be. False if there is no such
    /// body. It happens by itself for whoever connects.
    /// </summary>
    public bool Return(ICommonSession player)
    {
        if (!_enabled || HasBody(player.UserId) || !_sleepers.ContainsKey(player.UserId) && FindSleeper(player.UserId) == null)
            return false;

        _returning.TryAdd(player.UserId, false);
        return true;
    }

    /// <summary>Whether a player still waits to be put back into their body.</summary>
    internal bool IsReturning(NetUserId user) => _returning.ContainsKey(user);

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            Return(args.Session);
        else if (args.NewStatus == SessionStatus.Disconnected)
        {
            _returning.Remove(args.Session.UserId);
            _early.Remove(args.Session.UserId);
        }
    }

    /// <summary>
    /// Nobody gets a second body while their own sleeps in a zone, but for the crew of a scenario. They were chosen and have
    /// paid for it.
    /// </summary>
    private void OnBeforeSpawn(PlayerBeforeSpawnEvent args)
    {
        if (!args.Handled && !_setup.IsSpawning(args.Player) && Return(args.Player))
            args.Handled = true;
    }

    /// <summary>
    /// Puts a spawn off until the list of zones is read, as nobody knows before whether the player has a body in one. It is
    /// done as it is then, unless they have. False if there is nothing to wait for.
    /// </summary>
    public bool HoldSpawn(ICommonSession player, Action spawn)
    {
        if (!_enabled || Listed && !SpawnsWait)
            return false;

        _early[player.UserId] = spawn;
        return true;
    }

    /// <summary>
    /// Whether new bodies wait for more than the list, such as for a place to wake up in. Switched off, those who wait are let in.
    /// </summary>
    public bool SpawnsWait
    {
        get => _spawnsWait;
        set
        {
            if (_spawnsWait == value)
                return;

            _spawnsWait = value;
            LetIn();
        }
    }

    private bool _spawnsWait;

    /// <summary>Once the list is read: back into their bodies with those who have one, and a new one for the others.</summary>
    private void LetIn()
    {
        if (!Listed)
            return;

        foreach (var player in _players.Sessions)
        {
            if (player.Status == SessionStatus.InGame)
                Return(player);
        }

        // Who has a body needs no place to wake up in. The others may.
        if (SpawnsWait)
            return;

        var early = _early.ToList();
        _early.Clear();
        foreach (var (user, spawn) in early)
        {
            if (!_returning.ContainsKey(user) && !HasBody(user))
                spawn();
        }
    }

    /// <summary>Whether a player's mind is in anything but a ghost.</summary>
    private bool HasBody(NetUserId user)
    {
        return _minds.TryGetMind(user, out _, out var mind)
               && mind.OwnedEntity is { } body
               && !TerminatingOrDeleted(body)
               && !HasComp<GhostComponent>(body);
    }

    /// <summary>Whether the player a mind belongs to is on the server.</summary>
    private bool IsConnected(EntityUid? mind, [NotNullWhen(true)] out NetUserId? user)
    {
        user = CompOrNull<MindComponent>(mind)?.UserId;
        return user != null && _players.TryGetSessionById(user.Value, out var session) && session.Status != SessionStatus.Disconnected;
    }

    /// <summary>Writes on the bodies in a zone whose they are, and lists them by their number.</summary>
    private Dictionary<Guid, Guid> NoteSleepers(HashSet<EntityUid> things)
    {
        var people = new Dictionary<Guid, Guid>();
        foreach (var uid in things)
        {
            if (CompOrNull<MindContainerComponent>(uid)?.Mind is { } mindId && TryComp<MindComponent>(mindId, out var mind) && mind.UserId is { } user)
                EnsureComp<WGShardSleeperComponent>(uid).User = user.UserId;
            else if (!TryComp<WGShardSleeperComponent>(uid, out var left))
                continue;
            else if (HasBody(new NetUserId(left.User)))
                left.User = Guid.Empty;

            var sleeper = Comp<WGShardSleeperComponent>(uid);
            if (sleeper.Body == Guid.Empty)
                sleeper.Body = Guid.NewGuid();
            sleeper.Settled = true;
            people[sleeper.Body] = sleeper.User;
        }

        return people;
    }

    /// <summary>Brings the list of sleepers in line with the file of a zone that counts now.</summary>
    /// <param name="saved">Whether it was written just now, so that nobody can have been saved elsewhere since.</param>
    /// <param name="before">The numbers of the bodies in the file that counted until now.</param>
    private void ListSleepers(WGShard shard, bool saved, IEnumerable<Guid> before)
    {
        var here = PeopleOnDisk(shard).Values.Where(user => user != Guid.Empty).ToHashSet();

        // Also those of whom another zone still has an older copy. It may be the one that counts now, or no longer.
        var touched = PeopleOnDisk(shard).Keys.Union(before)
            .SelectMany(number => _shards.Values.Select(other => PeopleOnDisk(other).GetValueOrDefault(number)))
            .Where(user => user != Guid.Empty)
            .Select(user => new NetUserId(user));
        foreach (var user in _sleepers.Where(pair => pair.Value == shard).Select(pair => pair.Key).Union(touched).ToList())
        {
            // Its file may have got older, so that somebody's newest is another zone's now.
            var at = saved && here.Contains(user.UserId)
                ? shard
                : _shards.Values.Where(other => PeopleOnDisk(other).Any(body => body.Value == user.UserId && !IsNewerElsewhere(other, body.Key))).MaxBy(other => other.File, StringComparer.Ordinal);
            if (at != null)
                _sleepers[user] = at;
            else
                _sleepers.Remove(user);
        }
    }

    /// <summary>The bodies in the file of a zone that counts, by their number, and whose they are. Without those who have left for another server.</summary>
    private IReadOnlyDictionary<Guid, Guid> PeopleOnDisk(WGShard shard)
    {
        if (shard.File is not { } file || !shard.People.TryGetValue(file, out var people))
            return NoPeople;

        return people.Keys.Any(_inNoFile.Contains) ? people.Where(body => !_inNoFile.Contains(body.Key)).ToDictionary() : people;
    }

    /// <summary>How many people a zone is home to for the moment, on the server or not.</summary>
    public int CountPeople(WGShard shard) => CountPeople().GetValueOrDefault(shard);

    /// <summary>The same for every zone, in one go over them all. Zones without anybody aren't in it.</summary>
    public Dictionary<WGShard, int> CountPeople()
    {
        // A body can be in the files of several zones. The newest one has it.
        var newest = new Dictionary<Guid, string>();
        foreach (var shard in _shards.Values)
        {
            foreach (var number in PeopleOnDisk(shard).Keys)
            {
                if (!newest.TryGetValue(number, out var file) || string.CompareOrdinal(shard.File, file) > 0)
                    newest[number] = shard.File!;
            }
        }

        var here = Bodies().GroupBy(uid => Transform(uid).MapUid!.Value).ToDictionary(group => group.Key, group => group.Count());
        var counts = new Dictionary<WGShard, int>();
        foreach (var shard in _shards.Values)
        {
            var count = shard.Map is { } map && !TerminatingOrDeleted(map)
                ? here.GetValueOrDefault(map)
                : PeopleOnDisk(shard).Count(body => body.Value != Guid.Empty && newest[body.Key] == shard.File);
            if (count > 0)
                counts[shard] = count;
        }

        return counts;
    }

    /// <summary>Whether another zone has a body in a file that was written after this zone's.</summary>
    private bool IsNewerElsewhere(WGShard shard, Guid number)
    {
        return _shards.Values.Any(other => other != shard && PeopleOnDisk(other).ContainsKey(number) && string.CompareOrdinal(other.File, shard.File) > 0);
    }

    /// <summary>Whether a body that was loaded with a zone is somewhere else as well, and newer there.</summary>
    private bool IsCopy(WGShard shard, Entity<WGShardSleeperComponent> body)
    {
        if (body.Comp.Body == Guid.Empty)
            return false;

        var query = AllEntityQuery<WGShardSleeperComponent>();
        while (query.MoveNext(out var uid, out var other))
        {
            // Of two zones that are loaded at once, neither knows yet. Their files tell.
            if (uid != body.Owner && other.Settled && other.Body == body.Comp.Body && !TerminatingOrDeleted(uid))
                return true;
        }

        return _inNoFile.Contains(body.Comp.Body) || IsNewerElsewhere(shard, body.Comp.Body);
    }

    /// <summary>
    /// Goes over the people a zone was loaded with. A body that is somewhere else by now is taken out, and whoever is on the
    /// server or was in this round gets theirs back. One whose player lives on in quite another body just stays there, with
    /// all it has.
    /// </summary>
    private void TakeInSleepers(WGShard shard, EntityUid map)
    {
        var bodies = new List<Entity<WGShardSleeperComponent>>();
        var query = AllEntityQuery<WGShardSleeperComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sleeper, out var xform))
        {
            if (xform.MapUid == map)
                bodies.Add((uid, sleeper));
        }

        foreach (var (body, sleeper) in bodies)
        {
            if (IsCopy(shard, (body, sleeper)))
            {
                Log.Info($"{ToPrettyString(body)} in {shard} is an old copy: it went elsewhere after this file was written. Taken out.");
                Del(body);
                continue;
            }

            sleeper.Settled = true;
            if (sleeper.User == Guid.Empty)
                continue;

            var user = new NetUserId(sleeper.User);
            if (HasBody(user) || _sleepers.TryGetValue(user, out var other) && other != shard)
            {
                sleeper.User = Guid.Empty;
                continue;
            }

            _sleepers[user] = shard;
            if (!_minds.TryGetMind(user, out var mindId, out var mind) || IsConnected(mindId, out _))
                continue;

            // Still away. The mind waits in the body, as it does in every body whose player has left.
            _minds.TransferTo(mindId.Value, body, ghostCheckOverride: true, createGhost: false, mind: mind);
        }
    }

    /// <summary>
    /// Takes the minds out of the bodies that are about to be deleted because they are on disk. Without this their players
    /// would become ghosts.
    /// </summary>
    private void SendToSleep(EntityUid map)
    {
        var asleep = new List<EntityUid>();
        var query = AllEntityQuery<WGShardSleeperComponent, MindContainerComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var mind, out var xform))
        {
            if (xform.MapUid == map && mind.Mind is { } mindId && !IsConnected(mindId, out _))
                asleep.Add(mindId);
        }

        foreach (var mindId in asleep)
        {
            _minds.UnVisit(mindId);
            _minds.TransferTo(mindId, null, createGhost: false);
        }
    }

    /// <summary>Wakes the zones of those who are back, and puts them into their bodies.</summary>
    private void LetReturn()
    {
        if (_returning.Count == 0 || _ticker is { DummyTicker: false, RunLevel: not GameRunLevel.InRound })
            return;

        foreach (var (user, asked) in _returning.ToList())
        {
            if (!_players.TryGetSessionById(user, out var player) || HasBody(user))
            {
                _returning.Remove(user);
                continue;
            }

            if (!_userDb.IsLoadComplete(player))
                continue;

            if (FindSleeper(user) is { } body)
            {
                _returning.Remove(user);
                PutBack(player, body);
                continue;
            }

            if (!_sleepers.TryGetValue(user, out var shard))
            {
                _returning.Remove(user);
                continue;
            }

            var attempt = new WGShardReturnAttemptEvent(shard);
            RaiseLocalEvent(ref attempt);
            if (attempt.NotYet)
                continue;

            switch (shard.State)
            {
                case WGShardState.Awake:
                    Log.Info($"The body {player} left in {shard} is no longer there.");
                    _sleepers.Remove(user);
                    break;
                case WGShardState.Stored when asked && shard is { Busy: false, Fault: { } fault }:
                    Log.Error($"{player} can't get back into {shard}: {fault}");
                    _returning.Remove(user);
                    break;
                case WGShardState.Stored when !asked:
                    _returning[user] = true;
                    Wake(shard);
                    break;
                case WGShardState.Leaving:
                    Wake(shard);
                    break;
            }
        }
    }

    /// <summary>The body a player left somewhere where time runs, or null.</summary>
    private EntityUid? FindSleeper(NetUserId user)
    {
        var query = EntityQueryEnumerator<WGShardSleeperComponent, TransformComponent>();
        while (query.MoveNext(out var body, out var sleeper, out var xform))
        {
            if (sleeper.User == user.UserId && xform.MapUid != null && !TerminatingOrDeleted(body))
                return body;
        }

        return null;
    }

    private void PutBack(ICommonSession player, EntityUid body)
    {
        if (!_minds.TryGetMind(player.UserId, out var mindId, out _))
            mindId = _minds.CreateMind(player.UserId, Name(body));

        _minds.TransferTo(mindId.Value, body, ghostCheckOverride: true, createGhost: false);
        _ticker.PlayerJoinGame(player, silent: true);
        Log.Info($"{player} is back in {ToPrettyString(body)}.");
        var ev = new WGShardSleeperWokeEvent(player.UserId, body);
        RaiseLocalEvent(body, ref ev, true);
    }
}