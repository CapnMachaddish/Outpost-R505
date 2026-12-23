using System.Numerics;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// Food only a nose finds: on a planet, a digger standing still is now and then shown which way something good lies,
/// and digs it up by paw. Each find is its own nose's and exists only here until it is dug up.
/// </summary>
public sealed partial class WGTruffleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGNoseSystem _nose = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;

    private const float NearMin = 6f;
    private const float NearMax = 14f;

    /// <summary>Tiles from a find past which it is lost.</summary>
    private const float LoseRange = 40f;

    /// <summary>Spots tried for a find before the nose gives up until it next settles.</summary>
    private const int Tries = 8;

    /// <summary>Things one find turns up, at most.</summary>
    private const int MaxCount = 2;

    private static readonly TimeSpan FindLasts = TimeSpan.FromMinutes(5);
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTruffleNoseComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTruffleNoseComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGTruffleNoseComponent, WGNoseSettledEvent>(OnSettled);
        SubscribeLocalEvent<WGTruffleNoseComponent, WGGroundSniffedEvent>(OnGroundSniffed);
        SubscribeLocalEvent<WGTruffleNoseComponent, WGPawDigEvent>(OnDig, before: new[] { typeof(WGBuriedCacheSystem) });
        SubscribeLocalEvent<WGTruffleNoseComponent, WGTruffleDigDoAfterEvent>(OnDug);
    }

    private void OnMapInit(Entity<WGTruffleNoseComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextFind = _timing.CurTime + ent.Comp.FirstFind;
    }

    private void OnGetVerbs(Entity<WGTruffleNoseComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner)
            return;

        args.Verbs.Add(new Verb
        {
            Act = () =>
            {
                ent.Comp.Noticing = !ent.Comp.Noticing;
                _popup.PopupEntity(Loc.GetString(ent.Comp.Noticing ? "wg-truffle-noticing" : "wg-truffle-ignoring"), ent, ent);
            },
            Text = Loc.GetString(ent.Comp.Noticing ? "wg-truffle-verb-ignore" : "wg-truffle-verb-notice"),
            Icon = VerbIcon,
        });
    }

    private void OnSettled(Entity<WGTruffleNoseComponent> ent, ref WGNoseSettledEvent args)
    {
        if (!ent.Comp.Noticing || !_ground.TryGetGround(ent, out var ground, out var tile))
            return;

        if (ent.Comp.Ground is { } last
            && (last != ground.Owner || _timing.CurTime >= ent.Comp.Until || (ent.Comp.Tile - tile).Length > LoseRange))
            Forget(ent);

        if (ent.Comp.Ground == null && !TryFind(ent))
            return;

        Point(ent);
    }

    private void OnGroundSniffed(Entity<WGTruffleNoseComponent> ent, ref WGGroundSniffedEvent args)
    {
        if (!_ground.TryGetGround(ent, out var ground, out _) || ent.Comp.Ground != ground.Owner)
            return;

        args.Found = true;
        Point(ent);
    }

    /// <summary>Puts something under soft ground a short walk away, if it is time for it. Only the nose knows of it.</summary>
    public bool TryFind(Entity<WGTruffleNoseComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextFind || !_ground.TryGetGround(ent, out var ground, out var tile))
            return false;

        for (var i = 0; i < Tries; i++)
        {
            var spot = tile + (_random.NextAngle().ToVec() * _random.NextFloat(NearMin, NearMax)).Floored();
            if (!_ground.CanDig(ground, spot))
                continue;

            ent.Comp.Ground = ground.Owner;
            ent.Comp.Tile = spot;
            ent.Comp.ToldNear = false;
            ent.Comp.ToldHere = false;
            ent.Comp.Until = _timing.CurTime + FindLasts;
            return true;
        }

        return false;
    }

    /// <summary>Shows the nose which of eight ways its find lies, or the spot itself once it is in reach.</summary>
    private void Point(Entity<WGTruffleNoseComponent> ent)
    {
        if (ent.Comp.Ground is not { } ground)
            return;

        var target = new Vector2(ent.Comp.Tile.X + 0.5f, ent.Comp.Tile.Y + 0.5f);
        var wisps = new List<WGWisp>();
        if (InReach(ent))
        {
            wisps.Add(new WGWisp(target, 1f));
            if (!ent.Comp.ToldHere)
                _popup.PopupEntity(Loc.GetString("wg-truffle-here"), ent, ent);
            ent.Comp.ToldHere = true;
        }
        else
        {
            var position = Transform(ent).LocalPosition;
            var way = (target - position).GetDir().ToVec();
            wisps.Add(new WGWisp(position + way * 1.2f, 1f));
            wisps.Add(new WGWisp(position + way * 1.9f, 0.6f));
            if (!ent.Comp.ToldNear)
                _popup.PopupEntity(Loc.GetString("wg-truffle-near"), ent, ent);
            ent.Comp.ToldNear = true;
        }

        _nose.SendWisps(ent, WGWispKind.Truffle, ground, wisps, WGGroundNoseSystem.CueSeconds);
    }

    private bool InReach(Entity<WGTruffleNoseComponent> ent)
    {
        return _ground.TryGetGround(ent, out var ground, out var tile) && ent.Comp.Ground == ground.Owner
               && Math.Abs(tile.X - ent.Comp.Tile.X) <= 1 && Math.Abs(tile.Y - ent.Comp.Tile.Y) <= 1;
    }

    private void OnDig(Entity<WGTruffleNoseComponent> ent, ref WGPawDigEvent args)
    {
        if (args.Handled || !InReach(ent))
            return;

        args.Handled = true;
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.DigDelay, new WGTruffleDigDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return;

        if (TryComp<WGPawDiggerComponent>(ent, out var digger))
            _audio.PlayPvs(digger.DigSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-truffle-dig-start"), ent, ent);
    }

    private void OnDug(Entity<WGTruffleNoseComponent> ent, ref WGTruffleDigDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.Ground is not { } ground || !InReach(ent))
            return;

        args.Handled = true;
        var where = new EntityCoordinates(ground, ent.Comp.Tile.X + 0.5f, ent.Comp.Tile.Y + 0.5f);
        Forget(ent);
        var find = _prototypes.Index(ent.Comp.Finds).Pick(_random);
        for (var i = _random.Next(1, MaxCount + 1); i > 0; i--)
        {
            SpawnAtPosition(find, where);
        }

        _popup.PopupEntity(Loc.GetString("wg-truffle-dug"), ent, ent);
    }

    /// <summary>Ends the current find. The next is a full wait away.</summary>
    private void Forget(Entity<WGTruffleNoseComponent> ent)
    {
        ent.Comp.Ground = null;
        ent.Comp.NextFind = _timing.CurTime + ent.Comp.FindEvery;
        _nose.SendWisps(ent, WGWispKind.Truffle, EntityUid.Invalid, new List<WGWisp>(), 0f);
    }
}
