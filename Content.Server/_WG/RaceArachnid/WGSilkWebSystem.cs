using Content.Server.Kitchen.Components;
using Content.Shared.Fluids;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Spider;
using Content.Shared.Temperature;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceArachnid;

/// <summary>Whose a web is, how many of each kind a player has, and what clears one.</summary>
public sealed partial class WGSilkWebSystem : EntitySystem
{
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedToolSystem _tools = default!;

    private static readonly string[] BladeQualities = { "Slicing", "Cutting" };

    /// <summary>Each weaver's webs by prototype, oldest first. A web on a ship that is stored away still counts.</summary>
    private readonly Dictionary<(WGWeaver Weaver, string Kind), List<EntityUid>> _webs = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSilkWebComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGSilkWebComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _webs.Clear());
    }

    #region Whose it is

    /// <summary>Gives a web to its weaver. True if their oldest of the kind fell apart to make room.</summary>
    public bool Claim(Entity<WGSilkWebComponent> web, EntityUid uid)
    {
        var weaver = WeaverOf(uid);
        web.Comp.Weaver = weaver;

        var key = (weaver, MetaData(web).EntityPrototype?.ID ?? string.Empty);
        if (!_webs.TryGetValue(key, out var webs))
            _webs[key] = webs = new List<EntityUid>();

        webs.RemoveAll(other => TerminatingOrDeleted(other) || CompOrNull<WGSilkWebComponent>(other)?.Torn != false);
        webs.Add(web);

        var moved = false;
        while (webs.Count > web.Comp.Max)
        {
            var oldest = webs[0];
            webs.RemoveAt(0);
            if (TryComp<WGSilkWebComponent>(oldest, out var old))
                Tear((oldest, old));
            moved = true;
        }

        return moved;
    }

    /// <summary>Whether a web is this body's own.</summary>
    public bool IsWeaver(Entity<WGSilkWebComponent> web, EntityUid uid)
    {
        return web.Comp.Weaver is { } weaver && weaver == WeaverOf(uid);
    }

    /// <summary>The body a web's weaver is in now, if any.</summary>
    public EntityUid? BodyOf(Entity<WGSilkWebComponent> web)
    {
        if (web.Comp.Weaver is not { } weaver)
            return null;

        if (weaver.Player is not { } player)
            return weaver.Body;

        return _players.TryGetSessionById(player, out var session) ? session.AttachedEntity : null;
    }

    private WGWeaver WeaverOf(EntityUid uid)
    {
        var player = CompOrNull<ActorComponent>(uid)?.PlayerSession.UserId
                     ?? (_minds.TryGetMind(uid, out _, out var mind) ? mind.UserId : null);
        return player == null ? new WGWeaver(null, uid) : new WGWeaver(player, null);
    }

    #endregion

    /// <summary>Whether a web of any kind, a wild one too, is on a tile.</summary>
    public bool HasWeb(Entity<MapGridComponent> grid, Vector2i tile)
    {
        foreach (var anchored in _maps.GetAnchoredEntities(grid, tile))
        {
            if (HasComp<SpiderWebObjectComponent>(anchored)
                || TryComp<WGSilkWebComponent>(anchored, out var web) && !web.Torn)
                return true;
        }

        return false;
    }

    /// <summary>Ends a web.</summary>
    public void Tear(Entity<WGSilkWebComponent> web)
    {
        if (web.Comp.Torn || TerminatingOrDeleted(web))
            return;

        web.Comp.Torn = true;
        _audio.PlayPvs(web.Comp.TearSound, Transform(web).Coordinates);
        QueueDel(web);
    }

    private void OnInteractUsing(Entity<WGSilkWebComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Clears(args.Used))
            return;

        args.Handled = true;
        Tear(ent);
    }

    /// <summary>Whether an item clears a web at a touch: anything sharp, anything burning, and a mop.</summary>
    public bool Clears(EntityUid used)
    {
        if (HasComp<SharpComponent>(used) || HasComp<AbsorbentComponent>(used))
            return true;

        foreach (var quality in BladeQualities)
        {
            if (_tools.HasQuality(used, quality))
                return true;
        }

        var hot = new IsHotEvent();
        RaiseLocalEvent(used, hot);
        return hot.IsHot;
    }

    /// <summary>The tile went out from under it.</summary>
    private void OnAnchorChanged(Entity<WGSilkWebComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && !args.Detaching && !args.Reanchoring && !TerminatingOrDeleted(ent))
            Tear(ent);
    }
}
