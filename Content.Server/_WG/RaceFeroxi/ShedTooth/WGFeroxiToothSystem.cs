using Content.Server.Stack;
using Content.Shared._WG.RaceFeroxi;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFeroxi.ShedTooth;

/// <summary>
/// What can be done with a shed tooth: the one it came from can scratch their own name in, once and with nothing else, and
/// anyone can string it on a cord to wear. As a lure it belongs to the Fishing module.
/// </summary>
public sealed partial class WGFeroxiToothSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private WGShedToothSystem _shed = default!;

    /// <summary>The stacks that make a cord, one piece each time.</summary>
    private static readonly HashSet<string> Cords = new() { "Cloth", "Durathread", "Cotton", "Cable", "CableMV", "CableHV" };

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFeroxiToothComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGFeroxiToothComponent, InteractUsingEvent>(OnUsed);
        SubscribeLocalEvent<WGFeroxiToothComponent, WGStringToothDoAfterEvent>(OnStrung);
        SubscribeLocalEvent<WGFeroxiToothComponent, ExaminedEvent>(OnExamined);
    }

    private void OnGetVerbs(Entity<WGFeroxiToothComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !CanMark(ent, args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-shed-tooth-mark-verb"),
            Message = Loc.GetString("wg-shed-tooth-mark-verb-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/pen-nib.svg.192dpi.png")),
            Act = () => TryMark(ent, user),
        });
    }

    /// <summary>Whether someone holds a tooth of their own that has no name on it yet.</summary>
    private bool CanMark(Entity<WGFeroxiToothComponent> ent, EntityUid user)
    {
        return ent.Comp.Giver == null && ent.Comp.Donor == user && ent.Comp.DonorUser == _shed.UserOf(user) && _hands.IsHolding(user, ent.Owner);
    }

    /// <summary>Puts the giver's own name on the tooth, as their character is called and not as they pass themselves off.</summary>
    public bool TryMark(Entity<WGFeroxiToothComponent> ent, EntityUid user)
    {
        if (TerminatingOrDeleted(ent) || !CanMark(ent, user))
            return false;

        ent.Comp.Giver = Name(user);
        _popup.PopupEntity(Loc.GetString("wg-shed-tooth-marked"), ent, user);
        return true;
    }

    private void OnUsed(Entity<WGFeroxiToothComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Necklace == null || !IsCord(args.Used))
            return;

        args.Handled = true;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.StringTime, new WGStringToothDoAfterEvent(), ent, target: ent, used: args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnStrung(Entity<WGFeroxiToothComponent> ent, ref WGStringToothDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Necklace is not { } proto || args.Used is not { } cord || !IsCord(cord)
            || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        if (!_stack.Use(cord, 1))
            return;

        var necklace = SpawnAtPosition(proto, Transform(args.User).Coordinates);
        if (TryComp<WGFeroxiToothComponent>(necklace, out var comp))
        {
            comp.Giver = ent.Comp.Giver;
            comp.Donor = ent.Comp.Donor;
            comp.DonorUser = ent.Comp.DonorUser;
        }

        QueueDel(ent);
        _hands.PickupOrDrop(args.User, necklace);
        _popup.PopupEntity(Loc.GetString("wg-shed-tooth-strung"), args.User, args.User);
    }

    private void OnExamined(Entity<WGFeroxiToothComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ent.Comp.Giver is { } giver)
            args.PushMarkup(Loc.GetString("wg-shed-tooth-examine", ("giver", FormattedMessage.EscapeText(giver))));
    }

    private bool IsCord(EntityUid uid)
    {
        return TryComp<StackComponent>(uid, out var stack) && Cords.Contains(stack.StackTypeId);
    }
}
