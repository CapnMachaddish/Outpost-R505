using Content.Shared._WG.Scents;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._WG.Scents;

/// <summary>Perfume: used in the hand it goes on its holder, used on somebody else it goes on them.</summary>
public sealed partial class WGPerfumeSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGBodyScentSystem _scents = default!;

    private static readonly SoundSpecifier SpraySound = new SoundPathSpecifier("/Audio/Effects/spray2.ogg");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPerfumeComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<WGPerfumeComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<WGPerfumeComponent, WGPerfumeDoAfterEvent>(OnSprayed);
        SubscribeLocalEvent<WGPerfumeComponent, ExaminedEvent>(OnExamined);
    }

    private void OnUse(Entity<WGPerfumeComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Start(ent, args.User, args.User);
    }

    private void OnInteract(Entity<WGPerfumeComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<WGBodyScentComponent>(target))
            return;

        args.Handled = true;
        Start(ent, args.User, target);
    }

    private void Start(Entity<WGPerfumeComponent> ent, EntityUid user, EntityUid target)
    {
        if (ent.Comp.Sprays <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-perfume-empty"), user, user);
            return;
        }

        if (_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new WGPerfumeDoAfterEvent(), ent, target, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }) && user != target)
            _popup.PopupEntity(Loc.GetString("wg-perfume-starts", ("user", Identity.Entity(user, EntityManager))), target, target);
    }

    private void OnSprayed(Entity<WGPerfumeComponent> ent, ref WGPerfumeDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || ent.Comp.Sprays <= 0)
            return;

        args.Handled = true;
        ent.Comp.Sprays--;
        _scents.Add(target, ent.Comp.Note, ent.Comp.Strength);
        _audio.PlayPvs(SpraySound, target, AudioParams.Default.WithVolume(-6f));
        _popup.PopupEntity(Loc.GetString("wg-perfume-sprayed"), target, target);
    }

    private void OnExamined(Entity<WGPerfumeComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-perfume-left", ("count", ent.Comp.Sprays)));
    }
}
