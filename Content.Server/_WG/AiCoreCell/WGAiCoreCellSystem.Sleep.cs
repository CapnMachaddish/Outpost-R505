using Content.Server.Power.Components;
using Content.Server.Radio;
using Content.Server.Speech;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Power;

namespace Content.Server._WG.AiCoreCell;

public sealed partial class WGAiCoreCellSystem
{
    /// <summary>How many words of a sentence come out of a core without power.</summary>
    private const int WordsAsleep = 5;

    private void InitializeSleep()
    {
        SubscribeLocalEvent<WGAiCoreCellComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<WGAiAsleepComponent, AccentGetEvent>(OnSpeak);
        SubscribeLocalEvent<WGAiAsleepComponent, RadioSendAttemptEvent>(OnRadioSend);
        SubscribeLocalEvent<WGAiAsleepComponent, RadioReceiveAttemptEvent>(OnRadioReceive);
    }

    private void OnPowerChanged(Entity<WGAiCoreCellComponent> ent, ref PowerChangedEvent args)
    {
        if (AiOf(ent) is not { } ai || args.Powered != HasComp<WGAiAsleepComponent>(ai))
            return;

        if (args.Powered)
        {
            RemComp<WGAiAsleepComponent>(ai);
            Tell(ent, Loc.GetString("wg-ai-core-awake"));
        }
        else
        {
            EnsureComp<WGAiAsleepComponent>(ai);
            Tell(ent, Loc.GetString(_stationAi.WGBodyOf(ai) == ai ? "wg-ai-core-asleep" : "wg-ai-core-asleep-away"), true);
        }

        _stationAi.WGSetNearView(ai);
    }

    /// <summary>An AI put into a core that has run out sleeps at once. A new core is only waiting for its first look.</summary>
    private void OnAiIn(Entity<WGAiCoreCellComponent> ent)
    {
        if (AiOf(ent) is not { } ai)
            return;

        GiveBolts(ai, ent);
        if (!ent.Comp.Started || !TryComp<ApcPowerReceiverComponent>(ent, out var power))
            return;

        if (power.PowerDisabled || power is { NeedsPower: true, Powered: false })
            EnsureComp<WGAiAsleepComponent>(ai);

        _stationAi.WGSetNearView(ai);
    }

    private void OnAiOut(EntityUid ai)
    {
        if (TerminatingOrDeleted(ai))
            return;

        RemComp<WGAiAsleepComponent>(ai);
        RemComp<WGAiCoreBoltsUserComponent>(ai);
        _alerts.ClearAlertCategory(ai, AlertCategory);
        _stationAi.WGSetNearView(ai);
    }

    private void OnSpeak(Entity<WGAiAsleepComponent> ent, ref AccentGetEvent args)
    {
        var words = args.Message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > WordsAsleep)
            args.Message = string.Join(' ', words, 0, WordsAsleep) + "...";
    }

    private void OnRadioSend(Entity<WGAiAsleepComponent> ent, ref RadioSendAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnRadioReceive(Entity<WGAiAsleepComponent> ent, ref RadioReceiveAttemptEvent args)
    {
        args.Cancelled = true;
    }
}
