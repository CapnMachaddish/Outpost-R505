using System.Linq;
using Content.Server._WG.DownedFriend;
using Content.Server._WG.PlayerAsk;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceCanine.Pack;

/// <summary>
/// The people a Canine keeps: asked for with a verb, let go or left with another, and kept for as long as both players
/// stay in their bodies.
/// </summary>
public sealed partial class WGPackSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCanineMouthSystem _mouth = default!;
    [Dependency] private WGDownedFriendSystem _downed = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPackComponent, GetVerbsEvent<InnateVerb>>(OnPackVerbs);
        SubscribeLocalEvent<WGPackComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGPackComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<WGPackComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPackmateComponent, GetVerbsEvent<InnateVerb>>(OnMateVerbs);
    }

    /// <summary>Whether someone is in a body's pack: the player who agreed, in the body they agreed in.</summary>
    public bool IsMember(Entity<WGPackComponent?> pack, EntityUid uid)
    {
        return Resolve(pack, ref pack.Comp, false) && UserOf(pack) == pack.Comp.Keeper && UserOf(uid) is { } user
               && pack.Comp.Members.TryGetValue(user, out var member) && member.Body == uid;
    }

    /// <summary>Everyone a body keeps as its pack, and those whose pack it is in.</summary>
    public HashSet<EntityUid> Friends(EntityUid uid)
    {
        var friends = new HashSet<EntityUid>();
        if (TryComp<WGPackComponent>(uid, out var pack))
            friends.UnionWith(pack.Members.Values.Select(member => member.Body).Where(body => IsMember((uid, pack), body)));

        if (TryComp<WGPackmateComponent>(uid, out var mate))
            friends.UnionWith(mate.Packs.Keys.Where(other => IsMember(other, uid)));

        return friends;
    }

    /// <summary>The player a body belongs to, there or not.</summary>
    private NetUserId? UserOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    /// <summary>Whether a body goes by another name than its own, as it does with its face covered.</summary>
    private bool IsConcealed(EntityUid uid)
    {
        return Identity.Name(uid, EntityManager) != Name(uid);
    }

    /// <summary>
    /// The pack is kept with verbs on oneself. One on another body would tell who is behind a mask, so all of them get
    /// the same question.
    /// </summary>
    private void OnPackVerbs(Entity<WGPackComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (target == args.User)
        {
            Prune(ent);
            args.Verbs.Add(new InnateVerb
            {
                Act = () => ShowPack(ent),
                Text = Loc.GetString("wg-canine-pack-verb-show"),
                Icon = VerbIcon,
            });

            foreach (var (user, member) in ent.Comp.Members)
            {
                args.Verbs.Add(new InnateVerb
                {
                    Act = () => LetGo(ent, user),
                    Text = Loc.GetString("wg-canine-pack-verb-drop", ("name", member.Name)),
                    Icon = VerbIcon,
                });
            }

            return;
        }

        if (!args.CanInteract || !args.CanAccess || !HasComp<HumanoidAppearanceComponent>(target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryAsk(ent, target),
            Text = Loc.GetString("wg-canine-pack-verb-ask"),
            Message = Loc.GetString("wg-canine-pack-verb-ask-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Someone can always leave, hurt or bound as they may be.</summary>
    private void OnMateVerbs(Entity<WGPackmateComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (args.Target != args.User)
            return;

        foreach (var (pack, name) in ent.Comp.Packs)
        {
            if (!IsMember(pack, ent))
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Act = () => Leave(ent, pack),
                Text = Loc.GetString("wg-canine-pack-verb-leave", ("name", name)),
                Icon = VerbIcon,
            });
        }
    }

    /// <summary>
    /// Asks someone into the pack. Whoever has their face covered gets the same answer whether they are in it already,
    /// have been asked or can't answer, so that asking never tells who is behind a mask.
    /// </summary>
    public bool TryAsk(Entity<WGPackComponent> ent, EntityUid target)
    {
        if (!_mouth.CanAct(ent))
            return false;

        Prune(ent);
        var concealed = IsConcealed(target);
        var member = IsMember(ent.AsNullable(), target);
        if (ent.Comp.Members.Count >= ent.Comp.MaxMembers && (concealed || !member))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-full", ("max", ent.Comp.MaxMembers)), ent, ent);
            return false;
        }

        var asked = !member && _ask.TryAsk(ent, target, ent.Comp.Alert, ent.Comp.AskTime);
        var answer = asked || concealed ? "wg-canine-pack-ask-self" : member ? "wg-canine-pack-already" : "wg-canine-pack-asked";
        _popup.PopupEntity(Loc.GetString(answer, ("target", Identity.Entity(target, EntityManager))), ent, ent);
        if (asked)
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-ask-target", ("user", Identity.Entity(ent, EntityManager))), ent, target,
                PopupType.Medium);
        }

        return asked;
    }

    private void OnAccepted(Entity<WGPackComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert || UserOf(args.Asked) is not { } user)
            return;

        Prune(ent);
        if (ent.Comp.Members.Count >= ent.Comp.MaxMembers)
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-too-late"), args.Asked, args.Asked);
            return;
        }

        ent.Comp.Members[user] = new WGPackMember(args.Asked, Identity.Name(args.Asked, EntityManager));
        EnsureComp<WGPackmateComponent>(args.Asked).Packs[ent] = Identity.Name(ent, EntityManager);
        RefreshSense(ent);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-joined-self", ("target", Identity.Entity(args.Asked, EntityManager))), ent, ent, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-joined-target", ("user", Identity.Entity(ent, EntityManager))), args.Asked, args.Asked, PopupType.Medium);
    }

    private void ShowPack(Entity<WGPackComponent> ent)
    {
        Prune(ent);
        var names = string.Join(", ", ent.Comp.Members.Values.Select(member => member.Name));
        _popup.PopupEntity(names.Length == 0
            ? Loc.GetString("wg-canine-pack-none")
            : Loc.GetString("wg-canine-pack-list", ("names", names)), ent, ent);
    }

    private void LetGo(Entity<WGPackComponent> ent, NetUserId user)
    {
        if (!ent.Comp.Members.TryGetValue(user, out var member))
            return;

        var known = IsMember(ent.AsNullable(), member.Body)
            ? CompOrNull<WGPackmateComponent>(member.Body)?.Packs.GetValueOrDefault(ent.Owner)
            : null;
        Remove(ent, user);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-dropped-self", ("name", member.Name)), ent, ent);
        if (known != null)
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-dropped-target", ("name", known)), member.Body, member.Body);
    }

    private void Leave(Entity<WGPackmateComponent> ent, EntityUid pack)
    {
        if (!IsMember(pack, ent) || UserOf(ent) is not { } user || !TryComp<WGPackComponent>(pack, out var comp))
            return;

        var known = ent.Comp.Packs.GetValueOrDefault(pack) ?? string.Empty;
        var name = comp.Members[user].Name;
        Remove((pack, comp), user);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-left-pack", ("name", name)), pack, pack);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-left-self", ("name", known)), ent, ent);
    }

    /// <summary>Takes a player out of the pack.</summary>
    public void Remove(Entity<WGPackComponent> ent, NetUserId user)
    {
        if (!ent.Comp.Members.Remove(user, out var member))
            return;

        Forget(ent, member.Body);
        RefreshSense(ent);
    }

    private void Forget(EntityUid pack, EntityUid body)
    {
        if (!TryComp<WGPackmateComponent>(body, out var mate))
            return;

        mate.Packs.Remove(pack);
        if (mate.Packs.Count == 0)
            RemComp<WGPackmateComponent>(body);
    }

    /// <summary>
    /// Lets go of those whose bodies are gone or belong to someone else now, and of everyone when another player has
    /// this body.
    /// </summary>
    private void Prune(Entity<WGPackComponent> ent)
    {
        var keeper = UserOf(ent);
        foreach (var (user, member) in ent.Comp.Members.ToArray())
        {
            if (keeper != ent.Comp.Keeper || TerminatingOrDeleted(member.Body) || UserOf(member.Body) != user)
                Remove(ent, user);
        }

        ent.Comp.Keeper = keeper;
    }

    private void RefreshSense(Entity<WGPackComponent> ent)
    {
        _downed.SetFriends(ent.Owner, ent.Comp.Members.ToDictionary(pair => pair.Value.Body, pair => pair.Key));
    }

    private void OnMindAdded(Entity<WGPackComponent> ent, ref MindAddedMessage args)
    {
        Prune(ent);
    }

    private void OnShutdown(Entity<WGPackComponent> ent, ref ComponentShutdown args)
    {
        foreach (var member in ent.Comp.Members.Values)
        {
            Forget(ent, member.Body);
        }
    }
}
