using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Shared._WG.GhostHide;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Follower;
using Content.Shared.Ghost;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.GhostHide;

/// <summary>
/// The players a player hid from their own ghost. A hide is between two accounts and lasts until staff undo it; it is in force
/// only while who made it is a ghost without active staff rights. The client is told which entities to leave out.
/// </summary>
public sealed partial class WGGhostHideSystem : EntitySystem
{
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>The longest character name kept with a hide.</summary>
    private const int MaxName = 128;

    /// <summary>Whom each connected player hid.</summary>
    private readonly Dictionary<NetUserId, List<WolfgateGhostHide>> _hides = new();

    /// <summary>The names of the hides staff undid while a player was away, to be told once the player's data is loaded.</summary>
    private readonly Dictionary<NetUserId, List<WolfgateGhostHide>> _untold = new();

    /// <summary>Who is hidden from whom right now, for every player whose hides are in force.</summary>
    private readonly Dictionary<NetUserId, HashSet<NetUserId>> _active = new();

    /// <summary>What each of them was last told to leave out.</summary>
    private readonly Dictionary<NetUserId, HashSet<NetEntity>> _sent = new();

    /// <summary>The players to look at again this tick.</summary>
    private readonly HashSet<NetUserId> _changed = new();
    private readonly HashSet<NetUserId> _saving = new();
    private bool _enabled;
    private ISawmill _log = default!;

    /// <summary>Whether anybody's hides are in force, so that nobody else pays for them.</summary>
    public bool AnyActive => _active.Count > 0;

    public override void Initialize()
    {
        base.Initialize();
        _log = Logger.GetSawmill("wg.ghosthide");
        InitializeBodies();
        SubscribeNetworkEvent<WGGhostHideRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGGhostHideUndoRequestEvent>(OnUndoRequest);
        SubscribeNetworkEvent<WGGhostHideListRequestEvent>((_, args) => SendList(args.SenderSession));
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<GhostComponent, StartedFollowingEntityEvent>(OnFollow);
        Subs.CVar(_cfg, WGGhostHideCVars.Enabled, OnEnabled, true);
        _userDb.AddOnLoadPlayer(LoadPlayer);
        _userDb.AddOnFinishLoad(TellUndone);
        _userDb.AddOnPlayerDisconnect(Forget);
        _admin.OnPermsChanged += OnPermsChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admin.OnPermsChanged -= OnPermsChanged;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_changed.Count == 0)
            return;

        var changed = _changed.ToArray();
        _changed.Clear();
        foreach (var user in changed)
        {
            Refresh(user);
        }
    }

    /// <summary>Whether whoever played a body is hidden from a player now, or it is a mech with nobody but them in it.</summary>
    public bool Hides(NetUserId viewer, EntityUid uid)
    {
        return _active.TryGetValue(viewer, out var hidden)
            && (PlayerOf(uid) is { } who && hidden.Contains(who) || PilotOf(uid) is { } pilot && PlayerOf(pilot) is { } inside && hidden.Contains(inside));
    }

    /// <summary>Whether a player is hidden from another now.</summary>
    public bool Hides(NetUserId viewer, NetUserId who)
    {
        return _active.TryGetValue(viewer, out var hidden) && hidden.Contains(who);
    }

    /// <summary>The players hidden from one now, or null for none.</summary>
    public IReadOnlySet<NetUserId>? HiddenFrom(NetUserId viewer) => _active.GetValueOrDefault(viewer);

    /// <summary>
    /// Hides whoever plays a target from a player's ghost, for good. The hidden player is told nothing, and the player isn't told
    /// whose account it is.
    /// </summary>
    public async Task<WGGhostHideResult> HideAsync(ICommonSession session, EntityUid target, string note)
    {
        var user = session.UserId;
        if (!_enabled || !_hides.TryGetValue(user, out var hides))
            return WGGhostHideResult.Off;
        if (session.AttachedEntity is not { Valid: true } ghost || !HasComp<GhostComponent>(ghost))
            return WGGhostHideResult.NotGhost;
        if (TerminatingOrDeleted(target) || PlayerOf(target) is not { } who || who == user)
            return WGGhostHideResult.Nobody;
        if (hides.Any(hide => hide.HiddenUserId == who.UserId))
            return WGGhostHideResult.Already;
        if (hides.Count >= _cfg.GetCVar(WGGhostHideCVars.Limit))
            return WGGhostHideResult.TooMany;

        // One at a time, so that nobody gets past the limit.
        if (!_saving.Add(user))
            return WGGhostHideResult.Failed;

        var saved = new WolfgateGhostHide
        {
            PlayerUserId = user.UserId,
            HiddenUserId = who.UserId,
            PlayerCharacter = CharacterName(ghost, user),
            HiddenCharacter = CharacterName(target, who),
            Note = Cut(FormattedMessage.RemoveMarkupPermissive(note).ReplaceLineEndings(" ").Trim(), WGGhostHideRequestEvent.MaxNote),
            CreatedAt = DateTime.UtcNow,
        };
        _adminLog.Add(LogType.WGGhostHide, LogImpact.Medium,
            $"{ToPrettyString(ghost):player} hid {AccountName(who)} ({ToPrettyString(target):target}) from their ghost: {saved.Note}");
        try
        {
            saved.Id = await _db.AddGhostHideAsync(saved);
        }
        catch (Exception e)
        {
            _log.Error($"Saving a hide of {user} failed: {e}");
            return WGGhostHideResult.Failed;
        }
        finally
        {
            _saving.Remove(user);
        }

        // Back after a lost connection, the player may have it from the database already.
        if (_hides.TryGetValue(user, out var now) && now.All(hide => hide.Id != saved.Id))
            now.Add(saved);
        _changed.Add(user);
        if (_player.TryGetSessionById(user, out var current))
            SendList(current);
        return WGGhostHideResult.Hidden;
    }

    /// <summary>Puts a player's wish to have a hide undone on the staff panel. False when it isn't theirs or was asked before.</summary>
    public async Task<bool> RequestUndoAsync(ICommonSession session, int id)
    {
        if (!_hides.TryGetValue(session.UserId, out var hides) || hides.Find(row => row.Id == id) is not { RequestedAt: null } hide)
            return false;

        hide.RequestedAt = DateTime.UtcNow;
        SendList(session);
        _adminLog.Add(LogType.WGGhostHide, LogImpact.Low,
            $"{session:player} asked for their hide of {AccountName(new NetUserId(hide.HiddenUserId))} ({hide.HiddenCharacter}) to be undone");
        try
        {
            await _db.RequestGhostHideUndoAsync(id, hide.RequestedAt.Value);
        }
        catch (Exception e)
        {
            _log.Error($"Saving a request about hide {id} failed: {e}");
            hide.RequestedAt = null;
            if (_player.TryGetSessionById(session.UserId, out var current))
                SendList(current);
            return false;
        }

        _chat.SendAdminAnnouncement(Loc.GetString("wg-ghost-hide-staff-requested", ("player", session.Name), ("hidden", hide.HiddenCharacter)),
            null, AdminFlags.Moderator);
        return true;
    }

    /// <summary>Undoes a hide for staff and tells the player, now or when they are next here. Null when there is no such hide.</summary>
    public async Task<WolfgateGhostHide?> UndoAsync(int id, string staff)
    {
        if (await _db.UndoGhostHideAsync(id, DateTime.UtcNow) is not { } hide)
            return null;

        var user = new NetUserId(hide.PlayerUserId);
        _adminLog.Add(LogType.WGGhostHide, LogImpact.Medium,
            $"{staff} undid the hide of {AccountName(new NetUserId(hide.HiddenUserId))} ({hide.HiddenCharacter}) by {AccountName(user)} ({hide.PlayerCharacter})");
        if (!_hides.ContainsKey(user))
            return hide;

        // Gone from the database first, so that the player can hide them again.
        await _db.DeleteGhostHidesAsync(new[] { id });
        _hides.GetValueOrDefault(user)?.RemoveAll(row => row.Id == id);
        _changed.Add(user);
        if (_player.TryGetSessionById(user, out var session))
        {
            SendList(session);
            Tell(session, new[] { hide });
        }

        return hide;
    }

    private async Task LoadPlayer(ICommonSession session, CancellationToken cancel)
    {
        List<WolfgateGhostHide> saved;
        try
        {
            saved = await _db.GetGhostHidesAsync(session.UserId.UserId, cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Not worth refusing the player for: the hides are only off until they are back.
            _log.Error($"Loading the hides of {session.UserId} failed: {e}");
            return;
        }

        cancel.ThrowIfCancellationRequested();
        _hides[session.UserId] = saved.Where(hide => hide.UndoneAt == null).ToList();
        var untold = saved.Where(hide => hide.UndoneAt != null).ToList();
        if (untold.Count > 0)
            _untold[session.UserId] = untold;
        _changed.Add(session.UserId);
    }

    private void Forget(ICommonSession session)
    {
        _hides.Remove(session.UserId);
        _untold.Remove(session.UserId);
        _active.Remove(session.UserId);
        _sent.Remove(session.UserId);
        _changed.Remove(session.UserId);
    }

    /// <summary>Tells a player of the hides staff undid while they were away. Loading only starts once they are in the game.</summary>
    private async void TellUndone(ICommonSession session)
    {
        if (!_untold.Remove(session.UserId, out var undone))
            return;

        Tell(session, undone);
        try
        {
            await _db.DeleteGhostHidesAsync(undone.Select(hide => hide.Id).ToArray());
        }
        catch (Exception e)
        {
            _log.Error($"Deleting undone hides of {session.UserId} failed: {e}");
        }
    }

    private void Tell(ICommonSession session, IEnumerable<WolfgateGhostHide> undone)
    {
        foreach (var hide in undone)
        {
            _chat.DispatchServerMessage(session, Loc.GetString("wg-ghost-hide-undone", ("name", hide.HiddenCharacter)));
        }
    }

    private void OnEnabled(bool enabled)
    {
        _enabled = enabled;
        _changed.UnionWith(_hides.Keys);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (_hides.ContainsKey(args.Player.UserId))
            _changed.Add(args.Player.UserId);
    }

    /// <summary>However a ghost came to orbit somebody hidden from it, it stops.</summary>
    private void OnFollow(Entity<GhostComponent> ent, ref StartedFollowingEntityEvent args)
    {
        if (AnyActive && TryComp<ActorComponent>(ent, out var actor) && Hides(actor.PlayerSession.UserId, args.Following))
            _changed.Add(actor.PlayerSession.UserId);
    }

    private async void OnRequest(WGGhostHideRequestEvent msg, EntitySessionEventArgs args)
    {
        var target = GetEntity(msg.Target);
        var name = TryComp(target, out MetaDataComponent? meta) ? meta.EntityName : string.Empty;
        var result = await HideAsync(args.SenderSession, target, Cut(msg.Note ?? string.Empty, WGGhostHideRequestEvent.MaxNote * 2));
        if (args.SenderSession.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new WGGhostHideResultEvent(result, name, _cfg.GetCVar(WGGhostHideCVars.Limit)), args.SenderSession.Channel);
    }

    private async void OnUndoRequest(WGGhostHideUndoRequestEvent msg, EntitySessionEventArgs args)
    {
        await RequestUndoAsync(args.SenderSession, msg.Id);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!_enabled || args.User == args.Target || !HasComp<GhostComponent>(args.User) || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var session = actor.PlayerSession;
        if (PlayerOf(args.Target) is not { } who || who == session.UserId || !_hides.TryGetValue(session.UserId, out var hides)
            || hides.Any(hide => hide.HiddenUserId == who.UserId))
            return;

        var target = args.Target;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-ghost-hide-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/eye-low-vision.svg.192dpi.png")),
            Priority = -10,
            Impact = LogImpact.Low,
            Act = () => RaiseNetworkEvent(new WGGhostHideAskEvent(GetNetEntity(target), Name(target)), session.Channel),
        });
    }

    private void SendList(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame)
            return;

        var hides = _hides.GetValueOrDefault(session.UserId) ?? new List<WolfgateGhostHide>();
        RaiseNetworkEvent(new WGGhostHideListEvent(hides
            .OrderByDescending(hide => hide.Id)
            .Select(hide => new WGGhostHideEntry(hide.Id, hide.HiddenCharacter, hide.CreatedAt, hide.RequestedAt != null))
            .ToList()), session.Channel);
    }

    /// <summary>
    /// A body's name for the player to know it by. A ghost without a character goes by its username, which is nobody's business.
    /// </summary>
    private string CharacterName(EntityUid uid, NetUserId user)
    {
        var username = AccountName(user);
        if (Name(uid) != username)
            return Cut(Name(uid), MaxName);

        foreach (var body in BodiesOf(user))
        {
            if (Name(body) != username)
                return Cut(Name(body), MaxName);
        }

        return Loc.GetString("wg-ghost-hide-unnamed");
    }

    private string AccountName(NetUserId user) => _player.TryGetPlayerData(user, out var data) ? data.UserName : user.ToString();

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}
