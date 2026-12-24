using Content.Server.PowerCell;
using Content.Shared._WG.Photography;
using Content.Shared._WG.WindowAccess;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;

namespace Content.Server._WG.Photography;

/// <summary>Stored photos of station AIs and cyborg cameras: adding, printing and forgetting them.</summary>
public sealed partial class PhotoGallerySystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PhotoSystem _photo = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WGWindowAccessSystem _access = default!;

    /// <summary>Farthest a printed photo lands from the printer, in tiles.</summary>
    private const float PrintScatter = 0.3f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PhotoGalleryComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<PhotoGalleryComponent, PhotoGalleryActionEvent>(OnGalleryAction);
        SubscribeLocalEvent<PhotoGalleryComponent, PhotoGalleryPrintMessage>(OnPrint);
        SubscribeLocalEvent<PhotoGalleryComponent, PhotoGalleryDeleteMessage>(OnDelete);
    }

    /// <summary>Keeps a new photo, dropping the oldest when the gallery is full.</summary>
    public void Add(EntityUid gallery, EntityUid user, PhotoGalleryEntry entry)
    {
        if (!TryComp<PhotoGalleryComponent>(gallery, out var comp))
            return;

        entry.Name = Loc.GetString("wg-photo-gallery-entry-name",
            ("number", comp.NextNumber++), ("user", user));
        comp.Photos.Add(entry);
        while (comp.Photos.Count > comp.Capacity)
        {
            comp.Photos.RemoveAt(0);
        }

        Dirty(gallery, comp);
        _popup.PopupEntity(Loc.GetString("wg-photo-gallery-recorded"), user, user);
    }

    private void OnGalleryAction(Entity<PhotoGalleryComponent> ent, ref PhotoGalleryActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_ui.HasUi(ent.Owner, PhotoUiKey.Gallery))
            _ui.SetUi(ent.Owner, PhotoUiKey.Gallery, new InterfaceData("PhotoGalleryBoundUserInterface"));

        _ui.TryOpenUi(ent.Owner, PhotoUiKey.Gallery, args.Performer);
    }

    private void OnOpened(Entity<PhotoGalleryComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is PhotoUiKey.Gallery)
            _access.Admit(ent, args.UiKey, args.Actor, MayUse(ent, args.Actor));
    }

    /// <summary>A gallery is its AI's own, or belongs to whoever holds the camera it is in.</summary>
    private bool MayUse(EntityUid gallery, EntityUid user)
    {
        return user == gallery || _hands.IsHolding(user, gallery);
    }

    private void OnPrint(Entity<PhotoGalleryComponent> ent, ref PhotoGalleryPrintMessage args)
    {
        if (!MayUse(ent, args.Actor))
            return;

        if (ent.Comp.PrintCharge is not { } charge || args.Index < 0 || args.Index >= ent.Comp.Photos.Count)
            return;

        var user = args.Actor;
        if (!_powerCell.TryUseCharge(user, charge, user: user))
        {
            _popup.PopupEntity(Loc.GetString("wg-photo-gallery-no-charge"), user, user);
            return;
        }

        var coords = _transform.GetMoverCoordinates(user)
            .Offset(_random.NextVector2(PrintScatter));
        _photo.SpawnPhoto(ent.Comp.Photos[args.Index], coords);
        _audio.PlayPvs(ent.Comp.PrintSound, user);
        _popup.PopupEntity(Loc.GetString("wg-photo-gallery-printed", ("user", user)), user);
    }

    private void OnDelete(Entity<PhotoGalleryComponent> ent, ref PhotoGalleryDeleteMessage args)
    {
        if (!MayUse(ent, args.Actor) || args.Index < 0 || args.Index >= ent.Comp.Photos.Count)
            return;

        ent.Comp.Photos.RemoveAt(args.Index);
        Dirty(ent);
    }
}
