using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Headshot;
using Content.Server._WG.Wolfmed.Gore;
using Content.Server.Administration.Logs;
using Content.Server.Forensics;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Fluids;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceTajaran;

/// <summary>
/// Signs scratched in walls, rocks and doors. Everyone sees the scratches and anyone can take them off; those who
/// scratch signs themselves, or know a Tajaran language, read what they say.
/// </summary>
public sealed partial class WGCaravanSignSystem : EntitySystem
{
    [Dependency] private HeadshotSystem _faces = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    /// <summary>
    /// The languages of a people who scratch signs. Plain strings, so one that doesn't exist here is only never spoken.
    /// </summary>
    private static readonly string[] Languages = { "SiikMaas", "SiikTajr", "SiikQara", "NalRasan", "YaSsa", "Delvahii" };

    /// <summary>The most signs one ship carries, the most of those by one maker, and the most any other place carries.</summary>
    public const int MaxPerShip = 6;
    public const int MaxPerMakerOnShip = 2;
    public const int MaxPerPlace = 40;

    private const string Welding = "Welding";
    private const float WeldFuel = 1f;
    private const float RemoveSeconds = 3f;

    /// <summary>Each player's signs, oldest first, whichever body they are in.</summary>
    private readonly Dictionary<NetUserId, List<EntityUid>> _players = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCaravanScratcherComponent, WGScratchSignDoAfterEvent>(OnScratched);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, GetVerbsEvent<InteractionVerb>>(OnGetRemoveVerb);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, WGRemoveSignDoAfterEvent>(OnRemoved);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _players.Clear());
    }

    #region Scratching

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null
            || !TryComp<WGCaravanScratcherComponent>(args.User, out var claws)
            || !IsSurface(args.Target))
            return;

        var user = new Entity<WGCaravanScratcherComponent>(args.User, claws);
        var surface = args.Target;
        var category = new VerbCategory("wg-caravan-sign-category", null);
        var refusal = Refusal(user, PlayerOf(user), surface);
        foreach (var sign in _proto.EnumeratePrototypes<WGCaravanSignPrototype>().OrderBy(sign => sign.Order))
        {
            args.Verbs.Add(new Verb
            {
                Category = category,
                Text = Loc.GetString(sign.Name),
                Priority = -sign.Order,
                Disabled = refusal != null,
                Message = refusal == null ? null : Loc.GetString(refusal),
                Act = () => TryScratch(user, surface, sign.ID),
            });
        }

        if (ClanOf(user) is not { } clan)
            return;

        if (IsConcealed(user))
        {
            args.Verbs.Add(new Verb
            {
                Category = category,
                Text = Loc.GetString("wg-caravan-sign-concealed"),
                Message = Loc.GetString("wg-caravan-sign-concealed-why"),
                Priority = -100,
                Disabled = true,
            });
            return;
        }

        args.Verbs.Add(new Verb
        {
            Category = category,
            Text = Loc.GetString(claws.SignsName ? "wg-caravan-sign-unsign" : "wg-caravan-sign-sign", ("clan", clan)),
            Priority = -100,
            CloseMenu = false,
            Act = () => SetSigned(user, !user.Comp.SignsName),
        });
    }

    /// <summary>Chooses whether the scratcher's new signs carry their clan name.</summary>
    public void SetSigned(Entity<WGCaravanScratcherComponent> ent, bool signed)
    {
        ent.Comp.SignsName = signed;
        _popup.PopupEntity(Loc.GetString(signed ? "wg-caravan-sign-signed-on" : "wg-caravan-sign-signed-off"), ent, ent);
    }

    /// <summary>Starts scratching a sign in a surface.</summary>
    public bool TryScratch(Entity<WGCaravanScratcherComponent> ent, EntityUid surface, ProtoId<WGCaravanSignPrototype> sign)
    {
        if (!IsSurface(surface))
            return false;

        var maker = PlayerOf(ent);
        if (Refusal(ent, maker, surface) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGScratchSignDoAfterEvent(sign, maker), ent, surface)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            BreakOnHandChange = false,
            BreakOnDropItem = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _audio.PlayPvs(ent.Comp.Sound, surface);
        _popup.PopupEntity(Loc.GetString("wg-caravan-sign-start", ("user", Identity.Entity(ent, EntityManager)),
            ("surface", surface)), ent);
        return true;
    }

    private void OnScratched(Entity<WGCaravanScratcherComponent> ent, ref WGScratchSignDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } surface || !_proto.HasIndex(args.Sign))
            return;

        // The door may have opened, or someone else finished first.
        if (!IsSurface(surface))
            return;

        if (Refusal(ent, args.Maker, surface) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        args.Handled = true;
        var signs = SignsOf(ent, args.Maker);
        while (signs.Count >= ent.Comp.MaxSigns)
        {
            var oldest = signs[0];
            signs.RemoveAt(0);
            RemComp<WGScratchedSurfaceComponent>(oldest);
            _popup.PopupEntity(Loc.GetString("wg-caravan-sign-faded"), ent, ent);
        }

        var comp = AddComp<WGScratchedSurfaceComponent>(surface);
        comp.Sign = args.Sign;
        comp.Clan = ent.Comp.SignsName && !IsConcealed(ent) ? ClanOf(ent) : null;
        comp.Maker = args.Maker;
        comp.MadeAt = _timing.CurTime;
        comp.MakersSigns = signs;
        signs.Add(surface);

        _adminLog.Add(LogType.CrayonDraw, LogImpact.Low,
            $"{ToPrettyString(ent.Owner):user} scratched the caravan sign {args.Sign.Id} in {ToPrettyString(surface):target} at {Transform(surface).Coordinates}, signed: {comp.Clan ?? "no"}");
    }

    private NetUserId? PlayerOf(EntityUid uid)
    {
        return _player.TryGetSessionByEntity(uid, out var session) ? session.UserId : null;
    }

    private List<EntityUid> SignsOf(Entity<WGCaravanScratcherComponent> ent, NetUserId? maker)
    {
        return maker is { } player ? _players.GetOrNew(player) : ent.Comp.Signs;
    }

    /// <summary>A wall, a rock or a shut door that stands where it was built.</summary>
    private bool IsSurface(EntityUid uid)
    {
        return Transform(uid).Anchored
               && (_tag.HasTag(uid, WallTag)
                   || TryComp<DoorComponent>(uid, out var door) && door.State is DoorState.Closed or DoorState.Welded);
    }

    /// <summary>
    /// Why a scratcher can put no sign on a surface, or null if they can. The sign that would fade to make room for it
    /// doesn't count.
    /// </summary>
    private string? Refusal(Entity<WGCaravanScratcherComponent> ent, NetUserId? maker, EntityUid surface)
    {
        if (HasComp<WGScratchedSurfaceComponent>(surface))
            return "wg-caravan-sign-taken";

        var signs = SignsOf(ent, maker);
        EntityUid? fading = signs.Count >= ent.Comp.MaxSigns ? signs[0] : null;
        var grid = Transform(surface).GridUid;
        var ship = HasComp<ShuttleDeedComponent>(grid);
        var count = 0;
        var own = 0;
        var query = EntityQueryEnumerator<WGScratchedSurfaceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var scratches, out var xform))
        {
            if (uid == fading || xform.GridUid != grid)
                continue;

            count++;
            if (scratches.MakersSigns == signs)
                own++;
        }

        if (ship && own >= MaxPerMakerOnShip)
            return "wg-caravan-sign-own-ship";

        if (count < (ship ? MaxPerShip : MaxPerPlace))
            return null;

        return ship ? "wg-caravan-sign-full-ship" : "wg-caravan-sign-full";
    }

    /// <summary>Whether the scratcher hides who they are, by the same rule that turns a name into "Unknown".</summary>
    private bool IsConcealed(EntityUid uid)
    {
        return !_faces.IsFaceVisible(uid);
    }

    /// <summary>The last word of a name that has more than one, which a Tajaran calls their clan.</summary>
    private string? ClanOf(EntityUid uid)
    {
        var words = Name(uid).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length > 1 ? words[^1] : null;
    }

    #endregion

    #region Reading

    private void OnExamined(Entity<WGScratchedSurfaceComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(WGScratchedSurfaceComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-caravan-sign-scratches"));
            if (!args.IsInDetailsRange || !CanRead(args.Examiner) || !_proto.TryIndex(ent.Comp.Sign, out var sign))
                return;

            args.PushMarkup(Loc.GetString("wg-caravan-sign-meaning", ("sign", Loc.GetString(sign.Name))));
            args.PushMarkup(Loc.GetString("wg-caravan-sign-age",
                ("minutes", (int) (_timing.CurTime - ent.Comp.MadeAt).TotalMinutes)));
            args.PushMarkup(ent.Comp.Clan is { } clan
                ? Loc.GetString("wg-caravan-sign-by", ("clan", FormattedMessage.EscapeText(clan)))
                : Loc.GetString("wg-caravan-sign-by-nobody"));
        }
    }

    /// <summary>
    /// Whether someone reads the signs: they scratch their own, or they have learned to speak a Tajaran language. One that
    /// a translator or an implant lends them doesn't count.
    /// </summary>
    public bool CanRead(EntityUid uid)
    {
        return HasComp<WGCaravanScratcherComponent>(uid)
               || TryComp<LanguageKnowledgeComponent>(uid, out var known)
               && Languages.Any(language => known.SpokenLanguages.Contains(language));
    }

    #endregion

    #region Removing

    private static bool Wipes(IEntityManager entities, EntityUid tool)
    {
        return entities.HasComponent<AbsorbentComponent>(tool) || entities.HasComponent<CleansForensicsComponent>(tool);
    }

    /// <summary>
    /// A click with soap, a mop or a rag, once there is nothing else for it to clean: a blood coating is wiped
    /// before this is raised, while prints and blood splats on the tile come after. A welder needs the right-click entry, so scratches on a door or a hull never stand in the way
    /// of welding it.
    /// </summary>
    private void OnInteractUsing(Entity<WGScratchedSurfaceComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Wipes(EntityManager, args.Used)
            || HasComp<CleansForensicsComponent>(args.Used) && HasEvidence(ent)
            || HasComp<AbsorbentComponent>(args.Used) && HasSplats(ent))
            return;

        args.Handled = TryRemove(ent, args.User, args.Used);
    }

    /// <summary>Whether a mop or a rag has blood to wash off the surface's tile, as AbsorbentSystem decides it.</summary>
    private bool HasSplats(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var comp)
               && _gore.HasCleanables(grid, comp, _map.TileIndicesFor(grid, comp, xform.Coordinates));
    }

    /// <summary>Whether soap has prints, fibers or DNA to take off, as ForensicsSystem counts them.</summary>
    private bool HasEvidence(EntityUid uid)
    {
        return TryComp<ForensicsComponent>(uid, out var forensics)
               && (forensics.Fingerprints.Count + forensics.Fibers.Count > 0
                   || forensics.DNAs.Count > 0 && forensics.CanDnaBeCleaned);
    }

    private void OnGetRemoveVerb(Entity<WGScratchedSurfaceComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using is not { } tool
            || !Wipes(EntityManager, tool) && !_tool.HasQuality(tool, Welding))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-caravan-sign-remove"),
            Act = () => TryRemove(ent, user, tool),
        });
    }

    /// <summary>Starts taking a sign off with something that wipes or welds.</summary>
    public bool TryRemove(Entity<WGScratchedSurfaceComponent> ent, EntityUid user, EntityUid tool)
    {
        if (!Wipes(EntityManager, tool))
            return _tool.UseTool(tool, user, ent, RemoveSeconds, Welding, new WGRemoveSignDoAfterEvent(), WeldFuel);

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(RemoveSeconds),
            new WGRemoveSignDoAfterEvent(), ent, ent, tool)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private void OnRemoved(Entity<WGScratchedSurfaceComponent> ent, ref WGRemoveSignDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-caravan-sign-gone"), ent, args.User);
        _adminLog.Add(LogType.CrayonDraw, LogImpact.Low,
            $"{ToPrettyString(args.User):user} removed the caravan sign {ent.Comp.Sign.Id} from {ToPrettyString(ent.Owner):target}");
        RemCompDeferred(ent, ent.Comp);
    }

    /// <summary>Taken off, faded, or gone with its wall: the maker has room for another.</summary>
    private void OnShutdown(Entity<WGScratchedSurfaceComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.MakersSigns?.Remove(ent);
    }

    #endregion
}