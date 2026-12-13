using Content.Shared._WG.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Client._WG.Weapons.Ranged.Systems;

/// <summary>
/// Redraws a gun's ammo counter when the server fired it without this client predicting the shot.
/// </summary>
public sealed class WGAmmoCounterRefreshSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAmmoCounterRefreshEvent>(OnRefresh);
    }

    private void OnRefresh(WGAmmoCounterRefreshEvent ev)
    {
        if (!TryGetEntity(ev.Gun, out var gun))
            return;

        var update = new UpdateClientAmmoEvent();
        RaiseLocalEvent(gun.Value, ref update);
    }
}
