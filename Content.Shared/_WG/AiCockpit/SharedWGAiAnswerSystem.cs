using Content.Shared.Silicons.StationAi;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.AiCockpit;

/// <summary>Answers an AI's click that does nothing. The server knows why, and the client writes it above the thing.</summary>
public abstract partial class SharedWGAiAnswerSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] protected SharedStationAiSystem StationAi = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationAiHeldComponent, WGAiClickedEvent>(OnClicked);
    }

    private void OnClicked(Entity<StationAiHeldComponent> ent, ref WGAiClickedEvent args)
    {
        if (!_cfg.GetCVar(AiCockpitCVars.Answers) || args.Target == ent.Owner)
            return;

        StationAi.WGClicked(ent, Answer(ent, args.Target));
    }

    /// <summary>Tells an AI's player why a click does nothing. False if nothing was sent.</summary>
    protected virtual bool Answer(EntityUid ai, EntityUid target) => false;
}
