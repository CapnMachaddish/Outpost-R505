using System.Linq;
using System.Numerics;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.SSDIndicator;
using Content.Shared._WG.Traders;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Billiards;

/// <summary>
/// Opens billiards tables, seats players and takes their shots. The server works each shot out to its end; clients
/// replay it with the same <see cref="BilliardsSimulation"/>.
/// </summary>
public abstract partial class SharedBilliardsTableSystem : EntitySystem
{
    [Dependency] protected IGameTiming Timing = default!;
    [Dependency] protected SharedUserInterfaceSystem UserInterface = default!;
    [Dependency] protected SharedPopupSystem Popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;

    public const float MinShotPower = 0.03f;

    private const float MinAimLength = 0.001f;
    private const int MaxPieces = 12;

    /// <summary>Aiming only refreshes the idle timer this often, so it doesn't dirty the table every tick.</summary>
    private static readonly TimeSpan ActivityResolution = TimeSpan.FromSeconds(1);

    /// <summary>The tiles a piece joins on, its own included, for pieces stacked on one tile.</summary>
    private static readonly Vector2i[] Neighbours = { new(0, 0), new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>Scratch list for main-thread piece lookups. The range check runs in parallel and uses its own.</summary>
    private readonly List<(EntityUid Uid, Vector2i Tile)> _pieces = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGBilliardsTableComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBilliardsTableComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGBilliardsTableComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGBilliardsTableComponent, BoundUserInterfaceCheckRangeEvent>(OnRangeCheck);
        SubscribeLocalEvent<WGBilliardsTableComponent, InteractionRangeBonusEvent>(OnRangeBonus);
        SubscribeLocalEvent<WGBilliardsTableComponent, ExaminedEvent>(OnExamined);

        Subs.BuiEvents<WGBilliardsTableComponent>(WGBilliardsUiKey.Key, subs =>
        {
            subs.Event<BoundUIClosedEvent>(OnUiClosed);
            subs.Event<BilliardsAimMessage>(OnAim);
            subs.Event<BilliardsShootMessage>(OnShoot);
            subs.Event<BilliardsPlaceCueMessage>(OnPlaceCue);
            subs.Event<BilliardsNewGameMessage>(OnNewGame);
            subs.Event<BilliardsJoinMessage>(OnJoin);
            subs.Event<BilliardsLeaveMessage>(OnLeave);
            subs.Event<BilliardsSkipMessage>(OnSkip);
        });
    }

    public static int ObjectBallsLeft(WGBilliardsTableComponent table)
    {
        return table.Balls.Skip(1).Count(ball => !ball.Pocketed);
    }

    /// <summary>How many players a mode seats; 0 means anyone can shoot.</summary>
    public static int PlayerLimit(BilliardsMode mode)
    {
        return mode switch
        {
            BilliardsMode.Casual or BilliardsMode.Killer => 8,
            BilliardsMode.SolidsStripes => 2,
            BilliardsMode.FewestShots => 1,
            _ => 0,
        };
    }

    public static string ModeName(BilliardsMode mode)
    {
        return mode switch
        {
            BilliardsMode.Casual => "wg-billiards-mode-casual",
            BilliardsMode.SolidsStripes => "wg-billiards-mode-solids-stripes",
            BilliardsMode.Killer => "wg-billiards-mode-killer",
            BilliardsMode.FewestShots => "wg-billiards-mode-fewest-shots",
            _ => "wg-billiards-mode-freeplay",
        };
    }

    /// <summary>The piece that holds the game: the lowest, then leftmost, of the table's pieces.</summary>
    public EntityUid GetRoot(Entity<WGBilliardsTableComponent> ent)
    {
        if (!ent.Comp.MultiTile)
            return ent;

        CollectPieces(ent, _pieces);
        return RootOf(_pieces);
    }

    /// <summary>Like <see cref="GetRoot"/>, but fails for a cluster over the piece limit, which holds no game.</summary>
    public bool TryGetRoot(Entity<WGBilliardsTableComponent> ent, out EntityUid root)
    {
        root = ent;
        if (!ent.Comp.MultiTile)
            return true;

        if (!CollectPieces(ent, _pieces))
            return false;

        root = RootOf(_pieces);
        return true;
    }

    /// <summary>
    /// The tiles a multi-piece table covers, in tiles from this piece's centre. Fails unless this piece holds the game.
    /// </summary>
    public bool TryGetFootprint(Entity<WGBilliardsTableComponent> ent, out Box2 bounds)
    {
        bounds = default;
        if (!ent.Comp.MultiTile || !CollectPieces(ent, _pieces) || RootOf(_pieces) != ent.Owner)
            return false;

        var own = _pieces[0].Tile;
        var min = own;
        var max = own;
        foreach (var piece in _pieces)
        {
            min = Vector2i.ComponentMin(min, piece.Tile);
            max = Vector2i.ComponentMax(max, piece.Tile);
        }

        bounds = new Box2((Vector2) (min - own) - new Vector2(0.5f), (Vector2) (max - own) + new Vector2(0.5f));
        return true;
    }

    private static EntityUid RootOf(List<(EntityUid Uid, Vector2i Tile)> pieces)
    {
        var root = pieces[0];
        foreach (var piece in pieces)
        {
            // Pieces stacked on one tile break the tie by entity, so every piece finds the same root.
            if (piece.Tile.Y < root.Tile.Y
                || piece.Tile.Y == root.Tile.Y && piece.Tile.X < root.Tile.X
                || piece.Tile == root.Tile && piece.Uid.CompareTo(root.Uid) < 0)
            {
                root = piece;
            }
        }

        return root.Uid;
    }

    public string FinishMessage(WGBilliardsTableComponent table)
    {
        if (table.Champion is not { } winner)
        {
            return Loc.GetString(table.Mode switch
            {
                BilliardsMode.Casual => "wg-billiards-finish-tie",
                BilliardsMode.FewestShots => "wg-billiards-finish-scratched",
                _ => "wg-billiards-finish-game-over",
            });
        }

        return table.Mode switch
        {
            BilliardsMode.Casual =>
                Loc.GetString("wg-billiards-finish-casual", ("player", winner.Name), ("score", winner.Score)),
            BilliardsMode.SolidsStripes => Loc.GetString("wg-billiards-finish-rack", ("player", winner.Name)),
            BilliardsMode.Killer => Loc.GetString("wg-billiards-finish-killer", ("player", winner.Name)),
            _ => Loc.GetString("wg-billiards-finish-cleared", ("shots", winner.Score)),
        };
    }

    public bool HoldsCue(EntityUid user)
    {
        return _hands.EnumerateHeld(user).Any(HasComp<WGBilliardsCueComponent>);
    }

    public bool CanShoot(Entity<WGBilliardsTableComponent> ent, EntityUid user)
    {
        var table = ent.Comp;
        if (table.ShotEnd != null || table.Balls.Count != BilliardsSimulation.BallCount || !HoldsCue(user))
            return false;

        if (table.Mode == BilliardsMode.Freeplay)
            return true;

        var index = PlayerIndex(table, user);
        return table.Mode != BilliardsMode.Unselected
               && !table.Finished && index >= 0 && index == table.Turn
               && (table.Mode != BilliardsMode.Killer || table.Players[index].Score > 0);
    }

    public bool IsAiming(Entity<WGBilliardsTableComponent> ent)
    {
        return ent.Comp.Aimer is { } aimer && CanShoot(ent, aimer);
    }

    /// <summary>
    /// A new game can't be forced on a game in progress: only on an empty, finished or idle table, in free play, or by
    /// the only seated player.
    /// </summary>
    public bool CanStartGame(Entity<WGBilliardsTableComponent> ent, EntityUid user)
    {
        var table = ent.Comp;
        if (table.ShotEnd != null || !HoldsCue(user))
            return false;

        return table.Players.Count == 0
               || table.Finished
               || IsIdle(table)
               || table.Mode is BilliardsMode.Unselected or BilliardsMode.Freeplay
               || table.Players.Count == 1 && IsPlaying(table, user);
    }

    public bool IsIdle(WGBilliardsTableComponent table)
    {
        return Timing.CurTime - table.LastActivity >= table.IdleReset;
    }

    public bool CanJoin(Entity<WGBilliardsTableComponent> ent, EntityUid user)
    {
        var table = ent.Comp;
        return table.Players.Count < PlayerLimit(table.Mode) && HoldsCue(user) && !IsPlaying(table, user);
    }

    public bool CanLeave(Entity<WGBilliardsTableComponent> ent, EntityUid user)
    {
        return ent.Comp.ShotEnd == null && IsPlaying(ent.Comp, user);
    }

    /// <summary>A seated player may pass the turn of one who has walked off, gone down or gone SSD.</summary>
    public bool CanSkip(Entity<WGBilliardsTableComponent> ent, EntityUid user)
    {
        var table = ent.Comp;
        var index = PlayerIndex(table, user);
        if (table.ShotEnd != null || index < 0 || index == table.Turn || table.Turn >= table.Players.Count)
            return false;

        if (!TryGetEntity(table.Players[table.Turn].Entity, out var current))
            return true;

        return !NearTable(ent, current.Value, table.AbsentRange)
               || _mobState.IsIncapacitated(current.Value)
               || (TryComp<SSDIndicatorComponent>(current.Value, out var ssd) && ssd.IsSSD);
    }

    protected static void AdvanceTurn(WGBilliardsTableComponent table)
    {
        for (var step = 0; step < table.Players.Count; step++)
        {
            table.Turn = (table.Turn + 1) % table.Players.Count;
            if (table.Mode != BilliardsMode.Killer || table.Players[table.Turn].Score > 0)
                return;
        }
    }

    protected const int Solids = 0b0000_0000_1111_1110;
    protected const int Stripes = 0b1111_1110_0000_0000;

    protected static int PocketedMask(WGBilliardsTableComponent table)
    {
        var mask = 0;
        for (var ball = BilliardsSimulation.CueBall + 1; ball < table.Balls.Count; ball++)
        {
            if (table.Balls[ball].Pocketed)
                mask |= 1 << ball;
        }

        return mask;
    }

    protected static int GroupMask(WGBilliardsTableComponent table, int player)
    {
        if (table.SolidsPlayer < 0)
            return 0;

        return player == table.SolidsPlayer ? Solids : Stripes;
    }

    /// <summary>Sets each Solids &amp; Stripes score to how many of that player's group are down.</summary>
    protected static void CountGroups(WGBilliardsTableComponent table)
    {
        var pocketed = PocketedMask(table);
        for (var index = 0; index < table.Players.Count; index++)
        {
            var down = 0;
            for (var bits = GroupMask(table, index) & pocketed; bits != 0; bits &= bits - 1)
            {
                down++;
            }

            table.Players[index] = table.Players[index] with { Score = down };
        }
    }

    /// <summary>In Killer, moves the turn off a player with no lives left. With nobody alive seated, the rack waits.</summary>
    private static void TurnToLiving(WGBilliardsTableComponent table)
    {
        if (table.Mode != BilliardsMode.Killer || table.Finished || table.Players.Count == 0)
            return;

        if (table.Turn < table.Players.Count && table.Players[table.Turn].Score > 0)
            return;

        AdvanceTurn(table);
    }

    protected void Finish(Entity<WGBilliardsTableComponent> ent, int winner, EntityUid? user = null)
    {
        ent.Comp.Finished = true;
        ent.Comp.Winner = winner;
        ent.Comp.Champion = winner >= 0 && winner < ent.Comp.Players.Count ? ent.Comp.Players[winner] : null;
        Popup.PopupPredicted(FinishMessage(ent.Comp), ent, user);
    }

    protected bool TryFinishKiller(Entity<WGBilliardsTableComponent> ent, EntityUid? user = null)
    {
        var players = ent.Comp.Players;
        var alive = players.Count(player => player.Score > 0);
        if (alive > 1 || (alive == 1 && players.Count == 1))
            return false;

        // With nobody alive seated but a living player away, the rack waits for them rather than ending.
        if (alive == 0 && ent.Comp.LeftScores.Values.Any(lives => lives > 0))
            return false;

        Finish(ent, players.FindIndex(player => player.Score > 0), user);
        return true;
    }

    protected virtual void UpdateUi(Entity<WGBilliardsTableComponent> ent)
    {
    }

    /// <summary>How long the shot just set up on the table rolls.</summary>
    protected virtual float ShotSeconds(Entity<WGBilliardsTableComponent> ent)
    {
        return BilliardsSimulation.MaxSeconds;
    }

    private static bool TryReadAim(Vector2 direction, float power, out Vector2 aim, out float strength)
    {
        var length = direction.Length();
        aim = direction / length;
        strength = Math.Clamp(power, 0f, 1f);
        return float.IsFinite(length) && length >= MinAimLength && float.IsFinite(strength);
    }

    private static int StartingScore(WGBilliardsTableComponent table, BilliardsMode mode)
    {
        return mode == BilliardsMode.Killer ? table.KillerLives : 0;
    }

    private int PlayerIndex(WGBilliardsTableComponent table, EntityUid user)
    {
        var netUser = GetNetEntity(user);
        return table.Players.FindIndex(player => player.Entity == netUser);
    }

    private bool IsPlaying(WGBilliardsTableComponent table, EntityUid user)
    {
        return PlayerIndex(table, user) >= 0;
    }

    /// <summary>Whether this piece is the one holding the table's game. Messages to other pieces are ignored.</summary>
    private bool IsRoot(Entity<WGBilliardsTableComponent> ent)
    {
        // A cluster pushed past the limit mid-game holds no game, so its pieces' open windows can't keep playing.
        return TryGetRoot(ent, out var root) && root == ent.Owner;
    }

    /// <summary>
    /// Whether the target stands within range of any piece of the table. Never, from a piece that no longer holds
    /// the game (the table grew or joined another) or from an oversized cluster, so their windows close.
    /// </summary>
    private bool NearTable(Entity<WGBilliardsTableComponent> ent, EntityUid target, float range)
    {
        if (!ent.Comp.MultiTile)
            return _transform.InRange(ent.Owner, target, range);

        var pieces = new List<(EntityUid Uid, Vector2i Tile)>();
        if (!CollectPieces(ent, pieces) || RootOf(pieces) != ent.Owner)
            return false;

        var at = _transform.GetMapCoordinates(target);
        foreach (var piece in pieces)
        {
            if (_transform.GetMapCoordinates(piece.Uid).InRange(at, range))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Fills the list with this piece and every table piece joined to it. Returns false for a cluster over
    /// <see cref="MaxPieces"/>, which is not a table and leaves only this piece in the list.
    /// </summary>
    private bool CollectPieces(Entity<WGBilliardsTableComponent> ent, List<(EntityUid Uid, Vector2i Tile)> pieces)
    {
        pieces.Clear();
        var xform = Transform(ent);
        if (!ent.Comp.MultiTile || !xform.Anchored || !TryComp(xform.GridUid, out MapGridComponent? grid))
        {
            pieces.Add((ent, Vector2i.Zero));
            return true;
        }

        var gridUid = xform.GridUid.Value;
        pieces.Add((ent, _map.TileIndicesFor(gridUid, grid, xform.Coordinates)));
        for (var i = 0; i < pieces.Count && pieces.Count <= MaxPieces; i++)
        {
            foreach (var offset in Neighbours)
            {
                var tile = pieces[i].Tile + offset;
                foreach (var other in _map.GetAnchoredEntities(gridUid, grid, tile))
                {
                    if (!TryComp(other, out WGBilliardsTableComponent? table) || !table.MultiTile || Known(pieces, other))
                        continue;

                    pieces.Add((other, tile));
                }
            }
        }

        if (pieces.Count <= MaxPieces)
            return true;

        pieces.RemoveRange(1, pieces.Count - 1);
        return false;
    }

    private static bool Known(List<(EntityUid Uid, Vector2i Tile)> pieces, EntityUid uid)
    {
        foreach (var piece in pieces)
        {
            if (piece.Uid == uid)
                return true;
        }

        return false;
    }

    private void Open(Entity<WGBilliardsTableComponent> ent, EntityUid user)
    {
        if (ent.Comp.MultiTile && !CollectPieces(ent, _pieces))
        {
            Popup.PopupClient(Loc.GetString("wg-billiards-popup-too-big"), ent, user);
            return;
        }

        var root = GetRoot(ent);
        if (TryComp(root, out WGBilliardsTableComponent? table) && table.Balls.Count != BilliardsSimulation.BallCount)
        {
            table.Balls = BilliardsSimulation.Rack();
            Dirty(root, table);
        }

        // Predicted opens are raised from the client only; the server opens it directly.
        UserInterface.TryOpenUi(root, WGBilliardsUiKey.Key, user, predicted: _net.IsClient);
    }

    /// <summary>Racks a one-piece table. Pieces of a larger table rack when the game's piece is first opened.</summary>
    private void OnMapInit(Entity<WGBilliardsTableComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.MultiTile || ent.Comp.Balls.Count == BilliardsSimulation.BallCount)
            return;

        ent.Comp.Balls = BilliardsSimulation.Rack();
        Dirty(ent);
    }

    private void OnActivate(Entity<WGBilliardsTableComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        Open(ent, args.User);
        args.Handled = true;
    }

    private void OnInteractUsing(Entity<WGBilliardsTableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<WGBilliardsCueComponent>(args.Used))
            return;

        Open(ent, args.User);
        args.Handled = true;
    }

    /// <summary>
    /// On a multi-piece table the window closes away from every piece. Near one, the interaction system's own check
    /// still runs, with <see cref="OnRangeBonus"/> stretching its reach to the root. Runs on worker threads.
    /// </summary>
    private void OnRangeCheck(Entity<WGBilliardsTableComponent> ent, ref BoundUserInterfaceCheckRangeEvent args)
    {
        if (!ent.Comp.MultiTile || args.Result == BoundUserInterfaceRangeResult.Fail)
            return;

        if (!NearTable(ent, args.Actor, ent.Comp.Range))
            args.Result = BoundUserInterfaceRangeResult.Fail;
    }

    /// <summary>
    /// Lets a player beside any piece reach the root, however far that piece is from it, since it is all one table. The
    /// window opens and stays open through this. Obstruction and container checks still apply.
    /// </summary>
    private void OnRangeBonus(Entity<WGBilliardsTableComponent> ent, ref InteractionRangeBonusEvent args)
    {
        if (!ent.Comp.MultiTile || !NearTable(ent, args.User, ent.Comp.Range))
            return;

        var reach = (_transform.GetMapCoordinates(args.User).Position - _transform.GetMapCoordinates(ent).Position).Length();
        args.Bonus = MathF.Max(args.Bonus, reach);
    }

    /// <summary>Shows the game in progress, so onlookers needn't open the window.</summary>
    private void OnExamined(Entity<WGBilliardsTableComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange
            || !TryGetRoot(ent, out var root)
            || !TryComp(root, out WGBilliardsTableComponent? table)
            || table.Mode == BilliardsMode.Unselected)
        {
            return;
        }

        using (args.PushGroup(nameof(WGBilliardsTableComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-billiards-examine-mode", ("mode", Loc.GetString(ModeName(table.Mode)))));

            if (table.Finished)
                args.PushMarkup(FinishMessage(table));
            else if (table.Turn < table.Players.Count)
                args.PushMarkup(Loc.GetString("wg-billiards-examine-turn", ("player", table.Players[table.Turn].Name)));

            var key = table.Mode == BilliardsMode.Killer ? "wg-billiards-examine-lives" : "wg-billiards-examine-score";
            foreach (var player in table.Players)
            {
                args.PushMarkup(Loc.GetString(key, ("player", player.Name), ("score", player.Score)));
            }
        }
    }

    private void OnUiClosed(Entity<WGBilliardsTableComponent> ent, ref BoundUIClosedEvent args)
    {
        if (ent.Comp.Aimer != args.Actor)
            return;

        ent.Comp.Aimer = null;
        DirtyField(ent.Owner, ent.Comp, nameof(WGBilliardsTableComponent.Aimer));
    }

    private void OnAim(Entity<WGBilliardsTableComponent> ent, ref BilliardsAimMessage args)
    {
        if (!IsRoot(ent)
            || !CanShoot(ent, args.Actor)
            || !TryReadAim(args.Direction, args.Power, out var direction, out var power))
        {
            return;
        }

        ent.Comp.Aimer = args.Actor;
        ent.Comp.AimDirection = direction;
        ent.Comp.AimPower = power;
        DirtyFields(ent.Owner,
            ent.Comp,
            null,
            nameof(WGBilliardsTableComponent.Aimer),
            nameof(WGBilliardsTableComponent.AimDirection),
            nameof(WGBilliardsTableComponent.AimPower));

        if (Timing.CurTime - ent.Comp.LastActivity < ActivityResolution)
            return;

        ent.Comp.LastActivity = Timing.CurTime;
        DirtyField(ent.Owner, ent.Comp, nameof(WGBilliardsTableComponent.LastActivity));
    }

    private void OnPlaceCue(Entity<WGBilliardsTableComponent> ent, ref BilliardsPlaceCueMessage args)
    {
        var table = ent.Comp;
        if (!table.BallInHand
            || !IsRoot(ent)
            || !CanShoot(ent, args.Actor)
            || !float.IsFinite(args.Position.X)
            || !float.IsFinite(args.Position.Y)
            || !BilliardsSimulation.CanPlace(table.Balls, args.Position))
        {
            return;
        }

        table.Balls[BilliardsSimulation.CueBall] = new BilliardsBall(args.Position, false);
        table.LastActivity = Timing.CurTime;
        DirtyFields(ent.Owner,
            table,
            null,
            nameof(WGBilliardsTableComponent.Balls),
            nameof(WGBilliardsTableComponent.LastActivity));
        UpdateUi(ent);
    }

    private void OnShoot(Entity<WGBilliardsTableComponent> ent, ref BilliardsShootMessage args)
    {
        if (!IsRoot(ent)
            || !CanShoot(ent, args.Actor)
            || !TryReadAim(args.Direction, args.Power, out var direction, out var power)
            || power < MinShotPower)
        {
            return;
        }

        var table = ent.Comp;
        table.ShotVelocity = direction * (power * BilliardsSimulation.MaxSpeed);
        table.Jolts.Clear();
        table.Shots++;
        table.Aimer = null;
        table.AimPower = 0f;
        table.BallInHand = false;
        table.ShotStart = Timing.CurTime;
        table.LastActivity = Timing.CurTime;
        table.ShotEnd = Timing.CurTime + TimeSpan.FromSeconds(ShotSeconds(ent));
        Dirty(ent);

        _audio.PlayPredicted(table.StrikeSound, ent, args.Actor);
        UpdateUi(ent);
    }

    private void OnNewGame(Entity<WGBilliardsTableComponent> ent, ref BilliardsNewGameMessage args)
    {
        if (!IsRoot(ent)
            || !CanStartGame(ent, args.Actor)
            || !Enum.IsDefined(args.Mode)
            || args.Mode == BilliardsMode.Unselected)
        {
            return;
        }

        var table = ent.Comp;
        var limit = PlayerLimit(args.Mode);
        var starter = PlayerIndex(table, args.Actor);

        // The last winner breaks the next rack if they're still at the table.
        var winner = table.Finished ? table.Champion?.Entity : null;

        if (starter < 0)
        {
            // Someone new starting the table takes the first seat.
            table.Players.Clear();
            if (limit > 0)
            {
                var name = Identity.Name(args.Actor, EntityManager);
                table.Players.Add(new BilliardsPlayer(GetNetEntity(args.Actor), name, 0));
            }
        }
        else if (limit > 0 && starter >= limit)
        {
            var player = table.Players[starter];
            table.Players.RemoveAt(starter);
            table.Players.Insert(limit - 1, player);
        }

        if (table.Players.Count > limit)
            table.Players.RemoveRange(limit, table.Players.Count - limit);

        for (var index = 0; index < table.Players.Count; index++)
        {
            table.Players[index] = table.Players[index] with { Score = StartingScore(table, args.Mode) };
        }

        table.Mode = args.Mode;
        table.LeftScores.Clear();
        table.LeftGroups.Clear();
        table.Champion = null;
        table.Turn = winner is { } previous ? Math.Max(0, table.Players.FindIndex(p => p.Entity == previous)) : 0;
        table.Aimer = null;
        table.BallInHand = false;
        table.SolidsPlayer = -1;
        table.Finished = false;
        table.Winner = -1;
        table.LastActivity = Timing.CurTime;
        table.Balls = BilliardsSimulation.Rack();
        table.AwaitingBreak = true;
        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnJoin(Entity<WGBilliardsTableComponent> ent, ref BilliardsJoinMessage args)
    {
        if (!IsRoot(ent) || !CanJoin(ent, args.Actor))
            return;

        var table = ent.Comp;
        var name = Identity.Name(args.Actor, EntityManager);
        var netActor = GetNetEntity(args.Actor);
        if (!table.LeftScores.Remove(netActor, out var score))
            score = StartingScore(table, table.Mode);

        table.Players.Add(new BilliardsPlayer(netActor, name, score));
        TurnToLiving(table);

        if (table.Mode == BilliardsMode.SolidsStripes)
        {
            // Alone at the table, a returning player takes back their own group; beside someone, the other one.
            if (table.LeftGroups.Remove(netActor, out var solids) && table.SolidsPlayer >= 0 && table.Players.Count == 1)
                table.SolidsPlayer = solids ? 0 : 1;

            // Balls may have gone down while they were away.
            CountGroups(table);
        }
        table.LastActivity = Timing.CurTime;
        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnLeave(Entity<WGBilliardsTableComponent> ent, ref BilliardsLeaveMessage args)
    {
        if (!IsRoot(ent) || !CanLeave(ent, args.Actor))
            return;

        var table = ent.Comp;
        var index = PlayerIndex(table, args.Actor);
        if (!table.Finished)
        {
            table.LeftScores[table.Players[index].Entity] = table.Players[index].Score;
            if (table.Mode == BilliardsMode.SolidsStripes && table.SolidsPlayer >= 0)
                table.LeftGroups[table.Players[index].Entity] = index == table.SolidsPlayer;
        }

        table.Players.RemoveAt(index);
        table.LastActivity = Timing.CurTime;

        if (index < table.Turn)
            table.Turn--;

        if (table.Turn >= table.Players.Count)
            table.Turn = 0;

        if (index < table.Winner)
            table.Winner--;
        else if (index == table.Winner)
            table.Winner = -1;

        if (index < table.SolidsPlayer)
            table.SolidsPlayer--;
        else if (index == table.SolidsPlayer)
            table.SolidsPlayer = table.Players.Count;

        // With nobody alive seated but a living player away, the rack waits for them rather than ending.
        var waiting = !table.Players.Any(player => player.Score > 0)
                      && table.LeftScores.Values.Any(lives => lives > 0);

        if (table.Mode == BilliardsMode.Killer
            && !table.Finished
            && table.Players.Count > 0
            && !waiting
            && !TryFinishKiller(ent, args.Actor)
            && table.Players[table.Turn].Score <= 0)
        {
            AdvanceTurn(table);
        }

        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnSkip(Entity<WGBilliardsTableComponent> ent, ref BilliardsSkipMessage args)
    {
        if (!IsRoot(ent) || !CanSkip(ent, args.Actor))
            return;

        AdvanceTurn(ent.Comp);
        ent.Comp.LastActivity = Timing.CurTime;
        Dirty(ent);
        UpdateUi(ent);
    }
}
