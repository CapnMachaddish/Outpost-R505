using Content.Shared.Actions;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Shared._WG.TennisBall;

/// <summary>Gives a worn chew toy's wearer the chew action, and lets anyone holding it pick its sound.</summary>
public sealed partial class WGChewToySystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChewToyComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<WGChewToyComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGChewToyComponent, ExaminedEvent>(OnExamined);
    }

    private void OnGetActions(Entity<WGChewToyComponent> ent, ref GetItemActionsEvent args)
    {
        if (!TryComp<ClothingComponent>(ent, out var clothing) || args.SlotFlags is not { } slot
            || (clothing.Slots & slot) == 0)
            return;

        args.AddAction(ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnGetVerbs(Entity<WGChewToyComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-chew-toy-sound-verb", ("sound", SoundName(!ent.Comp.Squeak))),
            Act = () => ToggleSound(ent, user),
        });
    }

    /// <summary>Switches the toy between squeaking and crunching.</summary>
    public void ToggleSound(Entity<WGChewToyComponent> ent, EntityUid? user = null)
    {
        ent.Comp.Squeak = !ent.Comp.Squeak;
        Dirty(ent);
        if (user is { } u)
            _popup.PopupClient(Loc.GetString("wg-chew-toy-sound-set", ("sound", SoundName(ent.Comp.Squeak))), ent, u);
    }

    private void OnExamined(Entity<WGChewToyComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-chew-toy-examine", ("sound", SoundName(ent.Comp.Squeak))));
    }

    private string SoundName(bool squeak)
    {
        return Loc.GetString(squeak ? "wg-chew-toy-sound-squeak" : "wg-chew-toy-sound-chew");
    }
}
