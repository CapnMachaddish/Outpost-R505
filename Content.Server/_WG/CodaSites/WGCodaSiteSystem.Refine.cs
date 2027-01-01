using System.Linq;
using System.Numerics;
using Content.Server._Mono.Radar;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Systems;
using Content.Shared.Power.Components;
using Robust.Shared.Random;
using Content.Shared._WG.Lattice;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.CodaSites;

/// <summary>The sites' second layer: the lamp, the keeper's gift, feeding the anchor, the Hospice, snares, graves, spoken words.</summary>
public sealed partial class WGCodaSiteSystem
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private Content.Shared.Stacks.SharedStackSystem _stacks = default!;
    [Dependency] private Robust.Shared.Containers.SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private Content.Server.Chat.Managers.IChatManager _chatManager = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const string LampProto = "WGLighthouseLamp";
    private const string WaitingFigureProto = "WGWaitingFigure";
    private static readonly string[] Attendants = { "WGHospiceAttendantSister", "WGHospiceAttendantOrderly" };
    private const string ExoticMatter = "WGExoticMatter";

    private readonly Dictionary<(NetUserId User, int Index), bool> _tended = new();
    private readonly Dictionary<EntityUid, (Vector2 At, TimeSpan Since)> _standing = new();
    private readonly List<(NetUserId User, TimeSpan When, string Line)> _whispers = new();
    private readonly List<(EntityUid Grid, string Message, TimeSpan When)> _echoes = new();
    private TimeSpan _nextRefine;

    private void InitializeRefine()
    {
        SubscribeLocalEvent<WGLighthouseKeeperComponent, InteractHandEvent>(OnKeeperTouched);
        SubscribeLocalEvent<WGLastAnchorComponent, InteractUsingEvent>(OnAnchorFed, before: BeforeTools);
        SubscribeLocalEvent<WGGraveRockComponent, InteractHandEvent>(OnGraveTended);
        SubscribeLocalEvent<WGHospiceMarkComponent, ExaminedEvent>(OnMarkExamined);
    }

    private void ResetRefine()
    {
        _tended.Clear();
        _standing.Clear();
        _whispers.Clear();
        _echoes.Clear();
    }

    private void UpdateRefine(TimeSpan now)
    {
        BlinkLighthouses(now);
        if (now < _nextRefine)
            return;

        _nextRefine = now + TimeSpan.FromSeconds(1);
        SnareStillOnes(now);
        DeliverWhispers(now);
        EchoBack(now);
    }

    // The Lighthouse.

    /// <summary>Lights the lamp on first sight and blinks its radar mark, one second on, one off.</summary>
    private void BlinkLighthouses(TimeSpan now)
    {
        var houses = EntityQueryEnumerator<WGLighthouseComponent, MapGridComponent>();
        while (houses.MoveNext(out var grid, out var house, out var gridComp))
        {
            if (house.Lamp == null || TerminatingOrDeleted(house.Lamp.Value))
                house.Lamp = SpawnAttachedTo(LampProto, LampSpot(grid, gridComp));

            if (now < house.NextBlink || !TryComp<RadarBlipComponent>(house.Lamp, out var blip))
                continue;

            house.NextBlink = now + TimeSpan.FromSeconds(1);
            blip.Enabled = !blip.Enabled;
        }
    }

    /// <summary>Where the lamp burns: over a brazier if the map has one, or over the middle of the Lighthouse.</summary>
    private EntityCoordinates LampSpot(EntityUid grid, MapGridComponent gridComp)
    {
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (MetaData(child).EntityPrototype?.ID == "WGCodaBrazier")
                return Transform(child).Coordinates;
        }

        return new EntityCoordinates(grid, gridComp.LocalAABB.Center);
    }

    /// <summary>
    /// Every entity on a grid, however deep in containers: a walk down its own transform tree, so the cost is the
    /// grid's, never the whole server's.
    /// </summary>
    private List<EntityUid> GridEntities(EntityUid grid)
    {
        var found = new List<EntityUid>();
        var stack = new Stack<EntityUid>();
        stack.Push(grid);
        while (stack.TryPop(out var parent))
        {
            var children = Transform(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                // A grid docked or parented onto this one is its own place.
                if (HasComp<MapGridComponent>(child))
                    continue;

                found.Add(child);
                stack.Push(child);
            }
        }

        return found;
    }

    /// <summary>The keeper gives each visitor, once a round, a flare and a cup of something warm that calms the head.</summary>
    private void OnKeeperTouched(Entity<WGLighthouseKeeperComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(args.User, out var actor) || !IsVisitor(args.User))
            return;

        args.Handled = true;
        if (!ent.Comp.Given.Add(actor.PlayerSession.UserId))
        {
            _chat.TrySendInGameICMessage(ent, Loc.GetString("wg-codasite-keeper-given"), InGameICChatType.Speak, false);
            return;
        }

        // On the deck where they are, never inside the seat they are strapped to.
        var flare = SpawnAttachedTo(ent.Comp.Gift, _transform.GetMoverCoordinates(args.User));
        _hands.TryPickupAnyHand(args.User, flare);
        _driftMind.Calm(args.User, ent.Comp.Calm);
        _chat.TrySendInGameICMessage(ent, Loc.GetString("wg-codasite-keeper-gives"), InGameICChatType.Speak, false);
        _popup.PopupEntity(Loc.GetString("wg-codasite-keeper-calm"), args.User, args.User, PopupType.Medium);
    }

    // The Last Anchor.

    /// <summary>A power cell or exotic matter fed to the core holds it longer, or brings it back while it fails.</summary>
    private void OnAnchorFed(Entity<WGLastAnchorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // Any stack of it, whatever it was spawned as: a mined crystal is not the full stack's prototype.
        var exotic = TryComp<Content.Shared.Stacks.StackComponent>(args.Used, out var matter) && matter.StackTypeId == ExoticMatter;
        var cell = HasComp<Content.Shared.PowerCell.PowerCellComponent>(args.Used)
            && TryComp<BatteryComponent>(args.Used, out var battery) && battery.CurrentCharge > 0f;
        if (!exotic && !cell)
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        var gain = TimeSpan.FromSeconds(ent.Comp.FeedSeconds * (exotic ? 3 : 1));
        if (ent.Comp.Holding)
        {
            var until = ent.Comp.NextSwitch + gain;
            var cap = now + ent.Comp.MaxAhead;
            ent.Comp.NextSwitch = until > cap ? cap : until;
        }
        else
        {
            // It catches at once and holds for everything it was fed while failing.
            ent.Comp.NextSwitch = now;
            var fed = (ent.Comp.FedHold ?? TimeSpan.Zero) + gain;
            ent.Comp.FedHold = fed > ent.Comp.MaxAhead ? ent.Comp.MaxAhead : fed;
        }

        // A stack gives up one piece; a cell is used up whole.
        if (!TryComp<Content.Shared.Stacks.StackComponent>(args.Used, out var stack) || !_stacks.Use(args.Used, 1, stack))
            QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("wg-codasite-anchor-fed"), ent, args.User, PopupType.Medium);
        AnchorFedBy(ent, args.User);
    }

    // The Hospice.

    /// <summary>Called once a cot has healed someone: an attendant speaks, the patient is marked, and whispers follow.</summary>
    private void MarkHealed(EntityUid patient, EntityUid cot)
    {
        var coords = _transform.GetMapCoordinates(cot);
        var attendants = EntityQueryEnumerator<WGHospiceAttendantComponent, TransformComponent>();
        EntityUid? nearest = null;
        var best = float.MaxValue;
        while (attendants.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != coords.MapId)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - coords.Position).Length();
            if (distance < best)
            {
                best = distance;
                nearest = uid;
            }
        }

        if (nearest is { } attendant && best < 20f)
        {
            _rotate.TryFaceCoordinates(attendant, _transform.GetWorldPosition(patient));
            _chat.TrySendInGameICMessage(attendant, Loc.GetString($"wg-codasite-hospice-attendant-{_random.Next(1, 5)}"),
                InGameICChatType.Speak, false);
        }

        EnsureComp<WGHospiceMarkComponent>(patient);
        if (!TryComp<ActorComponent>(patient, out var actor))
            return;

        var now = _timing.CurTime;
        foreach (var minutes in new[] { 2, 5, 9 })
        {
            _whispers.Add((actor.PlayerSession.UserId, now + TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(_random.Next(0, 40)),
                Loc.GetString($"wg-codasite-hospice-whisper-{_random.Next(1, 6)}")));
        }
    }

    private void DeliverWhispers(TimeSpan now)
    {
        for (var i = _whispers.Count - 1; i >= 0; i--)
        {
            var (user, when, line) = _whispers[i];
            if (now < when)
                continue;

            _whispers.RemoveAt(i);
            if (_players.TryGetSessionById(user, out var session) && session.AttachedEntity is { } mob)
                _popup.PopupEntity(line, mob, session, PopupType.Small);
        }
    }

    private void OnMarkExamined(Entity<WGHospiceMarkComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-codasite-hospice-marked"));
    }

    /// <summary>How long after it is set up the Hospice keeps looking for the hospital map's gang.</summary>
    private static readonly TimeSpan HospiceSweepFor = TimeSpan.FromMinutes(3);

    private readonly Dictionary<EntityUid, TimeSpan> _hospiceSweeps = new();

    private static bool IsHospiceGang(string? id)
    {
        return id != null && (id.StartsWith("MobPunk", StringComparison.Ordinal)
                              || id.StartsWith("SpawnMobPunk", StringComparison.Ordinal));
    }

    /// <summary>Takes out any of the hospital map's gang, and the spawners that leave them, that turned up since.</summary>
    private void SweepHospiceGang(TimeSpan now)
    {
        foreach (var (grid, until) in _hospiceSweeps.ToList())
        {
            if (now >= until || TerminatingOrDeleted(grid))
            {
                _hospiceSweeps.Remove(grid);
                continue;
            }

            foreach (var uid in GridEntities(grid))
            {
                if (IsHospiceGang(MetaData(uid).EntityPrototype?.ID) && !HasComp<ActorComponent>(uid))
                    QueueDel(uid);
            }
        }
    }

    /// <summary>
    /// Makes a planetside hospital into the Hospice: sealed against space round its whole edge with a docking airlock on
    /// each side, its beds made into cots with attendants among them, and its cabinets of charts kept. It is
    /// self-powered and its air never drains.
    /// </summary>
    public void PrepareHospice(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        EnsureComp<WGSelfPoweredGridComponent>(grid);
        var air = EnsureComp<WGFixedAtmosphereComponent>(grid);
        air.Pressure = 101.3f;
        air.Temperature = 293f;
        air.OxygenPressure = 21.27f;
        EnsureComp<WGHullRegenComponent>(grid);
        EnsureComp<WGCodaHazardImmuneComponent>(grid);
        EnsureComp<Content.Server.Atmos.Components.GridAtmosphereComponent>(grid);

        // Seal: every empty tile touching the grid gets plating and a reinforced wall.
        var plating = _tiles["Plating"].TileId;
        var tiles = _map.GetAllTiles(grid, gridComp).Select(t => t.GridIndices).ToHashSet();
        var edge = new HashSet<Vector2i>();
        foreach (var tile in tiles)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    var next = tile + new Vector2i(dx, dy);
                    if (!tiles.Contains(next))
                        edge.Add(next);
                }
            }
        }

        var docks = HospiceDocks(grid, gridComp, tiles, edge);
        foreach (var tile in edge)
        {
            _map.SetTile(grid, gridComp, tile, new Tile(plating));
            var at = _map.GridTileToLocal(grid, gridComp, tile);
            if (docks.TryGetValue(tile, out var rotation))
            {
                var dock = SpawnAttachedTo("AirlockGlassShuttle", at);
                Transform(dock).LocalRotation = rotation;
            }
            else
            {
                SpawnAttachedTo("WallReinforced", at);
            }
        }

        // Beds become cots, and the filing cabinets hold the charts. The map's spawners have already rolled by the time
        // it is here, so the punk gang they left (and its leader's ghost role) is taken out: the Remade would fight
        // them and set the place alight.
        var cots = new List<EntityCoordinates>();
        var swap = new List<(EntityUid Uid, EntityCoordinates At, Angle Rotation)>();
        var gang = new List<EntityUid>();
        foreach (var uid in GridEntities(grid))
        {
            var meta = MetaData(uid);
            var xform = Transform(uid);

            var id = meta.EntityPrototype?.ID;
            if (id is "MedicalBed" or "ParaBedPsych" or "N14JunkBed1")
                swap.Add((uid, xform.Coordinates, xform.LocalRotation));
            else if (id is "CMFilingcabinetDouble" or "CMFilingcabinetChestdrawerDouble")
                EnsureComp<WGHospiceLedgerComponent>(uid);
            else if (IsHospiceGang(id))
                gang.Add(uid);
        }

        foreach (var uid in gang)
            QueueDel(uid);

        foreach (var (uid, at, rotation) in swap)
        {
            QueueDel(uid);
            var cot = SpawnAttachedTo("WGHospiceCot", at);
            Transform(cot).LocalRotation = rotation;
            cots.Add(at);
        }

        // An attendant by each of two cots, on clear floor beside it, never in the wall the cot stands against.
        _random.Shuffle(cots);
        for (var i = 0; i < cots.Count && i < Attendants.Length; i++)
            SpawnAttachedTo(Attendants[i], SafeSpot(cots[i].Offset(new Vector2(1f, 0f))));

        // Placed before its map has started, the spawners roll afterwards: look again for a while.
        _hospiceSweeps[grid] = _timing.CurTime + HospiceSweepFor;
        Log.Info($"The Hospice: sealed {edge.Count} edge tiles with {docks.Count} docks, made {cots.Count} cots, cleared {gang.Count} of the punk gang.");
    }

    /// <summary>
    /// Picks one docking airlock per side of the Hospice's seal: a straight stretch of wall with open space outside and
    /// clear floor inside, on the side's outer face and nearest its middle. Returns each dock's tile and rotation.
    /// </summary>
    private Dictionary<Vector2i, Angle> HospiceDocks(EntityUid grid, MapGridComponent gridComp,
        HashSet<Vector2i> tiles, HashSet<Vector2i> edge)
    {
        // Outward direction and the rotation that faces a docking airlock that way.
        var sides = new (Vector2i Out, Angle Rotation)[]
        {
            (new Vector2i(0, -1), Angle.Zero),
            (new Vector2i(1, 0), new Angle(Math.PI / 2)),
            (new Vector2i(0, 1), new Angle(Math.PI)),
            (new Vector2i(-1, 0), new Angle(3 * Math.PI / 2)),
        };

        var docks = new Dictionary<Vector2i, Angle>();
        foreach (var (outward, rotation) in sides)
        {
            var across = new Vector2i(outward.Y, outward.X);
            var candidates = new List<Vector2i>();
            foreach (var tile in edge)
            {
                var inside = tile - outward;
                var outside = tile + outward;
                if (!tiles.Contains(inside) || tiles.Contains(outside) || edge.Contains(outside)
                    || !tiles.Contains(inside + across) || !tiles.Contains(inside - across)
                    || !edge.Contains(tile + across) || !edge.Contains(tile - across)
                    || _turf.IsTileBlocked(grid, inside, CollisionGroup.Impassable, gridComp))
                    continue;

                candidates.Add(tile);
            }

            if (candidates.Count == 0)
                continue;

            var face = candidates.Max(t => Dot(t, outward));
            var onFace = candidates.Where(t => Dot(t, outward) >= face - 2).ToList();
            var middle = onFace.Average(t => Dot(t, across));
            docks[onFace.MinBy(t => Math.Abs(Dot(t, across) - middle))] = rotation;
        }

        return docks;

        static int Dot(Vector2i a, Vector2i b) => a.X * b.X + a.Y * b.Y;
    }

    // The Orchard.

    /// <summary>Anyone who stands still among the vines for a few seconds is wound in and slowed until they move off.</summary>
    private void SnareStillOnes(TimeSpan now)
    {
        var vines = new Dictionary<EntityUid, List<Vector2>>();
        var query = EntityQueryEnumerator<WGOrchardVineComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is not { } grid)
                continue;

            if (!vines.TryGetValue(grid, out var list))
                vines[grid] = list = new List<Vector2>();
            list.Add(_transform.GetWorldPosition(xform));
        }

        foreach (var (session, mob) in Players())
        {
            if (Transform(mob).GridUid is not { } grid || !vines.TryGetValue(grid, out var near))
            {
                _standing.Remove(mob);
                continue;
            }

            var at = _transform.GetWorldPosition(mob);
            if (!_standing.TryGetValue(mob, out var still) || (still.At - at).Length() > 0.4f)
            {
                _standing[mob] = (at, now);
                continue;
            }

            if (now - still.Since < TimeSpan.FromSeconds(4) || !near.Any(v => (v - at).Length() < 1.6f))
                continue;

            if (_stun.TrySlowdown(mob, TimeSpan.FromSeconds(3), true, 0.15f, 0.15f) && now - still.Since < TimeSpan.FromSeconds(5))
                _popup.PopupEntity(Loc.GetString("wg-codasite-orchard-snared"), mob, session, PopupType.MediumCaution);
        }
    }

    // The Graveyard Field.

    /// <summary>Tending a named grave gives a little calm, once per grave for each player.</summary>
    private void OnGraveTended(Entity<WGGraveRockComponent> ent, ref InteractHandEvent args)
    {
        var dead = DeadThisRound();
        if (args.Handled || ent.Comp.Index >= dead.Count || !TryComp<ActorComponent>(args.User, out var actor)
            || !IsVisitor(args.User))
            return;

        args.Handled = true;
        var name = dead[ent.Comp.Index];
        if (!_tended.TryAdd((actor.PlayerSession.UserId, ent.Comp.Index), true))
        {
            _popup.PopupEntity(Loc.GetString("wg-codasite-grave-tended-already", ("name", name)), args.User, args.User);
            return;
        }

        _driftMind.Calm(args.User, ent.Comp.Calm);
        _popup.PopupEntity(Loc.GetString("wg-codasite-grave-tended", ("name", name)), args.User, args.User, PopupType.Medium);
    }

    // The Waiting Room.

    /// <summary>A figure stands a few steps behind whoever was called, and is gone when they turn round to look.</summary>
    private void SendFigure(EntityUid mob, ICommonSession session)
    {
        // On clear floor where there is any: never inside a wall, and not out past the hull of the ship they are on.
        var at = SafeSpot(Transform(mob).Coordinates.Offset(_random.NextAngle().ToVec() * _random.NextFloat(2f, 3.5f)));
        var figure = SpawnAttachedTo(WaitingFigureProto, at);
        _rotate.TryFaceCoordinates(figure, _transform.GetWorldPosition(mob));
        _popup.PopupEntity(Loc.GetString("wg-codasite-waiting-behind"), mob, session, PopupType.MediumCaution);
    }

    // The Broadcast Tower and the Echo: spoken words.

    /// <summary>Words said aloud at the tower's mast go into the replays; words said aboard the Echo come back later.</summary>
    private void HeardAloud(EntitySpokeEvent args)
    {
        if (!TryComp<ActorComponent>(args.Source, out var actor) || !IsVisitor(args.Source))
            return;

        Answer(args.Source, args.Message);
        var xform = Transform(args.Source);
        var here = _transform.GetWorldPosition(xform);
        var towers = EntityQueryEnumerator<WGBroadcastTowerComponent, TransformComponent>();
        while (towers.MoveNext(out var tower, out _, out var towerXform))
        {
            if (towerXform.MapID != xform.MapID || (_transform.GetWorldPosition(towerXform) - here).Length() > 3f)
                continue;

            // Escaped, as what comes over the radio already is: the replay is put straight into chat markup.
            RecordHeard(new WGHeardMessage(Name(args.Source), Robust.Shared.Utility.FormattedMessage.EscapeText(args.Message),
                _timing.CurTime, actor.PlayerSession.UserId, args.Language.ID,
                Robust.Shared.Utility.FormattedMessage.EscapeText(_language.ObfuscateSpeech(args.Message, args.Language))));
            _popup.PopupEntity(Loc.GetString("wg-codasite-tower-took"), args.Source, actor.PlayerSession, PopupType.Small);
            break;
        }

        if (xform.GridUid is { } grid && HasComp<WGEchoStationComponent>(grid))
        {
            _echoes.Add((grid, args.Message, _timing.CurTime + TimeSpan.FromSeconds(_random.Next(120, 260))));
            if (_echoes.Count > 60)
                _echoes.RemoveAt(0);
        }
    }

    /// <summary>A figure on the Echo says a player's words back, changed a little.</summary>
    private void EchoBack(TimeSpan now)
    {
        for (var i = _echoes.Count - 1; i >= 0; i--)
        {
            var (grid, message, when) = _echoes[i];
            if (now < when)
                continue;

            _echoes.RemoveAt(i);
            var figures = EntityQueryEnumerator<WGEchoFigureComponent, TransformComponent>();
            var pool = new List<EntityUid>();
            while (figures.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    pool.Add(uid);
            }

            if (pool.Count > 0)
                _chat.TrySendInGameICMessage(_random.Pick(pool), Warp(message), InGameICChatType.Speak, false);
        }
    }

    /// <summary>The same words, not quite: one changed, two swapped, or the last one lost.</summary>
    private string Warp(string message)
    {
        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0)
            return message;

        switch (_random.Next(3))
        {
            case 0:
                if (KeyList("wg-codasite-echo-warp-words") is { Count: > 0 } stray)
                    words[_random.Next(words.Count)] = _random.Pick(stray);
                break;
            case 1 when words.Count > 2:
                var a = _random.Next(words.Count);
                var b = _random.Next(words.Count);
                (words[a], words[b]) = (words[b], words[a]);
                break;
            default:
                if (words.Count > 1)
                    words.RemoveAt(words.Count - 1);
                break;
        }

        return string.Join(' ', words);
    }
}
