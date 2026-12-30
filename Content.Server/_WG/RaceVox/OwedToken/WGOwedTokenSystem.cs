using System.Globalization;
using Content.Server._WG.Photography;
using Content.Server.Actions;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Nutrition.Components;
using Content.Server.Preferences.Managers;
using Content.Server.Stack;
using Content.Shared._DV.CCVars;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceVox;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceVox.OwedToken;

/// <summary>
/// A favour on a scrap of metal. It names its maker, the favour and the day, nothing enforces it, and only the maker's
/// own character can settle it, in this round or a later one.
/// </summary>
public sealed partial class WGOwedTokenSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private WGVoxBodySystem _body = default!;

    private static readonly string[] FaceSlots = { "mask", "head" };
    private static readonly SpriteSpecifier BiteIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/file-signature.svg.192dpi.png"));

    /// <summary>
    /// How many tokens each character has made this round and not bitten. The tokens aren't counted in the world, so losing
    /// one or putting it in a deposit box doesn't free its place.
    /// </summary>
    private readonly Dictionary<int, int> _unpaid = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawn);
        SubscribeLocalEvent<WGTokenMakerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTokenMakerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGTokenMakerComponent, WGScratchTokenActionEvent>(OnScratchAction);
        SubscribeLocalEvent<WGTokenMakerComponent, WGScratchTokenDoAfterEvent>(OnScratched);
        SubscribeLocalEvent<WGTokenMakerComponent, WGBiteTokenDoAfterEvent>(OnBitten);
        SubscribeLocalEvent<WGOwedTokenComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGOwedTokenComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _unpaid.Clear();
    }

    private void OnMapInit(Entity<WGTokenMakerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGTokenMakerComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    /// <summary>Learns which character a body is, so that it is known again in a later round.</summary>
    private async void OnPlayerSpawn(PlayerSpawnCompleteEvent args)
    {
        var mob = args.Mob;
        var user = args.Player.UserId;
        if (!HasComp<WGTokenMakerComponent>(mob) || !_preferences.TryGetCachedPreferences(user, out var preferences)
            || !PhotoAlbumSystem.TryFindSlot(preferences, args.Profile, out var slot))
            return;

        try
        {
            var profiles = await _db.GetProfileIdsAsync(user.UserId);
            if (!TerminatingOrDeleted(mob) && profiles.TryGetValue(slot, out var profile) && TryComp<WGTokenMakerComponent>(mob, out var maker))
                maker.Profile = profile;
        }
        catch (Exception e)
        {
            Log.Error($"Reading the character of a token maker threw: {e}");
        }
    }

    #region Scratching

    private void OnScratchAction(Entity<WGTokenMakerComponent> ent, ref WGScratchTokenActionEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(ent, out var actor) || !CanScratch(ent, out _))
            return;

        args.Handled = true;
        var uid = ent.Owner;
        var session = actor.PlayerSession;
        _dialog.OpenDialog(session, Loc.GetString("wg-owed-token-dialog-title"),
            Loc.GetString("wg-owed-token-dialog-prompt", ("max", ent.Comp.MaxLength)),
            (string favour) =>
            {
                if (session.AttachedEntity == uid && TryComp<WGTokenMakerComponent>(uid, out var maker))
                    TryScratch((uid, maker), favour);
            });
    }

    /// <summary>Begins to scratch a favour into the metal in hand, or says why not.</summary>
    public bool TryScratch(Entity<WGTokenMakerComponent> ent, string favour)
    {
        if (!CanScratch(ent, out var metal) || Clean(ent, favour) is not { Length: > 0 } words)
            return false;

        // The rules of paper: what stops someone writing stops their claws too.
        var attempt = new PaperWriteAttemptEvent(metal);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.FailReason != null)
                _popup.PopupEntity(Loc.GetString(attempt.FailReason), ent, ent);
            return false;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.ScratchTime, new WGScratchTokenDoAfterEvent(), ent, used: metal)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                BreakOnHandChange = false,
            }))
            return false;

        ent.Comp.Favour = words;
        return true;
    }

    private void OnScratched(Entity<WGTokenMakerComponent> ent, ref WGScratchTokenDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.Favour is not { } favour)
            return;

        args.Handled = true;
        ent.Comp.Favour = null;
        if (!CanScratch(ent, out var metal) || !_stack.Use(metal, 1))
            return;

        var token = SpawnNextToOrDrop(ent.Comp.Token, ent);
        var comp = EnsureComp<WGOwedTokenComponent>(token);
        comp.Maker = Name(ent);
        comp.Favour = favour;
        comp.Day = DateTime.Today.AddYears(_cfg.GetCVar(DCCVars.YearOffset)).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        comp.MakerProfile = ent.Comp.Profile;
        comp.Round = _ticker.RoundId;
        if (ent.Comp.Profile is { } profile)
            _unpaid[profile] = Unpaid(profile) + 1;

        _hands.PickupOrDrop(ent, token);
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(ent):player} has scratched on {ToPrettyString(token):entity} the following text: {favour}");
        _body.Tell(ent, "wg-owed-token-made");
    }

    private bool CanScratch(Entity<WGTokenMakerComponent> ent, out EntityUid metal)
    {
        metal = default;
        if (!_body.CanAct(ent))
            return false;

        if (ent.Comp.Profile is not { } profile)
        {
            _body.Tell(ent, "wg-owed-token-nobody");
            return false;
        }

        if (Unpaid(profile) >= ent.Comp.MaxUnpaid)
        {
            _body.Tell(ent, "wg-owed-token-too-many");
            return false;
        }

        foreach (var held in _hands.EnumerateHeld(ent.Owner))
        {
            if (!TryComp<StackComponent>(held, out var stack) || stack.StackTypeId != ent.Comp.Metal.Id)
                continue;

            metal = held;
            return true;
        }

        _body.Tell(ent, "wg-owed-token-no-metal");
        return false;
    }

    /// <summary>How many tokens a character has made this round and not settled, wherever they are.</summary>
    public int Unpaid(int profile)
    {
        return _unpaid.GetValueOrDefault(profile);
    }

    /// <summary>One plain line of at most the length allowed, after what changes any writing had its say.</summary>
    private string Clean(Entity<WGTokenMakerComponent> ent, string favour)
    {
        var words = FormattedMessage.RemoveMarkupPermissive(favour).ReplaceLineEndings(" ").Trim();
        words = WGWrittenTextEvent.Apply(EntityManager, ent, words).Trim();
        return words.Length > ent.Comp.MaxLength ? words[..ent.Comp.MaxLength].Trim() : words;
    }

    #endregion

    #region Reading and settling

    private void OnExamined(Entity<WGOwedTokenComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Maker.Length == 0)
            return;

        args.PushMarkup(Loc.GetString("wg-owed-token-examine",
            ("maker", FormattedMessage.EscapeText(ent.Comp.Maker)),
            ("favour", FormattedMessage.EscapeText(ent.Comp.Favour)),
            ("day", FormattedMessage.EscapeText(ent.Comp.Day))));
        args.PushMarkup(Loc.GetString(ent.Comp.Settled ? "wg-owed-token-examine-settled" : "wg-owed-token-examine-open"));
    }

    private void OnGetVerbs(Entity<WGOwedTokenComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || ent.Comp.Settled || !TryComp<WGTokenMakerComponent>(args.User, out var maker)
            || !IsMaker(ent.Comp, maker))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Act = () => TryBite(ent, (user, maker)),
            Text = Loc.GetString("wg-owed-token-bite-verb"),
            Message = Loc.GetString("wg-owed-token-bite-message"),
            Icon = BiteIcon,
        });
    }

    /// <summary>Begins to bite a token in half, which only its maker can, holding it.</summary>
    public bool TryBite(Entity<WGOwedTokenComponent> token, Entity<WGTokenMakerComponent> maker)
    {
        return CanBite(token, maker) && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, maker, token.Comp.BiteTime,
            new WGBiteTokenDoAfterEvent(), maker, used: token)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private bool CanBite(Entity<WGOwedTokenComponent> token, Entity<WGTokenMakerComponent> maker)
    {
        if (token.Comp.Settled || !IsMaker(token.Comp, maker.Comp) || !_body.CanAct(maker))
            return false;

        if (!_hands.IsHolding(maker.Owner, token.Owner))
        {
            _body.Tell(maker, "wg-owed-token-not-held");
            return false;
        }

        if (!IsMouthCovered(maker))
            return true;

        _body.Tell(maker, "wg-owed-token-mask");
        return false;
    }

    private void OnBitten(Entity<WGTokenMakerComponent> ent, ref WGBiteTokenDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } used || !TryComp<WGOwedTokenComponent>(used, out var token)
            || !CanBite((used, token), ent))
            return;

        args.Handled = true;
        var bitten = SpawnNextToOrDrop(token.Bitten, ent);
        var comp = EnsureComp<WGOwedTokenComponent>(bitten);
        comp.Maker = token.Maker;
        comp.Favour = token.Favour;
        comp.Day = token.Day;
        comp.MakerProfile = token.MakerProfile;
        comp.Round = token.Round;
        comp.Settled = true;
        if (token.Round == _ticker.RoundId && token.MakerProfile is { } profile && Unpaid(profile) > 0)
            _unpaid[profile]--;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} settled {ToPrettyString(used):entity}: {token.Favour}");
        Del(used);
        _hands.PickupOrDrop(ent, bitten);
        _popup.PopupEntity(Loc.GetString("wg-owed-token-settled", ("maker", Identity.Entity(ent, EntityManager)),
            ("favour", comp.Favour)), ent, PopupType.Medium);
    }

    private static bool IsMaker(WGOwedTokenComponent token, WGTokenMakerComponent maker)
    {
        return maker.Profile is { } profile && token.MakerProfile == profile;
    }

    private bool IsMouthCovered(EntityUid uid)
    {
        foreach (var slot in FaceSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var worn) && TryComp<IngestionBlockerComponent>(worn, out var blocker) && blocker.Enabled)
                return true;
        }

        return false;
    }

    #endregion
}
