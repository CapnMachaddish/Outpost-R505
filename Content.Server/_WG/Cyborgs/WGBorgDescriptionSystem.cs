using Content.Shared.CCVar;
using Content.Shared.DetailExaminable;
using Content.Shared.GameTicking;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Gives a cyborg that spawned into a job its player's cyborg description, which examining it shows as the
/// description of a humanoid is. A job cyborg spawns as its chassis, so the humanoid's own description never reaches it.
/// </summary>
public sealed partial class WGBorgDescriptionSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (args.Profile.CyborgDescription.Length == 0
            || !HasComp<BorgChassisComponent>(args.Mob)
            || !_cfg.GetCVar(CCVars.FlavorText))
        {
            return;
        }

        var description = EnsureComp<DetailExaminableComponent>(args.Mob);
        description.Content = args.Profile.CyborgDescription;
        Dirty(args.Mob, description);
    }
}
