using System.Linq;
using Content.Server.Administration.Logs;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceGoblin.DigDeep;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.RatKing;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceGoblin.DigDeep;

/// <summary>
/// The long dig through a bin. It pays once for each bin that came with a station or a site, and never for one that a
/// player built, bought or moved in with a ship.
/// </summary>
public sealed partial class WGDeepDigSystem : EntitySystem
{
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGGoblinBodySystem _body = default!;

    private static readonly SpriteSpecifier DigIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/magnifying-glass.svg.192dpi.png"));

    /// <summary>How far from the bin a digger may be.</summary>
    private const float Reach = 2f;

    /// <summary>When each player may dig again. It goes with the player and ends with the round.</summary>
    private readonly Dictionary<string, TimeSpan> _waits = new();

    /// <summary>Bins of a map that is being loaded, until it is map-initialized.</summary>
    private readonly HashSet<EntityUid> _mapped = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RatKingRummageableComponent, ComponentStartup>(OnBinStartup);
        SubscribeLocalEvent<RatKingRummageableComponent, MapInitEvent>(OnBinMapInit);
        SubscribeLocalEvent<ShuttleDeedComponent, ComponentStartup>(OnDeed);
        SubscribeLocalEvent<WGDeepDiggerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGDeepDiggerComponent, WGDeepDigDoAfterEvent>(OnDug);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>
    /// Notes a bin that starts before its grid is map-initialized. That is one saved with the grid, or one put on a grid
    /// made in the round, which the engine never map-initializes.
    /// </summary>
    private void OnBinStartup(Entity<RatKingRummageableComponent> ent, ref ComponentStartup args)
    {
        if (Transform(ent).GridUid is { } grid && LifeStage(grid) < EntityLifeStage.MapInitialized)
            _mapped.Add(ent);
    }

    /// <summary>A loaded grid is map-initialized just before its bins. A grid made in the round still isn't.</summary>
    private void OnBinMapInit(Entity<RatKingRummageableComponent> ent, ref MapInitEvent args)
    {
        if (_mapped.Remove(ent) && Transform(ent).GridUid is { } grid && LifeStage(grid) >= EntityLifeStage.MapInitialized)
            EnsureComp<WGDeepBinComponent>(ent).Home = grid;
    }

    /// <summary>A deed is on ships and on ID cards. It can come off a ship again, and the mark stays.</summary>
    private void OnDeed(Entity<ShuttleDeedComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<MapGridComponent>(ent))
            EnsureComp<WGOnceOwnedShipComponent>(ent);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _waits.Clear();
        _mapped.Clear();
    }

    private void OnGetVerbs(Entity<WGDeepDiggerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || !HasComp<RatKingRummageableComponent>(args.Target))
            return;

        var bin = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-goblin-dig-verb"),
            Message = Loc.GetString("wg-goblin-dig-verb-message"),
            Icon = DigIcon,
            Act = () => TryStart(ent, bin),
        });
    }

    /// <summary>Why this bin can't be dug by this digger now, in words, or null.</summary>
    private string? Refusal(Entity<WGDeepDiggerComponent> ent, EntityUid bin)
    {
        if (_body.Refusal(ent) is { } body)
            return Loc.GetString(body);

        if (!TryComp<RatKingRummageableComponent>(bin, out var rummage) || rummage.Looted
            || !TryComp<WGDeepBinComponent>(bin, out var deep) || !AtHome((bin, deep)))
            return Loc.GetString("wg-goblin-dig-nothing");

        if (deep.Dug)
            return Loc.GetString("wg-goblin-dig-done-before");

        if (_waits.TryGetValue(_body.PlayerKey(ent), out var until) && until > _timing.CurTime)
            return Loc.GetString("wg-goblin-dig-wait", ("minutes", (int) Math.Ceiling((until - _timing.CurTime).TotalMinutes)));

        return null;
    }

    /// <summary>Whether a bin stands where it came with its map, on a grid that no player ever owned.</summary>
    private bool AtHome(Entity<WGDeepBinComponent> bin)
    {
        var xform = Transform(bin);
        return xform.Anchored
               && xform.GridUid is { } grid
               && grid == bin.Comp.Home
               && !HasComp<WGOnceOwnedShipComponent>(grid)
               && !HasComp<ShipOwnershipComponent>(grid)
               && !HasComp<WGShipCommandComponent>(grid);
    }

    /// <summary>Climbs in, if there is a reason to.</summary>
    public bool TryStart(Entity<WGDeepDiggerComponent> ent, EntityUid bin)
    {
        if (Refusal(ent, bin) is { } refusal)
        {
            _popup.PopupEntity(refusal, bin, ent);
            return false;
        }

        if (HasComp<WGDeepDiggingComponent>(ent)
            || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.DigTime, new WGDeepDigDoAfterEvent(), ent, bin)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                DistanceThreshold = Reach,
            }, out var id))
            return false;

        var digging = EnsureComp<WGDeepDiggingComponent>(ent);
        digging.Dig = id;
        digging.NextSound = _timing.CurTime;

        _popup.PopupEntity(Loc.GetString("wg-goblin-dig-start", ("bin", bin)), bin, ent);
        _popup.PopupEntity(Loc.GetString("wg-goblin-dig-start-others", ("user", Identity.Entity(ent, EntityManager)), ("bin", bin)),
            bin, Filter.PvsExcept(ent), true);
        return true;
    }

    private void OnDug(Entity<WGDeepDiggerComponent> ent, ref WGDeepDigDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        RemComp<WGDeepDiggingComponent>(ent);
        if (args.Cancelled || args.Target is not { } bin)
            return;

        // Someone else may have got to the bottom first.
        if (Refusal(ent, bin) is { } refusal)
        {
            _popup.PopupEntity(refusal, bin, ent);
            return;
        }

        Comp<WGDeepBinComponent>(bin).Dug = true;
        _waits[_body.PlayerKey(ent)] = _timing.CurTime + ent.Comp.Wait;

        var found = new List<string>();
        foreach (var id in _tables.GetSpawns(_prototypes.Index(ent.Comp.Finds)).ToList())
        {
            found.Add(Name(SpawnAtPosition(id, Transform(ent).Coordinates)));
        }

        var what = string.Join(", ", found.Distinct());
        _popup.PopupEntity(Loc.GetString("wg-goblin-dig-found", ("what", what)), ent, ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):actor} dug to the bottom of {ToPrettyString(bin):target} and found {what}");
    }

    /// <summary>Keeps a dig heard, and lets nobody stay blind after one that ended in some other way.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGDeepDiggingComponent, WGDeepDiggerComponent>();
        while (query.MoveNext(out var uid, out var digging, out var digger))
        {
            if (!_doAfter.IsRunning(digging.Dig))
            {
                RemCompDeferred<WGDeepDiggingComponent>(uid);
                continue;
            }

            if (now < digging.NextSound)
                continue;

            digging.NextSound = now + digger.SoundEvery;
            _audio.PlayPvs(digger.Sound, uid, AudioParams.Default.WithMaxDistance(digger.SoundRange).WithVolume(2f));
        }
    }
}
