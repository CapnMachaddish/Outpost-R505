using Content.Server.Shuttles.Components;
using Content.Shared._WG.ShipPa;
using Content.Shared.Database;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.ShipPa;

/// <summary>The ship's horn: one blast heard aboard and by whoever is near the hull. It needs no speakers.</summary>
public sealed partial class ShipAlertSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    private void OnHornRequest(Entity<ShuttleConsoleComponent> ent, ref ShipHornRequestMessage args)
    {
        if (GetConsoleGrid(ent) is not { } grid)
            return;

        var alert = EnsureComp<ShipAlertComponent>(grid);
        if (_timing.CurTime < alert.NextHorn && !IsAdmin(args.Actor))
        {
            var seconds = (int) Math.Ceiling((alert.NextHorn - _timing.CurTime).TotalSeconds);
            _popup.PopupEntity(Loc.GetString("ship-horn-cooldown", ("seconds", seconds)), ent, args.Actor);
            return;
        }

        SoundHorn(grid);
        _adminLogger.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.Actor):player} sounded the horn of {ToPrettyString(grid):grid}");
    }

    /// <summary>Sounds a ship's horn and starts its cooldown. Only players in earshot are sent the sound.</summary>
    public void SoundHorn(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var hull))
            return;

        var alert = EnsureComp<ShipAlertComponent>(grid);
        alert.NextHorn = _timing.CurTime + alert.HornCooldown;

        // Full volume anywhere aboard, fading out past the hull.
        var radius = MathF.Max(1f, hull.LocalAABB.Size.Length() / 2f);
        var reach = radius + alert.HornRange;
        var heard = Filter.Empty().AddInRange(GetShipPosition(grid), reach);
        if (_audio.PlayEntity(alert.HornSound, heard, grid, true,
                alert.HornSound.Params.WithReferenceDistance(radius).WithMaxDistance(reach)) is not { } blast)
            return;

        blast.Component.Flags |= AudioFlags.GridAudio | AudioFlags.NoOcclusion;
        Dirty(blast.Entity, blast.Component);
    }
}
