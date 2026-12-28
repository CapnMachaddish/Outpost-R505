using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Examine;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;

namespace Content.Server._WG.Headshot;

/// <summary>
/// Shows an AI's headshot on its core and on the cyborg it is out in. The headshot itself stays on the brain, which nobody can
/// examine.
/// </summary>
public sealed partial class HeadshotSystem
{
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    private void InitializeAi()
    {
        SubscribeLocalEvent<StationAiCoreComponent, ExaminedEvent>(OnCoreExamined);
        SubscribeLocalEvent<AiRemoteControllerComponent, ExaminedEvent>(OnShellExamined);
        // The core component's own verb event is taken by SharedStationAiSystem.
        SubscribeLocalEvent<StationAiHolderComponent, GetVerbsEvent<Verb>>(OnCoreVerbs);
        SubscribeLocalEvent<AiRemoteControllerComponent, GetVerbsEvent<Verb>>(OnShellVerbs);
    }

    private void OnCoreExamined(Entity<StationAiCoreComponent> ent, ref ExaminedEvent args)
    {
        if (_stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(ent.Owner, ent.Comp), out var ai) && AiHeadshot(ai) is { } headshot)
            Show(ent, headshot, args);
    }

    private void OnShellExamined(Entity<AiRemoteControllerComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.AiHolder is { } ai && AiHeadshot(ai) is { } headshot)
            Show(ent, headshot, args);
    }

    /// <summary>The headshot of an AI, while the player it belongs to is that AI. The brain keeps it when somebody else takes over.</summary>
    private HeadshotComponent? AiHeadshot(EntityUid ai)
    {
        return TryComp<HeadshotComponent>(ai, out var headshot)
               && headshot.Player is { } player
               && _minds.TryGetMind(_stationAi.WGBodyOf(ai), out _, out var mind)
               && mind.UserId == player
            ? headshot
            : null;
    }

    private void OnCoreVerbs(Entity<StationAiHolderComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (HasComp<StationAiCoreComponent>(ent) && _stationAi.TryGetHeld((ent.Owner, ent.Comp), out var ai) && TryComp<HeadshotComponent>(ai, out var headshot))
            AddRemoveVerb((ai, headshot), args);
    }

    private void OnShellVerbs(Entity<AiRemoteControllerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (ent.Comp.AiHolder is { } ai && TryComp<HeadshotComponent>(ai, out var headshot))
            AddRemoveVerb((ai, headshot), args);
    }
}
