using Content.Server.Chat.Managers;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.AiCores;
using Content.Shared.Damage;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.AiCores;

/// <summary>Tells an AI in chat that its core is being damaged, whether it is in the core or out in a cyborg.</summary>
public sealed partial class WGAiCoreAlarmSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBreakableAiCoreComponent, DamageChangedEvent>(OnDamaged);
    }

    private void OnDamaged(Entity<WGBreakableAiCoreComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased
            || args.DamageDelta == null
            || _timing.CurTime < ent.Comp.NextWarning
            || !_stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(ent.Owner, null), out var brain)
            || FindSession(brain) is not { } session)
        {
            return;
        }

        ent.Comp.NextWarning = _timing.CurTime + ent.Comp.WarningInterval;
        _chat.DispatchServerMessage(session, Loc.GetString("wg-ai-core-under-attack"));
    }

    private ICommonSession? FindSession(EntityUid brain)
    {
        if (TryComp<ActorComponent>(brain, out var actor))
            return actor.PlayerSession;

        // The connected cyborg is only the AI's while its controller still names this brain.
        return CompOrNull<StationAiHeldComponent>(brain)?.CurrentConnectedEntity is { } borg
               && CompOrNull<AiRemoteControllerComponent>(borg)?.AiHolder == brain
            ? CompOrNull<ActorComponent>(borg)?.PlayerSession
            : null;
    }
}
