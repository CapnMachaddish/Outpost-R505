using Content.Server.Administration.Logs;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>
/// Kitbashing: tools rigged out of rubbish, and two tools lashed into one. Whatever goes into either stays inside it, and
/// anyone can take it apart to get that back.
/// </summary>
public sealed partial class WGKitbashSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGGoblinBodySystem _body = default!;
    [Dependency] private WGLashedToolSystem _lashed = default!;
    [Dependency] private WGScrapSystem _scraps = default!;
    [Dependency] private WGToolQuirkSystem _quirks = default!;

    /// <summary>How long it takes anyone to take a kitbashed tool apart.</summary>
    private static readonly TimeSpan ApartTime = TimeSpan.FromSeconds(3);

    private static readonly SpriteSpecifier ApartIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/xmark.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGKitbasherComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        InitializeRigging();
        InitializeLashing();
        InitializeWear();
    }

    private void OnGetVerbs(Entity<WGKitbasherComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;

        if (_scraps.IsRubbish(args.Target))
            AddRigVerbs(ent, args);

        if (args.Using is { } held && held != args.Target && HasComp<ToolComponent>(held) && HasComp<ToolComponent>(args.Target))
            AddLashVerb(ent, held, args);
    }

    private bool Refuse(EntityUid user, string? refusal, EntityUid? item = null)
    {
        if (refusal == null)
            return false;

        _popup.PopupEntity(Loc.GetString(refusal, ("item", item ?? user)), user, user);
        return true;
    }

    /// <summary>Has a goblin work on something with both hands for a while.</summary>
    private bool StartWork(EntityUid user, TimeSpan time, DoAfterEvent work, EntityUid target, EntityUid? used = null)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, time, work, user, target, used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void AddApartVerb(EntityUid tool, GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-kitbash-verb-apart"),
            Icon = ApartIcon,
            Act = () => TryStartApart(tool, user),
        });
    }

    /// <summary>Has anyone with free hands take a rigged or lashed tool apart.</summary>
    public bool TryStartApart(EntityUid tool, EntityUid user)
    {
        if (Refuse(user, _body.Refusal(user)))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ApartTime, new WGTakeApartDoAfterEvent(), tool, tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    /// <summary>Turns something out of a kitbashed tool, into the hands of whoever took it apart if they have one free.</summary>
    private void TurnOut(EntityUid tool, EntityUid item, BaseContainer container, EntityUid? user)
    {
        _containers.Remove(item, container, force: true, destination: _transform.GetMoverCoordinates(tool));
        if (user != null)
            _hands.PickupOrDrop(user, item);
    }

    /// <summary>Frees the hand that held a tool which is about to be gone.</summary>
    private void LetGo(EntityUid tool, EntityUid? user)
    {
        if (user is { } holder && _hands.IsHolding(holder, tool))
            _hands.TryDrop(holder, tool, checkActionBlocker: false);
    }
}
