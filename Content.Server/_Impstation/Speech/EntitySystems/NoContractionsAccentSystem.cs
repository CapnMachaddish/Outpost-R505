// WOLFGATE(Speech): ported from Impstation (AGPL-3.0)

using System.Text.RegularExpressions;
using Content.Server._Impstation.Speech.Components;
using Content.Server.Speech.EntitySystems;
using Content.Server.Speech; // the accent event is server-side here

namespace Content.Server._Impstation.Speech.EntitySystems;

public sealed partial class NoContractionsAccentComponentAccentSystem : EntitySystem
{
    [Dependency] private ReplacementAccentSystem _replacement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NoContractionsAccentComponent, AccentGetEvent>(OnAccent);
    }


    private void OnAccent(Entity<NoContractionsAccentComponent> entity, ref AccentGetEvent args)
    {
        args.Message = _replacement.ApplyReplacements(args.Message, "nocontractions");
    }
}
