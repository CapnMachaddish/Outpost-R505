using Content.Shared.Popups;

namespace Content.Shared._FarHorizons.Power.Generation.FissionGenerator;

public abstract partial class SharedTurbineSystem
{
    /// <summary>
    /// Puts a torn-apart turbine back together with half its blades and its flow shut. Left open on one blade, it spun
    /// up at once on gas the reactor had gone on heating, and tore itself apart again.
    /// </summary>
    private void WgMendRuined(Entity<TurbineComponent> ent, EntityUid user)
    {
        ent.Comp.BladeHealth = Math.Max(Math.Max(ent.Comp.BladeHealth, ent.Comp.BladeHealthMax / 2), 1);
        ent.Comp.FlowRate = 0f;
        Dirty(ent);
        _popupSystem.PopupEntity(Loc.GetString("wg-turbine-mended-shut", ("turbine", ent.Owner)), ent, user, PopupType.Medium);
    }
}
