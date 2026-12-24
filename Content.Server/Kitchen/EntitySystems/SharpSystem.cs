using Content.Server.Body.Systems;
using Content.Server.Kitchen.Components;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Kitchen;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.Containers;
using Robust.Server.GameObjects;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Kitchen.EntitySystems;

public sealed partial class SharpSystem : EntitySystem
{
    [Dependency] private BodySystem _bodySystem = default!;
    [Dependency] private SharedDestructibleSystem _destructibleSystem = default!;
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    [Dependency] private ContainerSystem _containerSystem = default!;
    [Dependency] private MobStateSystem _mobStateSystem = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IRobustRandom _robustRandom = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SharpComponent, AfterInteractEvent>(OnAfterInteract, before: [typeof(UtensilSystem)]);
        SubscribeLocalEvent<SharpComponent, SharpDoAfterEvent>(OnDoAfter);

        SubscribeLocalEvent<ButcherableComponent, GetVerbsEvent<InteractionVerb>>(OnGetInteractionVerbs);
    }

    private void OnAfterInteract(EntityUid uid, SharpComponent component, AfterInteractEvent args)
    {
        if (args.Handled || args.Target is null || !args.CanReach)
            return;

        if (TryStartButcherDoafter(uid, args.Target.Value, args.User))
            args.Handled = true;
    }

    private bool TryStartButcherDoafter(EntityUid knife, EntityUid target, EntityUid user)
    {
        if (!TryComp<ButcherableComponent>(target, out var butcher))
            return false;

        if (!TryComp<SharpComponent>(knife, out var sharp))
            return false;

        if (TryComp<MobStateComponent>(target, out var mobState) && !_mobStateSystem.IsDead(target, mobState))
            return false;

        if (butcher.Type != ButcheringType.Knife && target != user)
        {
            _popupSystem.PopupEntity(Loc.GetString("butcherable-different-tool", ("target", target)), knife, user);
            return false;
        }

        if (!sharp.Butchering.Add(target))
            return false;

        // if the user isn't the entity with the sharp component,
        // they will need to be holding something with their hands, so we set needHand to true
        // so that the doafter can be interrupted if they drop the item in their hands
        var needHand = user != knife;

        var doAfter =
            new DoAfterArgs(EntityManager, user, sharp.ButcherDelayModifier * butcher.ButcherDelay, new SharpDoAfterEvent(), knife, target: target, used: knife)
            {
                BreakOnDamage = true,
                BreakOnMove = true,
                NeedHand = needHand,
            };
        _doAfterSystem.TryStartDoAfter(doAfter);
        return true;
    }

    private void OnDoAfter(EntityUid uid, SharpComponent component, DoAfterEvent args)
    {
        if (args.Handled || !TryComp<ButcherableComponent>(args.Args.Target, out var butcher))
            return;

        if (args.Cancelled)
        {
            component.Butchering.Remove(args.Args.Target.Value);
            return;
        }

        component.Butchering.Remove(args.Args.Target.Value);

        if (_containerSystem.IsEntityInContainer(args.Args.Target.Value))
        {
            args.Handled = true;
            return;
        }

        // WOLFGATE START: another knife finishing on the same target this tick already butchered it, so don't drop twice
        if (EntityManager.IsQueuedForDeletion(args.Args.Target.Value) || TerminatingOrDeleted(args.Args.Target.Value))
        {
            args.Handled = true;
            return;
        }
        // WOLFGATE END

        // WOLFGATE(RaceFelionoid) START: a method of its own, as bare claws butcher the same way
        Butcher(uid, args.Args.Target.Value, args.Args.User, butcher);
        args.Handled = true;
    }

    /// <summary>
    /// Takes a carcass apart into its cuts and returns them. For bare claws the user is the knife too.
    /// </summary>
    public List<EntityUid> Butcher(EntityUid knife, EntityUid target, EntityUid user, ButcherableComponent butcher, bool bareClaws = false)
    {
        // WOLFGATE END
        var spawnEntities = EntitySpawnCollection.GetSpawns(butcher.SpawnedEntities, _robustRandom);
        var coords = _transform.GetMapCoordinates(target);
        EntityUid popupEnt = default!;
        var wgSpawned = new List<EntityUid>(); // WOLFGATE(Hunting): collect the cuts for hunting to grade
        foreach (var proto in spawnEntities)
        {
            // distribute the spawned items randomly in a small radius around the origin
            popupEnt = Spawn(proto, coords.Offset(_robustRandom.NextVector2(0.25f)));
            wgSpawned.Add(popupEnt); // WOLFGATE(Hunting): collect the cuts for hunting to grade
        }

        // WOLFGATE(Hunting) START: let hunting grade the cuts by how clean the kill was, before the carcass goes
        var wgButchered = new Content.Server._WG.Hunting.WGButcheredEvent(target, user, wgSpawned);
        RaiseLocalEvent(ref wgButchered);
        // WOLFGATE END

        var hasBody = TryComp<BodyComponent>(target, out var body);

        // only show a big popup when butchering living things.
        var popupType = PopupType.Small;
        if (hasBody)
            popupType = PopupType.LargeCaution;

        _popupSystem.PopupEntity(Loc.GetString(bareClaws ? "wg-felionoid-claw-done" : "butcherable-knife-butchered-success", ("target", target), ("knife", knife)), // WOLFGATE(RaceFelionoid): claws are no knife
            popupEnt, user, popupType);

        if (hasBody)
            _bodySystem.GibBody(target, body: body);

        _destructibleSystem.DestroyEntity(target);

        _adminLogger.Add(LogType.Gib,
            $"{EntityManager.ToPrettyString(user):user} " +
            $"has butchered {EntityManager.ToPrettyString(target):target} " +
            $"with {EntityManager.ToPrettyString(knife):knife}");

        return wgSpawned; // WOLFGATE(RaceFelionoid): the cuts, for sharing them
    }

    private void OnGetInteractionVerbs(EntityUid uid, ButcherableComponent component, GetVerbsEvent<InteractionVerb> args)
    {
        if (component.Type != ButcheringType.Knife || !args.CanAccess || !args.CanInteract)
            return;

        // if the user has no hands, don't show them the verb if they have no SharpComponent either
        if (!TryComp<SharpComponent>(args.User, out var userSharpComp) && args.Hands == null)
            return;

        var disabled = false;
        string? message = null;

        // if the user has hands
        // and the item they're holding doesn't have the SharpComponent
        // disable the verb
        if (!TryComp<SharpComponent>(args.Using, out var usingSharpComp) && args.Hands != null)
        {
            disabled = true;
            message = Loc.GetString("butcherable-need-knife",
                ("target", uid));
        }
        else if (_containerSystem.IsEntityInContainer(uid))
        {
            disabled = true;
            message = Loc.GetString("butcherable-not-in-container",
                ("target", uid));
        }
        else if (TryComp<MobStateComponent>(uid, out var state) && !_mobStateSystem.IsDead(uid, state))
        {
            disabled = true;
            message = Loc.GetString("butcherable-mob-isnt-dead");
        }

        // set the object doing the butchering to the item in the user's hands or to the user themselves
        // if either has the SharpComponent
        EntityUid sharpObject = default;
        if (usingSharpComp != null)
            sharpObject = args.Using!.Value;
        else if (userSharpComp != null)
            sharpObject = args.User;

        InteractionVerb verb = new()
        {
            Act = () =>
            {
                if (!disabled)
                    TryStartButcherDoafter(sharpObject, args.Target, args.User);
            },
            Message = message,
            Disabled = disabled,
            Icon = new SpriteSpecifier.Texture(new ("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Text = Loc.GetString("butcherable-verb-name"),
        };

        args.Verbs.Add(verb);
    }
}
