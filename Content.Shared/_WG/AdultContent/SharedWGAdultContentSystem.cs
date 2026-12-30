using System.Diagnostics.CodeAnalysis;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.NameModifier.Components;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.AdultContent;

/// <summary>
/// Adult items, machines and glasses: plain for everyone, and what they really are for a viewer with Adult content on.
/// Uses the same switch and checks as anatomy (<see cref="GenitalConsentSystem"/>).
/// </summary>
/// <remarks>Abstract because EntitySystemManager runs a concrete base beside its subclass; each side has one subclass.</remarks>
public abstract partial class SharedWGAdultContentSystem : EntitySystem
{
    [Dependency] protected GenitalConsentSystem Consent = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAdultContentComponent, BeingEquippedAttemptEvent>(OnBeingEquipped);
        SubscribeLocalEvent<WGAdultContentComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
    }

    /// <summary>Whether the viewer may be shown what adult things really are, those that need a toggle of their own with it on.</summary>
    public virtual bool MaySee(EntityUid viewer, ProtoId<ConsentTogglePrototype>? toggle = null)
    {
        return Consent.ExaminerMayRead(viewer) && (toggle is not { } own || Consent.HasStrictConsent(viewer, own));
    }

    /// <summary>Whether this is an adult thing the viewer gets only the plain version of, so nothing may say what it is.</summary>
    public bool IsPlainTo(EntityUid uid, EntityUid viewer)
    {
        return TryComp<WGAdultContentComponent>(uid, out var content) && !MaySee(viewer, content.Toggle);
    }

    /// <summary>The real name of an adult thing for this viewer, or null when they get the plain one.</summary>
    public string? NameFor(Entity<WGAdultContentComponent?> ent, EntityUid viewer)
    {
        if (!TryGetLook(ent, viewer, out var look))
            return null;

        var name = Loc.GetString(look.Text);

        // Each keeps a label or any other addition to the plain name.
        if (look.Glass != null)
            return Name(ent).Replace(look.Glass, Loc.GetString("transformable-container-component-glass", ("reagent", name)));

        return TryComp<NameModifierComponent>(ent, out var modifier) && modifier.BaseName.Length > 0
            ? Name(ent).Replace(modifier.BaseName, name)
            : name;
    }

    /// <summary>The real description of an adult thing for this viewer, or null when they get the plain one.</summary>
    public string? DescriptionFor(Entity<WGAdultContentComponent?> ent, EntityUid viewer)
    {
        return TryGetLook(ent, viewer, out var look) ? Loc.GetString($"{look.Text}.desc") : null;
    }

    private bool TryGetLook(Entity<WGAdultContentComponent?> ent, EntityUid viewer, [NotNullWhen(true)] out WGAdultLook? look)
    {
        look = Resolve(ent, ref ent.Comp, false) && MaySee(viewer, ent.Comp.Toggle) ? ent.Comp.Look : null;
        return look != null;
    }

    /// <summary>
    /// Adult clothing goes only on a body whose player has Adult content on. The refusal says no more than that it can't
    /// be worn.
    /// </summary>
    private void OnBeingEquipped(Entity<WGAdultContentComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (args.Cancelled || (args.SlotFlags & SlotFlags.WITHOUT_POCKET) == 0 || Consent.CanAffect(args.EquipTarget))
            return;

        args.Reason = "wg-adult-content-cannot-wear";
        args.Cancel();
    }

    private void OnOpenAttempt(Entity<WGAdultContentComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || Consent.ExaminerMayRead(args.User))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("wg-adult-content-machine-refuses"), ent, args.User);
    }
}
