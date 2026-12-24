using Content.Shared.Mobs.Components;

namespace Content.Server._WG.Cooking;

public sealed partial class WGMealSystem
{
    /// <summary>
    /// The comfort of a shared meal for someone who ate from a kill together with others: as much as any shared meal gives, up
    /// to the same limit and with the same wait before the next one counts.
    /// </summary>
    public void ShareKill(EntityUid eater)
    {
        if (!HasComp<MobStateComponent>(eater) || _mobs.IsDead(eater))
            return;

        var comfort = EnsureComp<WGComfortComponent>(eater);
        if (SharedLately(comfort, _timing.CurTime))
            return;

        comfort.LastShared = _timing.CurTime;
        AddComfort(eater, SharedMealComfort);
        _popup.PopupEntity(Loc.GetString("wg-comfort-shared"), eater, eater);
    }
}
