using System.Linq;
using System.Numerics;
using Content.Server._WG.BodyRig;
using Content.Server._WG.CharacterSize;
using Content.Server.Body.Components;
using Content.Server.Chat.Managers;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Preferences.Managers;
using Content.Server.Traits;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Species.Components;
using Content.Shared.Sprite;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// The gestalt grows: with light, food and water a Diona buds extra nymphs, stands larger, slower and hungrier for each, and
/// gives them posts. A nymph is either counted in the body or an animal outside it, never both.
/// </summary>
public sealed partial class WGCrowdSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private CharacterSizeSystem _size = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDionaBodySystem _body = default!;

    private const string BranchHand = "wg-branch-hand";

    /// <summary>What bark stands in the way of: blows, cuts and shots.</summary>
    private static readonly string[] Blows = ["Blunt", "Slash", "Piercing"];

    private static readonly WGNymphPost[] Posts = [WGNymphPost.Branch, WGNymphPost.Bark, WGNymphPost.Nurse];

    /// <summary>How near a nymph has to be to climb in, in tiles.</summary>
    private const float ClimbRange = 1.6f;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private TimeSpan _nextCheck;

    /// <summary>The characters that have had the nymph they start with this round, by player and character slot.</summary>
    private readonly HashSet<(NetUserId User, int Slot)> _started = new();

    /// <summary>Bodies whose bark broke. Bodies aren't resized in the middle of a hit.</summary>
    private readonly HashSet<EntityUid> _broken = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrowdComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGCrowdComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCrowdComponent, WGPostNymphDoAfterEvent>(OnPosted);
        SubscribeLocalEvent<WGCrowdComponent, DamageModifyEvent>(OnDamageModify);
        SubscribeLocalEvent<WGCrowdComponent, ExtinguishedEvent>(OnExtinguished);
        SubscribeLocalEvent<WGCrowdComponent, BeforeGibbedEvent>(OnBeforeGibbed);
        SubscribeLocalEvent<WGCrowdComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSpareNymphComponent, GetVerbsEvent<Verb>>(OnSpareVerbs);
        // After traits, which may change the body whose size this goes by.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned, after: [typeof(TraitSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _started.Clear());
    }

    /// <summary>A clone was given the size of a crowd that it isn't.</summary>
    private void OnStartup(Entity<WGCrowdComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.OwnHeight != null && ent.Comp.Extras.Count == 0)
            Refresh(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        DropBark();
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        var crowds = EntityQueryEnumerator<WGCrowdComponent>();
        while (crowds.MoveNext(out var uid, out var crowd))
        {
            // Most ways of catching fire raise no event.
            if (crowd.Extras.Count > 0 && TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire)
                ShakeLoose((uid, crowd));

            if (now < crowd.NextLook)
                continue;

            crowd.NextLook = now + crowd.Interval;
            Live((uid, crowd));
        }

        var spares = EntityQueryEnumerator<WGSpareNymphComponent>();
        while (spares.MoveNext(out var uid, out var spare))
        {
            if (spare.GoingHome && HomeOf(spare) is { } home && CanTakeIn(home, uid))
                TakeIn(home, uid);
        }
    }

    #region Growing

    /// <summary>
    /// A character starts the shift with one nymph grown, once a round. Clones and reformed bodies don't spawn this way, and neither does
    /// whoever wakes from cryosleep, but a character left behind can join again.
    /// </summary>
    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        if (!TryComp<WGCrowdComponent>(args.Mob, out var crowd))
            return;

        // Which character is picked can't change while its player is in the round.
        var slot = _preferences.GetPreferencesOrNull(args.Player.UserId)?.SelectedCharacterIndex ?? 0;
        if (!HasRoom((args.Mob, crowd)) || !_started.Add((args.Player.UserId, slot)))
            return;

        crowd.Extras.Add(new WGCrowdNymph());
        Refresh((args.Mob, crowd));
        _chat.DispatchServerMessage(args.Player, Loc.GetString("wg-diona-crowd-start"));
    }

    /// <summary>An interval of a crowd's life: what the extra ones eat, and what the next one grows.</summary>
    private void Live(Entity<WGCrowdComponent> ent)
    {
        if (!_mobState.IsAlive(ent))
            return;

        var seconds = (float) ent.Comp.Interval.TotalSeconds;
        TryComp<HungerComponent>(ent, out var hunger);
        if (hunger != null && ent.Comp.Extras.Count > 0)
            _hunger.ModifyHunger(ent, -hunger.ActualDecayRate * seconds * ent.Comp.Appetite * ent.Comp.Extras.Count, hunger);

        if (hunger != null && _hunger.GetHunger(hunger) < ent.Comp.HungerFloor
            || TryComp<ThirstComponent>(ent, out var thirst) && thirst.CurrentThirst < ent.Comp.ThirstFloor
            || !HasRoom(ent) || !_body.InBrightLight(ent))
            return;

        var time = HasComp<WGRootedComponent>(ent) ? ent.Comp.RootedBudTime : ent.Comp.BudTime;
        ent.Comp.Bud += (float) (ent.Comp.Interval / time);
        // A sum of many small steps may fall a hair short.
        if (ent.Comp.Bud < 0.9999f)
            return;

        ent.Comp.Bud = 0f;
        ent.Comp.Extras.Add(new WGCrowdNymph());
        Refresh(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-crowd-budded"), ent, ent, PopupType.Medium);
    }

    /// <summary>Whether another nymph may belong to it. The ones outside count as well, or it could bud without end.</summary>
    private bool HasRoom(Entity<WGCrowdComponent> ent)
    {
        return ent.Comp.Extras.Count + SparesOf(ent).Count < ent.Comp.MaxExtras;
    }

    /// <summary>The mind a body's nymphs belong to, or the body itself while nobody is in it.</summary>
    private EntityUid OwnerKey(EntityUid diona)
    {
        return _mind.TryGetMind(diona, out var mindId, out _) ? mindId : diona;
    }

    /// <summary>A body has another mind for good, and its nymphs that are outside go by the mind they come home to.</summary>
    public void PassOn(EntityUid from, EntityUid to)
    {
        var query = AllEntityQuery<WGSpareNymphComponent>();
        while (query.MoveNext(out _, out var spare))
        {
            if (spare.Belongs == from)
                spare.Belongs = to;
        }
    }

    /// <summary>The living nymphs of a body that are outside it.</summary>
    private List<EntityUid> SparesOf(EntityUid diona)
    {
        var key = OwnerKey(diona);
        var spares = new List<EntityUid>();
        var query = AllEntityQuery<WGSpareNymphComponent>();
        while (query.MoveNext(out var uid, out var spare))
        {
            if (spare.Belongs == key && !TerminatingOrDeleted(uid) && !_mobState.IsDead(uid))
                spares.Add(uid);
        }

        return spares;
    }

    /// <summary>The Diona a nymph can go back to now, if it lives.</summary>
    private Entity<WGCrowdComponent>? HomeOf(WGSpareNymphComponent spare)
    {
        var body = CompOrNull<MindComponent>(spare.Belongs)?.OwnedEntity ?? spare.Belongs;
        return TryComp<WGCrowdComponent>(body, out var crowd) ? (body, crowd) : null;
    }

    /// <summary>Sets the body's size, pace and hands to the nymphs that are in it.</summary>
    private void Refresh(Entity<WGCrowdComponent> ent)
    {
        ent.Comp.Count = ent.Comp.Extras.Count;
        Dirty(ent);
        _speed.RefreshMovementSpeedModifiers(ent);
        FitSize(ent);

        var branch = ent.Comp.Extras.Any(extra => extra.Post == WGNymphPost.Branch);
        if (branch == HasComp<WGBranchHandComponent>(ent))
            return;

        if (branch)
        {
            // First, so that cuffs already on bind the new hand too.
            EnsureComp<WGBranchHandComponent>(ent);
            _hands.AddHand(ent, BranchHand, HandLocation.Middle);
        }
        else
        {
            _hands.RemoveHand(ent, BranchHand);
            RemComp<WGBranchHandComponent>(ent);
        }
    }

    /// <summary>Always from the body's own size, so it comes back exactly.</summary>
    private void FitSize(Entity<WGCrowdComponent> ent)
    {
        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        if (ent.Comp.Extras.Count > 0)
        {
            ent.Comp.OwnHeight ??= humanoid.Height;
            ent.Comp.OwnWidth ??= humanoid.Width;
        }

        if (ent.Comp.OwnHeight is not { } height || ent.Comp.OwnWidth is not { } width)
            return;

        var share = 1f + ent.Comp.Growth * ent.Comp.Extras.Count;
        humanoid.Height = height * share;
        humanoid.Width = width * share;
        Dirty(ent, humanoid);
        EnsureComp<ScaleVisualsComponent>(ent);
        _appearance.SetData(ent, ScaleVisuals.Scale, new Vector2(humanoid.Width, humanoid.Height), EnsureComp<AppearanceComponent>(ent));
        _size.Fit(ent, _bodyRig.BodyOf(ent));

        if (ent.Comp.Extras.Count > 0)
            return;

        ent.Comp.OwnHeight = null;
        ent.Comp.OwnWidth = null;
    }

    #endregion

    #region Posts

    private void OnGetVerbs(Entity<WGCrowdComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract || ent.Comp.Extras.Count == 0)
            return;

        var category = new VerbCategory("wg-diona-crowd-verbs", null);
        for (var i = 0; i < ent.Comp.Extras.Count; i++)
        {
            var index = i;
            var now = ent.Comp.Extras[i].Post;
            foreach (var post in Posts)
            {
                if (post == now || post == WGNymphPost.Branch && HasComp<WGBranchHandComponent>(ent))
                    continue;

                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString("wg-diona-crowd-verb-post", ("number", i + 1), ("from", PostName(now)), ("to", PostName(post))),
                    Message = Loc.GetString($"wg-diona-crowd-message-{post.ToString().ToLowerInvariant()}"),
                    Category = category,
                    Act = () => TryPost(ent, index, post),
                });
            }
        }
    }

    private string PostName(WGNymphPost post)
    {
        return Loc.GetString($"wg-diona-crowd-post-{post.ToString().ToLowerInvariant()}");
    }

    /// <summary>Whether a nymph can be bark. One that broke can't until it has healed.</summary>
    private bool CanBeBark(WGCrowdComponent crowd, WGCrowdNymph nymph)
    {
        if (nymph.Soaked > 0f && _timing.CurTime >= nymph.HealsAt)
            nymph.Soaked = 0f;

        return nymph.Soaked < crowd.BarkSoak;
    }

    private bool CanPost(Entity<WGCrowdComponent> ent, int index, WGNymphPost post)
    {
        if (index < 0 || index >= ent.Comp.Extras.Count || post == WGNymphPost.Branch && HasComp<WGBranchHandComponent>(ent))
            return false;

        if (post != WGNymphPost.Bark || CanBeBark(ent, ent.Comp.Extras[index]))
            return true;

        var minutes = (int) Math.Ceiling((ent.Comp.Extras[index].HealsAt - _timing.CurTime).TotalMinutes);
        _popup.PopupEntity(Loc.GetString("wg-diona-crowd-refuse-broken", ("minutes", minutes)), ent, ent);
        return false;
    }

    /// <summary>Starts moving a nymph to another post.</summary>
    public bool TryPost(Entity<WGCrowdComponent> ent, int index, WGNymphPost post)
    {
        return _body.CanAct(ent) && CanPost(ent, index, post) && _doAfter.TryStartDoAfter(
            new DoAfterArgs(EntityManager, ent, ent.Comp.PostTime, new WGPostNymphDoAfterEvent(index, post), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
            });
    }

    private void OnPosted(Entity<WGCrowdComponent> ent, ref WGPostNymphDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        SetPost(ent, args.Index, args.Post);
    }

    /// <summary>Gives a nymph a post at once. A body has one branch, and bark that has been hit stays as worn as it is.</summary>
    public void SetPost(Entity<WGCrowdComponent> ent, int index, WGNymphPost post)
    {
        if (!CanPost(ent, index, post))
            return;

        ent.Comp.Extras[index].Post = post;
        Refresh(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-crowd-posted", ("number", index + 1), ("post", PostName(post))), ent, ent);
    }

    /// <summary>Bark takes the blows, cuts and shots someone deals, and drops off when it has had enough.</summary>
    private void OnDamageModify(Entity<WGCrowdComponent> ent, ref DamageModifyEvent args)
    {
        if (args.Origin == null || ent.Comp.Count == 0 || ent.Comp.Extras.All(extra => extra.Post != WGNymphPost.Bark))
            return;

        // The event may hold the caller's own specifier.
        var damage = new DamageSpecifier(args.Damage);
        var fallen = false;
        foreach (var type in Blows)
        {
            if (!damage.DamageDict.TryGetValue(type, out var amount) || amount <= FixedPoint2.Zero)
                continue;

            foreach (var bark in ent.Comp.Extras)
            {
                if (bark.Post != WGNymphPost.Bark || !CanBeBark(ent, bark))
                    continue;

                var taken = FixedPoint2.Min(amount, FixedPoint2.New(ent.Comp.BarkSoak - bark.Soaked));
                amount -= taken;
                bark.Soaked += taken.Float();
                bark.HealsAt = _timing.CurTime + ent.Comp.BarkHealTime;
                // A hundredth is as fine as damage gets.
                if (bark.Soaked >= ent.Comp.BarkSoak - 0.01f)
                {
                    bark.Soaked = ent.Comp.BarkSoak;
                    fallen = true;
                }

                if (amount <= FixedPoint2.Zero)
                    break;
            }

            damage.DamageDict[type] = amount;
        }

        args.Damage = damage;
        if (fallen)
            _broken.Add(ent);
    }

    /// <summary>Lets the bark that broke since the last tick drop off, stunned.</summary>
    private void DropBark()
    {
        if (_broken.Count == 0)
            return;

        foreach (var uid in _broken.ToArray())
        {
            // A body that came apart in the same hit has let everything go already.
            if (TerminatingOrDeleted(uid) || !TryComp<WGCrowdComponent>(uid, out var crowd))
                continue;

            var fallen = crowd.Extras.Where(extra => extra.Post == WGNymphPost.Bark && extra.Soaked >= crowd.BarkSoak).ToList();
            if (fallen.Count == 0)
                continue;

            crowd.Extras.RemoveAll(fallen.Contains);
            Refresh((uid, crowd));
            foreach (var bark in fallen)
            {
                // Apart, so that one an animal can't be given doesn't stop the other.
                var nymph = LetGo(uid, bark);
                _stun.TryKnockdown(nymph, crowd.BarkStun, true);
                _stun.TryStun(nymph, crowd.BarkStun, true);
            }

            _popup.PopupEntity(Loc.GetString("wg-diona-crowd-bark-off", ("user", Identity.Entity(uid, EntityManager))), uid, PopupType.MediumCaution);
        }

        _broken.Clear();
    }

    /// <summary>Whether it has a nurse to send, and takes it out of the body if so.</summary>
    public bool TryTakeNurse(Entity<WGCrowdComponent> ent, out EntityUid nymph)
    {
        nymph = default;
        var index = ent.Comp.Extras.FindIndex(extra => extra.Post == WGNymphPost.Nurse);
        if (index < 0)
            return false;

        var nurse = ent.Comp.Extras[index];
        ent.Comp.Extras.RemoveAt(index);
        Refresh(ent);
        nymph = LetGo(ent, nurse);
        return true;
    }

    /// <summary>Lets an extra nymph out of the body, one without a post if there is one.</summary>
    public bool TryLetGo(Entity<WGCrowdComponent> ent, out EntityUid nymph)
    {
        nymph = default;
        if (ent.Comp.Extras.Count == 0)
            return false;

        var extra = ent.Comp.Extras.FirstOrDefault(spare => spare.Post == WGNymphPost.None) ?? ent.Comp.Extras[^1];
        ent.Comp.Extras.Remove(extra);
        Refresh(ent);
        nymph = LetGo(ent, extra);
        return true;
    }

    private void OnExamined(Entity<WGCrowdComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Count == 0 && args.Examiner != ent.Owner || args.Examiner != ent.Owner && Identity.Name(ent, EntityManager) != Name(ent))
            return;

        if (ent.Comp.Count > 0)
            args.PushMarkup(Loc.GetString("wg-diona-crowd-examine", ("count", ent.Comp.Count)));
        if (args.Examiner == ent.Owner && ent.Comp.Bud > 0f)
            args.PushMarkup(Loc.GetString("wg-diona-crowd-examine-bud", ("percent", (int) (ent.Comp.Bud * 100f))));
    }

    #endregion

    #region Out and in

    /// <summary>Makes the animal a nymph is outside the body. The caller has taken it out of the count.</summary>
    private EntityUid LetGo(EntityUid diona, WGCrowdNymph was)
    {
        var nymph = SpawnAtPosition(Comp<WGCrowdComponent>(diona).Nymph, Transform(diona).Coordinates);
        var spare = Comp<WGSpareNymphComponent>(nymph);
        spare.Belongs = OwnerKey(diona);
        spare.Was = was;
        _body.Colour(nymph, diona);
        MakePart(nymph);
        return nymph;
    }

    /// <summary>Has a nymph walk back to its Diona, and climb in when it gets there.</summary>
    public void SendHome(EntityUid nymph)
    {
        if (!TryComp<WGSpareNymphComponent>(nymph, out var spare) || HomeOf(spare) is not { } home)
            return;

        ComeRightUp(nymph);

        spare.GoingHome = true;
        WalkTo(nymph, home);
    }

    /// <summary>Makes a nymph a part of someone: it can't grow a body for itself, and it goes nowhere it isn't sent.</summary>
    public void MakePart(EntityUid nymph)
    {
        RemComp<ReformComponent>(nymph);
        RemComp<HTNComponent>(nymph);
    }

    /// <summary>Has a nymph walk to someone and stay near them.</summary>
    public void WalkTo(EntityUid nymph, EntityUid target)
    {
        var htn = EnsureComp<HTNComponent>(nymph);
        htn.RootTask = new HTNCompoundTask { Task = "FollowCompound" };
        _npc.SetBlackboard(nymph, NPCBlackboard.FollowTarget, new EntityCoordinates(target, Vector2.Zero), htn);
        _npc.WakeNPC(nymph, htn);
    }

    private void ShakeLoose(Entity<WGCrowdComponent> ent)
    {
        var loose = ent.Comp.Extras.ToList();
        ent.Comp.Extras.Clear();
        Refresh(ent);
        foreach (var extra in loose)
        {
            LetGo(ent, extra);
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-crowd-shaken"), ent, ent, PopupType.LargeCaution);
    }

    /// <summary>A fire that went out again before the next look at it.</summary>
    private void OnExtinguished(Entity<WGCrowdComponent> ent, ref ExtinguishedEvent args)
    {
        if (ent.Comp.Extras.Count > 0)
            ShakeLoose(ent);
    }

    /// <summary>Has a nymph that follows someone come near enough to climb in. An escort stops 3 tiles short.</summary>
    public void ComeRightUp(EntityUid nymph)
    {
        var htn = EnsureComp<HTNComponent>(nymph);
        _npc.SetBlackboard(nymph, "FollowRange", ClimbRange * 0.8f, htn);
        _npc.SetBlackboard(nymph, "FollowCloseRange", ClimbRange * 0.6f, htn);
    }

    /// <summary>Has a nymph stay where it is again.</summary>
    public void StopWalking(EntityUid nymph)
    {
        if (!TryComp<HTNComponent>(nymph, out var htn))
            return;

        _npc.SleepNPC(nymph, htn);
        RemComp<HTNComponent>(nymph);
    }

    /// <summary>When the body comes apart its extra nymphs are siblings of the other three, wherever they are.</summary>
    private void OnBeforeGibbed(Entity<WGCrowdComponent> ent, ref BeforeGibbedEvent args)
    {
        var loose = ent.Comp.Extras.ToList();
        ent.Comp.Extras.Clear();
        foreach (var extra in loose)
        {
            LetGo(ent, extra);
        }

        foreach (var spare in SparesOf(ent))
        {
            if (TryComp<WGGestaltNymphComponent>(spare, out var gestalt))
                gestalt.Body = ent;
        }
    }

    private void OnSpareVerbs(Entity<WGSpareNymphComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<WGCrowdComponent>(args.User, out var crowd) || ent.Comp.Belongs != OwnerKey(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-crowd-verb-take"),
            Disabled = !CanTakeIn((user, crowd), ent),
            Act = () => TakeIn((user, crowd), ent),
        });
    }

    private bool CanTakeIn(Entity<WGCrowdComponent> ent, EntityUid nymph)
    {
        return _mobState.IsAlive(ent) && _mobState.IsAlive(nymph) && ent.Comp.Extras.Count < ent.Comp.MaxExtras
               && !HasComp<StunnedComponent>(nymph) && !_containers.IsEntityInContainer(nymph) && !_containers.IsEntityInContainer(ent)
               && !(TryComp<FlammableComponent>(ent, out var fire) && fire.OnFire)
               && !HasComp<ActorComponent>(nymph) && !HasComp<VisitingMindComponent>(nymph)
               && !(TryComp<MindContainerComponent>(nymph, out var mind) && mind.HasMind)
               && _transform.InRange(Transform(ent).Coordinates, Transform(nymph).Coordinates, ClimbRange);
    }

    /// <summary>Takes a nymph back into the body, without a post, and as worn as it is hurt.</summary>
    public bool TakeIn(Entity<WGCrowdComponent> ent, EntityUid nymph)
    {
        if (!TryComp<WGSpareNymphComponent>(nymph, out var spare) || spare.Belongs != OwnerKey(ent) || !CanTakeIn(ent, nymph))
            return false;

        // It has 30 health of its own: one near death makes poor bark, and one that broke is still broken.
        var back = new WGCrowdNymph { Soaked = spare.Was.Soaked, HealsAt = spare.Was.HealsAt };
        CanBeBark(ent, back);
        var hurt = Math.Min(CompOrNull<DamageableComponent>(nymph)?.TotalDamage.Float() ?? 0f, ent.Comp.BarkSoak - 1f);
        if (hurt > back.Soaked)
        {
            back.Soaked = hurt;
            back.HealsAt = _timing.CurTime + ent.Comp.BarkHealTime;
        }

        ent.Comp.Extras.Add(back);
        _body.DropGear(nymph);
        Del(nymph);
        Refresh(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-crowd-taken", ("user", Identity.Entity(ent, EntityManager))), ent);
        return true;
    }

    #endregion
}
