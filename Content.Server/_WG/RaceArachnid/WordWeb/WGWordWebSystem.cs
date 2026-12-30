using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceArachnid.WordWeb;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Paper;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceArachnid.WordWeb;

/// <summary>
/// Webs with a few words in them, across a wall or a doorway. What may be written and what is logged is as for paper.
/// Walking through one tears it.
/// </summary>
public sealed partial class WGWordWebSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGSilkSystem _silk = default!;
    [Dependency] private WGSilkWebSystem _webs = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    /// <summary>How close to the middle of a doorway someone would tear the web as it is hung.</summary>
    private const float DoorwayRange = 0.75f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWordWeaverComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGWordWeaverComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGWordWeaverComponent, WGWeaveWordsEvent>(OnWeave);
        SubscribeLocalEvent<WGWordWeaverComponent, WGWeaveWordsDoAfterEvent>(OnWoven);
        SubscribeLocalEvent<WGWordWebComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGWordWebComponent, StartCollideEvent>(OnWalkedInto);
    }

    private void OnMapInit(Entity<WGWordWeaverComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGWordWeaverComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    #region Weaving

    private void OnWeave(Entity<WGWordWeaverComponent> ent, ref WGWeaveWordsEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(ent, out var actor) || _turf.GetTileRef(args.Target) is not { } turf)
            return;

        args.Handled = true;
        if (!CanWeave(ent, turf.GridUid, turf.GridIndices))
            return;

        var session = actor.PlayerSession;
        _dialog.OpenDialog(session,
            Loc.GetString("wg-word-web-title"),
            Loc.GetString("wg-word-web-prompt", ("max", ent.Comp.MaxLength)),
            (string text) =>
            {
                // The dialog may outlast the body.
                if (session.AttachedEntity == ent.Owner && !TerminatingOrDeleted(ent) && HasComp<WGWordWeaverComponent>(ent))
                    TryWeave(ent, turf.GridUid, turf.GridIndices, text);
            });
    }

    /// <summary>Starts to weave a text across a tile. Everything is asked again, as time has passed over the writing.</summary>
    public bool TryWeave(Entity<WGWordWeaverComponent> ent, EntityUid grid, Vector2i tile, string text)
    {
        if (!CanWeave(ent, grid, tile))
            return false;

        text = Clean(ent, text);
        if (text.Length == 0)
        {
            _silk.Tell(ent, "wg-word-web-empty");
            return false;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.WeaveTime, new WGWeaveWordsDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        ent.Comp.Weaving = new WGWordsInHand(grid, tile, text);
        return true;
    }

    private void OnWoven(Entity<WGWordWeaverComponent> ent, ref WGWeaveWordsDoAfterEvent args)
    {
        if (args.Handled || ent.Comp.Weaving is not { } words)
            return;

        args.Handled = true;
        ent.Comp.Weaving = null;
        if (args.Cancelled || !CanWeave(ent, words.Grid, words.Tile) || !TryComp<MapGridComponent>(words.Grid, out var grid)
            || !_silk.TrySpend(ent, ent.Comp.SilkCost))
            return;

        var web = SpawnAttachedTo(ent.Comp.Web, _silk.CenterOf((words.Grid, grid), words.Tile));
        Comp<WGWordWebComponent>(web).Text = words.Text;
        var moved = _webs.Claim((web, Comp<WGSilkWebComponent>(web)), ent);
        _silk.Tell(ent, moved ? "wg-word-web-woven-moved" : "wg-word-web-woven");
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(ent.Owner):player} has woven {ToPrettyString(web):entity} at {Transform(web).Coordinates} with the following text: {words.Text}");
    }

    /// <summary>One line of plain text, passed through the same checks as text written on paper.</summary>
    private string Clean(Entity<WGWordWeaverComponent> ent, string text)
    {
        text = WGWrittenTextEvent.Apply(EntityManager, ent, FormattedMessage.RemoveMarkupPermissive(text));
        text = text.ReplaceLineEndings(" ").Trim();
        return text.Length > ent.Comp.MaxLength ? text[..ent.Comp.MaxLength].TrimEnd() : text;
    }

    /// <summary>Whether this body can weave words across a tile now, telling it why not.</summary>
    public bool CanWeave(Entity<WGWordWeaverComponent> ent, EntityUid gridUid, Vector2i tile)
    {
        if (!_silk.CanAct(ent) || !MayWrite(ent) || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        if (Refusal(ent, (gridUid, grid), tile) is { } refusal)
        {
            _silk.Tell(ent, refusal);
            return false;
        }

        return _silk.HasSilk(ent, ent.Comp.SilkCost);
    }

    /// <summary>Whoever can't write on paper can't write in silk.</summary>
    private bool MayWrite(EntityUid uid)
    {
        var ev = new PaperWriteAttemptEvent(uid);
        RaiseLocalEvent(uid, ref ev);
        if (ev.Cancelled && ev.FailReason != null)
            _popup.PopupEntity(Loc.GetString(ev.FailReason), uid, uid);

        return !ev.Cancelled;
    }

    /// <summary>
    /// Why no web can hang on a tile, or null if one can: on a bare wall, or between two walls with nothing in the way
    /// but a door that stands open.
    /// </summary>
    private string? Refusal(EntityUid uid, Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_maps.TryGetTileRef(grid.Owner, grid.Comp, tile, out var turf) || turf.Tile.IsEmpty)
            return "wg-word-web-no-place";

        if (!_silk.Reaches(uid, grid, tile))
            return "wg-arachnid-refuse-far";

        if (_webs.HasWeb(grid, tile))
            return "wg-arachnid-refuse-web";

        var wall = false;
        var open = false;
        foreach (var anchored in _maps.GetAnchoredEntities(grid, tile))
        {
            if (TryComp<DoorComponent>(anchored, out var door))
            {
                if (door.State != DoorState.Open)
                    return "wg-word-web-door-shut";

                open = true;
            }

            wall |= _tags.HasTag(anchored, WallTag);
        }

        // Signs, screens and alarms have to stay readable and in reach.
        if (HasWallMount(grid, tile))
            return "wg-word-web-mounted";

        if (wall)
            return null;

        if (!open && _turf.IsTileBlocked(turf, CollisionGroup.Impassable | CollisionGroup.MidImpassable) || !IsDoorway(grid, tile))
            return "wg-word-web-no-place";

        // A cloaked body in the way tears the web instead, as anyone would.
        return _silk.SomeoneAt(grid, tile, DoorwayRange) is not { } other ? null
            : other == uid ? "wg-word-web-step-out"
            : "wg-word-web-someone";
    }

    /// <summary>Whether anything hangs on a tile. Posters and signs aren't anchored, and don't collide.</summary>
    private bool HasWallMount(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var near = new HashSet<Entity<WallMountComponent>>();
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, tile, near, flags: LookupFlags.Uncontained);
        foreach (var mount in near)
        {
            // One on the next tile can reach over the edge.
            if (_maps.TileIndicesFor(grid, Transform(mount).Coordinates) == tile)
                return true;
        }

        return false;
    }

    /// <summary>Whether a tile lies between two walls or windows, side to side or up and down.</summary>
    private bool IsDoorway(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return IsSolid(grid, tile + Vector2i.Left) && IsSolid(grid, tile + Vector2i.Right)
               || IsSolid(grid, tile + Vector2i.Up) && IsSolid(grid, tile + Vector2i.Down);
    }

    private bool IsSolid(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _turf.IsTileBlocked(grid.Owner, tile, CollisionGroup.Impassable, grid.Comp);
    }

    #endregion

    /// <summary>Anyone who looks at it reads it, from as far as they can see it.</summary>
    private void OnExamined(Entity<WGWordWebComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Text.Length > 0)
            args.PushMarkup(Loc.GetString("wg-word-web-examine", ("text", FormattedMessage.EscapeText(ent.Comp.Text))));
    }

    private void OnWalkedInto(Entity<WGWordWebComponent> ent, ref StartCollideEvent args)
    {
        if (HasComp<MobStateComponent>(args.OtherEntity) && TryComp<WGSilkWebComponent>(ent, out var silk))
            _webs.Tear((ent, silk));
    }
}
