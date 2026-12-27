using Content.Server._NF.Radio;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Player;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class RadioSystem
{
    /// <summary>The shortband channel, the one a ship's name is given on.</summary>
    private const string WgShortbandChannel = "Traffic";

    /// <summary>
    /// Puts the ship's name before a player's name on a shortband call made aboard a player ship whose IFF shows (#521).
    /// NPCs, and anyone on a station, a POI or a ship running dark, go untagged.
    /// </summary>
    private void WgTagShipName(ref RadioTransformMessageEvent ev)
    {
        if (ev.Channel.ID != WgShortbandChannel
            || !HasComp<ActorComponent>(ev.MessageSource)
            || Transform(ev.MessageSource).GridUid is not { } grid
            || !TryComp<IFFComponent>(grid, out var iff)
            || (iff.Flags & IFFFlags.IsPlayerShuttle) == 0
            || (iff.Flags & (IFFFlags.Hide | IFFFlags.HideLabel)) != 0)
            return;

        ev.Name = Loc.GetString("wg-radio-ship-name", ("ship", Name(grid)), ("name", ev.Name));
    }
}
