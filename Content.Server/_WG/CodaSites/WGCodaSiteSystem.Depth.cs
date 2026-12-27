using System.Linq;
using System.Numerics;
using Content.Server.Nutrition.Components;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.Lattice;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.StatusEffect;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.CodaSites;

/// <summary>What each site has beyond its one mechanic: its resident's part, offerings, the clerk, the switch, the Echo's haunting.</summary>
public sealed partial class WGCodaSiteSystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    private const string ForcedSleep = "ForcedSleep";

    /// <summary>Who each of this round's dead was played by, so their grave can tell them of an offering.</summary>
    private readonly Dictionary<string, NetUserId> _deadUsers = new();

    /// <summary>The name each Hospice patient went by.</summary>
    private readonly Dictionary<NetUserId, string> _hospiceNames = new();
    private readonly HashSet<(NetUserId User, int Index)> _offered = new();

    private void InitializeDepth()
    {
        SubscribeLocalEvent<WGLastAnchorComponent, ExaminedEvent>(OnAnchorExamined);
        SubscribeLocalEvent<WGHospiceLedgerComponent, ExaminedEvent>(OnLedgerExamined);
        SubscribeLocalEvent<WGHospiceAttendantComponent, BeforeDamageChangedEvent>(OnAttendantHarmed);
        SubscribeLocalEvent<WGOrchardFruitComponent, UseInHandEvent>(OnFruitEaten);
        SubscribeLocalEvent<WGGraveRockComponent, InteractUsingEvent>(OnGraveOffered, before: BeforeTools);
        SubscribeLocalEvent<WGWaitingClerkComponent, InteractHandEvent>(OnClerkAsked);
        SubscribeLocalEvent<WGBroadcastSwitchComponent, InteractHandEvent>(OnSwitchThrown);
        SubscribeLocalEvent<DockEvent>(OnDocked);
        SubscribeLocalEvent<WGEchoForeignComponent, StackSplitEvent>(OnForeignSplit);
        SubscribeLocalEvent<WGEchoItemComponent, StackSplitEvent>(OnEchoItemSplit);
    }

    private void ResetDepth()
    {
        _deadUsers.Clear();
        _hospiceNames.Clear();
        _offered.Clear();
        _warned.Clear();
    }

    private void UpdateDepth(TimeSpan now)
    {
        RipenFruit(now);
    }

    /// <summary>Someone of a kind on a grid: the Last Anchor's tender, the Tower's operator.</summary>
    private EntityUid? ResidentOn<T>(EntityUid? grid) where T : IComponent
    {
        if (grid == null)
            return null;

        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return uid;
        }

        return null;
    }

    private void Say(EntityUid speaker, string key, params (string, object)[] args)
    {
        _chat.TrySendInGameICMessage(speaker, Loc.GetString(key, args), InGameICChatType.Speak, false, true);
    }

    /// <summary>
    /// What someone says of their own accord that isn't written down anywhere: the Tower's operator repeats the start
    /// of something the mast has heard.
    /// </summary>
    private string? SpecialLine(EntityUid uid)
    {
        if (!HasComp<WGTowerOperatorComponent>(uid) || _heard.Count == 0 || !_random.Prob(0.45f))
            return null;

        var words = _random.Pick(_heard).Message.Replace("\\", string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return null;

        return Loc.GetString("wg-codasite-operator-heard", ("words", string.Join(' ', words.Take(6))));
    }

    // The Lighthouse: the keeper comes to meet a ship.

    private void OnDocked(DockEvent args)
    {
        MeetArrival(args.GridAUid, args.DockA.Owner);
        MeetArrival(args.GridBUid, args.DockB.Owner);
    }

    private void MeetArrival(EntityUid grid, EntityUid dock)
    {
        if (HasComp<WGLighthouseComponent>(grid) && ResidentOn<WGLighthouseKeeperComponent>(grid) is { } keeper)
            Summon(keeper, dock, Loc.GetString($"wg-codasite-keeper-docked-{_random.Next(1, 4)}"));
    }

    // The Last Anchor.

    private void OnAnchorExamined(Entity<WGLastAnchorComponent> ent, ref ExaminedEvent args)
    {
        var left = ent.Comp.NextSwitch - _timing.CurTime;
        if (left < TimeSpan.Zero)
            return;

        args.PushMarkup(ent.Comp.Holding
            ? Loc.GetString("wg-codasite-anchor-holds", ("minutes", Math.Max(1, (int) Math.Ceiling(left.TotalMinutes))))
            : Loc.GetString("wg-codasite-anchor-fails", ("seconds", (int) Math.Ceiling(left.TotalSeconds))));
    }

    /// <summary>The anchor has begun to fail, or caught again: its tender goes to it, or says so.</summary>
    private void AnchorTurned(EntityUid core, bool holding)
    {
        if (ResidentOn<WGLastAnchorTenderComponent>(Transform(core).GridUid) is not { } tender)
            return;

        if (holding)
            Say(tender, $"wg-codasite-tender-holds-{_random.Next(1, 3)}");
        else
            Summon(tender, core, Loc.GetString($"wg-codasite-tender-failing-{_random.Next(1, 4)}"));
    }

    /// <summary>Someone fed the anchor: its tender thanks them, and gives something to whoever keeps at it.</summary>
    private void AnchorFedBy(Entity<WGLastAnchorComponent> core, EntityUid user)
    {
        if (!TryComp<ActorComponent>(user, out var actor)
            || ResidentOn<WGLastAnchorTenderComponent>(Transform(core).GridUid) is not { } tender
            || !TryComp<WGLastAnchorTenderComponent>(tender, out var comp))
            return;

        var fed = core.Comp.Fed.GetValueOrDefault(actor.PlayerSession.UserId) + 1;
        core.Comp.Fed[actor.PlayerSession.UserId] = fed;
        _rotate.TryFaceCoordinates(tender, _transform.GetWorldPosition(user));
        if (fed != comp.RewardAt)
        {
            Say(tender, $"wg-codasite-tender-thanks-{_random.Next(1, 4)}", ("name", Name(user)));
            return;
        }

        Say(tender, "wg-codasite-tender-reward", ("name", Name(user)));
        // On the deck where they are, never inside the seat they are strapped to.
        _hands.TryPickupAnyHand(user, SpawnAttachedTo(comp.Reward, _transform.GetMoverCoordinates(user)));
    }

    // The Hospice.

    private void OnLedgerExamined(Entity<WGHospiceLedgerComponent> ent, ref ExaminedEvent args)
    {
        if (_hospiceNames.Count == 0)
        {
            args.PushMarkup(Loc.GetString("wg-codasite-hospice-ledger-empty"));
            return;
        }

        args.PushMarkup(Loc.GetString("wg-codasite-hospice-ledger-heading"));
        foreach (var (user, name) in _hospiceNames)
        {
            args.PushMarkup(Loc.GetString("wg-codasite-hospice-ledger-line", ("name", name),
                ("visits", _hospiceVisits.GetValueOrDefault(user))));
        }
    }

    /// <summary>
    /// Nobody is fought at the Hospice. Whoever raises a hand to an attendant is put to sleep and laid on a cot, which
    /// mends them like anyone else, and counts.
    /// </summary>
    private void OnAttendantHarmed(Entity<WGHospiceAttendantComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Origin is not { } origin || !args.Damage.AnyPositive() || Offender(origin) is not { } offender
            || !TryComp<ActorComponent>(offender, out var actor) || !IsVisitor(offender)
            || HasComp<SleepingComponent>(offender))
            return;

        Say(ent, $"wg-codasite-hospice-hush-{_random.Next(1, 4)}", ("name", Name(offender)));
        _popup.PopupEntity(Loc.GetString("wg-codasite-hospice-sedated"), offender, actor.PlayerSession, PopupType.LargeCaution);
        _statusEffects.TryAddStatusEffect<ForcedSleepingComponent>(offender, ForcedSleep, TimeSpan.FromSeconds(25), false);

        // The nearest empty cot.
        var here = _transform.GetWorldPosition(offender);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        var cots = EntityQueryEnumerator<WGHospiceCotComponent, StrapComponent, TransformComponent>();
        while (cots.MoveNext(out var cot, out _, out var strap, out var xform))
        {
            if (xform.GridUid != Transform(ent).GridUid || strap.BuckledEntities.Count > 0)
                continue;

            var away = (_transform.GetWorldPosition(xform) - here).Length();
            if (away >= best)
                continue;

            best = away;
            nearest = cot;
        }

        if (nearest is not { } bed)
            return;

        _transform.SetCoordinates(offender, Transform(bed).Coordinates);
        _buckle.TryBuckle(offender, null, bed);
    }

    // The Orchard.

    /// <summary>Fruit ripens on the vines while someone is there to be tempted by it.</summary>
    private void RipenFruit(TimeSpan now)
    {
        var roots = EntityQueryEnumerator<WGOrchardRootComponent, TransformComponent>();
        while (roots.MoveNext(out _, out var root, out var xform))
        {
            if (now < root.NextFruit || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
                continue;

            root.NextFruit = now + root.FruitEvery;
            root.Fruits.RemoveAll(f => TerminatingOrDeleted(f));
            if (root.Fruits.Count >= root.FruitCap || !Players().Any(p => Transform(p.Mob).GridUid == grid))
                continue;

            var vines = new List<Vector2i>();
            var query = EntityQueryEnumerator<WGOrchardVineComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var vineXform))
            {
                if (vineXform.GridUid == grid)
                    vines.Add(_map.TileIndicesFor(grid, gridComp, vineXform.Coordinates));
            }

            _random.Shuffle(vines);
            foreach (var vine in vines)
            {
                var beside = Cardinals.Select(side => vine + side).Where(t => Open(grid, gridComp, t)).ToList();
                if (beside.Count == 0)
                    continue;

                root.Fruits.Add(SpawnAttachedTo(root.Fruit, _map.GridTileToLocal(grid, gridComp, _random.Pick(beside))));
                break;
            }
        }
    }

    private void OnFruitEaten(Entity<WGOrchardFruitComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _driftMind.Calm(args.User, ent.Comp.Calm);
        _popup.PopupEntity(Loc.GetString("wg-codasite-orchard-fruit-eaten"), args.User, args.User, PopupType.Medium);

        // The orchard knows it has been tasted: every root on the map sends its vines out faster.
        var map = Transform(args.User).MapUid;
        var roots = EntityQueryEnumerator<WGOrchardRootComponent, TransformComponent>();
        while (roots.MoveNext(out _, out var root, out var xform))
        {
            if (xform.MapUid != map)
                continue;

            var faster = root.GrowEvery * ent.Comp.Hastens;
            root.GrowEvery = faster < TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : faster;
        }

        QueueDel(ent);
    }

    // The Graveyard Field.

    /// <summary>
    /// Something left at a named grave: a coin, a sheet of steel, something to eat. It is gone, the one who left it is
    /// a little calmer for it the first time, and the dead one is told.
    /// </summary>
    private void OnGraveOffered(Entity<WGGraveRockComponent> ent, ref InteractUsingEvent args)
    {
        var dead = DeadThisRound();
        if (args.Handled || ent.Comp.Index >= dead.Count || !TryComp<ActorComponent>(args.User, out var actor)
            || !IsVisitor(args.User) || HasComp<ToolComponent>(args.Used))
            return;

        // Only what is given up easily: one of a stack, or food. Nobody loses a rifle to a slip of the hand.
        var stack = CompOrNull<StackComponent>(args.Used);
        if (stack == null && !HasComp<FoodComponent>(args.Used))
            return;

        args.Handled = true;
        var name = dead[ent.Comp.Index];
        var left = Name(args.Used);
        if (stack == null || !_stacks.Use(args.Used, 1, stack))
            QueueDel(args.Used);

        _popup.PopupEntity(Loc.GetString("wg-codasite-grave-offered", ("item", left), ("name", name)), args.User, args.User,
            PopupType.Medium);
        if (_offered.Add((actor.PlayerSession.UserId, ent.Comp.Index)))
            _driftMind.Calm(args.User, ent.Comp.Calm / 2f);

        if (_deadUsers.TryGetValue(name, out var user) && user != actor.PlayerSession.UserId
            && _players.TryGetSessionById(user, out var session) && session.AttachedEntity is { } theirs)
        {
            _popup.PopupEntity(Loc.GetString("wg-codasite-grave-offering-felt", ("item", left)), theirs, session, PopupType.Large);
        }
    }

    // The Waiting Room.

    /// <summary>The clerk sees whoever's number has come up, and strikes them off: they are not called again.</summary>
    private void OnClerkAsked(Entity<WGWaitingClerkComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(args.User, out var actor) || !IsVisitor(args.User))
            return;

        args.Handled = true;
        _rotate.TryFaceCoordinates(ent, _transform.GetWorldPosition(args.User));
        var user = actor.PlayerSession.UserId;
        var grid = Transform(ent).GridUid;
        var boards = EntityQueryEnumerator<WGWaitingBoardComponent, TransformComponent>();
        while (boards.MoveNext(out _, out var board, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            if (board.Seen.Contains(user))
            {
                Say(ent, "wg-codasite-clerk-already", ("name", Name(args.User)));
                return;
            }

            if (!board.Called.Remove(user))
            {
                Say(ent, $"wg-codasite-clerk-wait-{_random.Next(1, 4)}", ("name", Name(args.User)));
                return;
            }

            board.Ticketed.Remove(user);
            board.Seen.Add(user);
            _driftMind.Calm(args.User, ent.Comp.Calm);
            Say(ent, "wg-codasite-clerk-seen", ("name", Name(args.User)));
            _popup.PopupEntity(Loc.GetString("wg-codasite-waiting-seen"), args.User, args.User, PopupType.Medium);
            return;
        }

        // The board is broken: nobody is waiting for anything.
        Say(ent, "wg-codasite-clerk-closed");
    }

    // The Broadcast Tower.

    /// <summary>The switch quiets the mast for a while. What falls due meanwhile is never sent.</summary>
    private void OnSwitchThrown(Entity<WGBroadcastSwitchComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !IsVisitor(args.User))
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        var grid = Transform(ent).GridUid;
        var towers = EntityQueryEnumerator<WGBroadcastTowerComponent, TransformComponent>();
        while (towers.MoveNext(out _, out var tower, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            if (now < tower.NextMute)
            {
                _popup.PopupEntity(Loc.GetString("wg-codasite-tower-switch-stuck"), ent, args.User);
                return;
            }

            tower.MutedUntil = now + tower.MuteFor;
            tower.NextMute = now + tower.MuteRest;
            _popup.PopupEntity(Loc.GetString("wg-codasite-tower-switch-thrown", ("minutes", (int) tower.MuteFor.TotalMinutes)),
                ent, args.User, PopupType.Medium);
            if (ResidentOn<WGTowerOperatorComponent>(grid) is { } operatorUid)
                Say(operatorUid, $"wg-codasite-operator-quiet-{_random.Next(1, 3)}");
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-codasite-tower-switch-dead"), ent, args.User);
    }

    // The Echo.

    /// <summary>
    /// An announcement to nobody, naming someone from this round; and, less often, every figure aboard stopping to look
    /// at whoever is nearest. Also tells what was made aboard from what was brought.
    /// </summary>
    private void HauntEcho(EntityUid grid, WGEchoStationComponent echo, TimeSpan now)
    {
        var aboard = Players().Where(p => Transform(p.Mob).GridUid == grid).ToList();
        if (aboard.Count == 0)
            return;

        if (echo.NextAnnounce == TimeSpan.Zero)
            echo.NextAnnounce = now + TimeSpan.FromSeconds(_random.Next(40, 90));
        if (echo.NextStare == TimeSpan.Zero)
            echo.NextStare = now + TimeSpan.FromSeconds(_random.Next(echo.StareMin, echo.StareMax));

        if (now >= echo.NextAnnounce)
        {
            echo.NextAnnounce = now + TimeSpan.FromSeconds(_random.Next(echo.AnnounceMin, echo.AnnounceMax));
            var names = RoundNames(true);
            if (names.Count > 0)
            {
                var line = Loc.GetString($"wg-codasite-echo-announce-{_random.Next(1, 6)}", ("name", _random.Pick(names)));
                foreach (var (session, mob) in aboard)
                    _popup.PopupEntity(line, mob, session, PopupType.Large);
            }
        }

        if (now >= echo.NextStare)
        {
            echo.NextStare = now + TimeSpan.FromSeconds(_random.Next(echo.StareMin, echo.StareMax));
            var figures = EntityQueryEnumerator<WGEchoFigureComponent, WGCodaRoutineComponent, TransformComponent>();
            while (figures.MoveNext(out var uid, out _, out var routine, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                // They stop where they are and look, and then it is as if they never had.
                var here = _transform.GetWorldPosition(xform);
                var nearest = aboard.MinBy(p => (_transform.GetWorldPosition(p.Mob) - here).LengthSquared());
                Halt((uid, routine));
                routine.StayUntil = now + TimeSpan.FromSeconds(8);
                routine.NextLine = now + TimeSpan.FromSeconds(_random.Next(15, 30));
                _rotate.TryFaceCoordinates(uid, _transform.GetWorldPosition(nearest.Mob));
            }

            foreach (var (session, mob) in aboard)
                _popup.PopupEntity(Loc.GetString("wg-codasite-echo-stare"), mob, session, PopupType.LargeCaution);
        }

        if (now < echo.NextSweep)
            return;

        // What turns up aboard that wasn't here when it decayed: made here just now, it is Echo matter like the rest;
        // anything older was brought, and is left alone for good.
        echo.NextSweep = now + TimeSpan.FromSeconds(6);
        var fresh = _timing.TickRate * 20;
        var items = EntityQueryEnumerator<Content.Shared.Item.ItemComponent, TransformComponent, MetaDataComponent>();
        while (items.MoveNext(out var item, out _, out var xform, out var meta))
        {
            if (xform.GridUid != grid || HasComp<WGEchoItemComponent>(item) || HasComp<WGEchoForeignComponent>(item))
                continue;

            // Rounds and casings on the deck came out of a visitor's gun, however new they are.
            if (_timing.CurTick.Value - meta.CreationTick.Value <= fresh && xform.ParentUid == grid
                && !HasComp<CartridgeAmmoComponent>(item))
                EnsureComp<WGEchoItemComponent>(item).Home = grid;
            else
                EnsureComp<WGEchoForeignComponent>(item);
        }
    }

    /// <summary>Part of a stack is what the whole was: brought aboard, or the Echo's.</summary>
    private void OnForeignSplit(Entity<WGEchoForeignComponent> ent, ref StackSplitEvent args)
    {
        EnsureComp<WGEchoForeignComponent>(args.NewId);
    }

    private void OnEchoItemSplit(Entity<WGEchoItemComponent> ent, ref StackSplitEvent args)
    {
        EnsureComp<WGEchoItemComponent>(args.NewId).Home = ent.Comp.Home;
    }
}
