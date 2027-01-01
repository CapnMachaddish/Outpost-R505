using System.Linq;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Silicons.StationAi;

namespace Content.Server._WG.AiSight;

/// <summary>Closes what an AI has open on a machine that stops reporting. A cut wire is handled where wires are cut.</summary>
public sealed partial class WGAiSightSystem
{
    /// <summary>
    /// Without power a machine no camera shows is out of reach, so its windows close. The door menu closes either way, as it
    /// doesn't open without power.
    /// </summary>
    private void OnMachinePower(Entity<StationAiWhitelistComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered)
            return;

        var ais = EntityQueryEnumerator<StationAiHeldComponent, TransformComponent>();
        while (ais.MoveNext(out var ai, out _, out var xform))
        {
            if (xform.GridUid != Transform(ent).GridUid)
                continue;

            var open = _ui.GetActorUis(ai).Where(window => window.Entity == ent.Owner).ToArray();
            if (open.Length == 0)
                continue;

            var reach = new InRangeOverrideEvent(ai, ent);
            RaiseLocalEvent(ai, ref reach);
            foreach (var (_, key) in open)
            {
                if (!reach.InRange || key is AiUi)
                    _ui.CloseUi(ent.Owner, key, ai);
            }
        }
    }
}
