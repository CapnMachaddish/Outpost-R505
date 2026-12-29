using Content.Server._Lua.AmmoLoader;
using Content.Shared._Lua.AmmoLoader;
using Content.Shared._Mono.AmmoLoader;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.AmmoLoader;

/// <summary>
/// Keeps the counts in an open ammo loader window current while its turrets fire. Nothing is sent when nothing changed.
/// </summary>
public sealed partial class WGAmmoLoaderLiveSystem : EntitySystem
{
    [Dependency] private AmmoLoaderUiSystem _loader = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>Once a second, as an open health analyzer refreshes.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<AmmoLoaderComponent>();
        while (query.MoveNext(out var uid, out var loader))
        {
            if (_ui.IsUiOpen(uid, AmmoLoaderUiKey.Key))
                _loader.UpdateUi((uid, loader));
        }
    }
}
