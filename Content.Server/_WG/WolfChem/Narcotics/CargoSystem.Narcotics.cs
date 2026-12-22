using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.RoundEnd;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    [Dependency] private IConfigurationManager _wgNarcoticCfg = default!;
    [Dependency] private RoundEndSystem _wgRoundEnd = default!;
    [Dependency] private WGNarcoticGoodsSystem _wgNarcoticGoods = default!;

    private (EntityUid Console, GameTick Tick) _wgNarcoticRefusal;

    /// <summary>
    /// Whether a console turns this away because it, or anything packed inside it, holds narcotics: always on a grid with
    /// <see cref="WGRefusesNarcoticsComponent"/>, anywhere once the round is nearly over, when a warrant would cost the
    /// seller nothing. The buyer says so once per appraisal or sale.
    /// </summary>
    private bool WgRefusesNarcotics(EntityUid console, EntityUid grid, EntityUid ent)
    {
        var never = HasComp<WGRefusesNarcoticsComponent>(grid);
        if (!never && !WgNarcoticsClosed() || !WgHoldsNarcotics(ent))
            return false;

        if (_wgNarcoticRefusal != (console, _timing.CurTick))
        {
            _wgNarcoticRefusal = (console, _timing.CurTick);
            _popup.PopupEntity(Loc.GetString(never ? "wg-narcotics-buyer-refuses" : "wg-narcotics-buyer-closed"), console, PopupType.MediumCaution);
        }

        return true;
    }

    /// <summary>Whether the round is too near its end for anyone to buy narcotics.</summary>
    private bool WgNarcoticsClosed()
    {
        var closing = _wgNarcoticCfg.GetCVar(WGNarcoticsCVars.ClosingMinutes);
        return closing > 0f && _wgRoundEnd.WgTimeLeft() is { } left && left <= TimeSpan.FromMinutes(closing);
    }

    private bool WgHoldsNarcotics(EntityUid ent)
    {
        if (_wgNarcoticGoods.StreetValue(ent) > 0)
            return true;

        if (!TryComp<ContainerManagerComponent>(ent, out var containers))
            return false;

        var contents = new HashSet<EntityUid>();
        GatherContainedEntities(ent, containers, contents);
        foreach (var contained in contents)
        {
            if (_wgNarcoticGoods.StreetValue(contained) > 0)
                return true;
        }

        return false;
    }
}
