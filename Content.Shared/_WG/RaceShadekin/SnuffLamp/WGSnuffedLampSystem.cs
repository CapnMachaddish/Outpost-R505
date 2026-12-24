using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Popups;

namespace Content.Shared._WG.RaceShadekin.SnuffLamp;

/// <summary>Lets anyone bring a snuffed lamp back with a touch, in place of unscrewing its bulb.</summary>
public sealed partial class WGSnuffedLampSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSnuffedLampComponent, InteractHandEvent>(OnTouched, before: new[] { typeof(SharedPoweredLightSystem) });
        SubscribeLocalEvent<WGSnuffedLampComponent, ExaminedEvent>(OnExamined);
    }

    private void OnTouched(Entity<WGSnuffedLampComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        // The server lights it on its next tick, after everything else that reads this touch: a lit lamp burns the hand.
        ent.Comp.Until = TimeSpan.Zero;
        args.Handled = true;
        _popup.PopupClient(Loc.GetString("wg-snuff-lamp-relight"), ent, args.User);
    }

    private void OnExamined(Entity<WGSnuffedLampComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-snuff-lamp-examine"));
    }
}
