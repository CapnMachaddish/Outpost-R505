using Content.Server._WG.Planets;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.Planets;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._WG.Rests;

/// <summary>
/// A survey logger records a pocket it is kept in and a pocket world it is kept on the ground of, and sells for what it
/// holds. Each is recorded once a round.
/// </summary>
[RegisterComponent]
public sealed partial class WGSurveyLoggerComponent : Component
{
    /// <summary>Pockets it has recorded.</summary>
    [DataField]
    public int Surveys;

    /// <summary>Worlds it has recorded from their own ground.</summary>
    [DataField]
    public int Worlds;

    /// <summary>How long it must stay in a pocket to record it, in seconds.</summary>
    [DataField]
    public float SurveySeconds = 180f;

    /// <summary>How long it must stay on a world's ground to record the world, in seconds.</summary>
    [DataField]
    public float WorldSeconds = 120f;

    /// <summary>What each recorded pocket sells for.</summary>
    [DataField]
    public float PricePerSurvey = 200000f;

    /// <summary>What each recorded world sells for.</summary>
    [DataField]
    public float PricePerWorld = 150000f;

    /// <summary>The pocket or the world's ground it is recording, and the seconds it has spent there.</summary>
    [ViewVariables]
    public EntityUid? Working;

    [ViewVariables]
    public float Progress;
}

/// <summary>Survey loggers record the pockets and the worlds they are taken to, and sell for them.</summary>
public sealed partial class WGSurveyLoggerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);

    private readonly HashSet<EntityUid> _recorded = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _recorded.Clear());
        SubscribeLocalEvent<WGSurveyLoggerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSurveyLoggerComponent, PriceCalculationEvent>(OnPrice);
    }

    /// <summary>Whether a pocket, or a world's ground, has been recorded this round.</summary>
    public bool Recorded(EntityUid place)
    {
        return _recorded.Contains(place);
    }

    /// <summary>Whether a map is the ground of a world that lies in a pocket.</summary>
    public bool IsPocketWorld(EntityUid map)
    {
        return TryComp<WGPlanetLayerComponent>(map, out var layer) && TryGetEntity(layer.Network, out var network)
            && TryComp<WGPlanetNetworkComponent>(network, out var net) && net.GroundMap == map
            && net.Planet is { } body && Transform(body).MapUid is { } system && HasComp<WGPocketComponent>(system);
    }

    private void OnExamined(Entity<WGSurveyLoggerComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-survey-logger-examine", ("surveys", ent.Comp.Surveys)));
        if (ent.Comp.Worlds > 0)
            args.PushMarkup(Loc.GetString("wg-survey-logger-examine-worlds", ("worlds", ent.Comp.Worlds)));

        if (Transform(ent).MapUid is not { } map)
            return;

        var world = IsPocketWorld(map);
        if (!world && !HasComp<WGPocketComponent>(map))
            return;

        if (_recorded.Contains(map))
            args.PushMarkup(Loc.GetString(world ? "wg-survey-logger-known-world" : "wg-survey-logger-known"));
        else if (ent.Comp.Working == map)
            args.PushMarkup(Loc.GetString(world ? "wg-survey-logger-working-world" : "wg-survey-logger-working",
                ("percent", (int) (100f * Math.Clamp(ent.Comp.Progress / (world ? ent.Comp.WorldSeconds : ent.Comp.SurveySeconds), 0f, 1f)))));
    }

    private void OnPrice(Entity<WGSurveyLoggerComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price += Worth(ent.Comp);
    }

    /// <summary>What a logger's records sell for.</summary>
    public float Worth(WGSurveyLoggerComponent logger)
    {
        return logger.Surveys * logger.PricePerSurvey + logger.Worlds * logger.PricePerWorld;
    }

    /// <summary>Empties a logger of its records and says what they were worth: for whoever buys them off it where it stands.</summary>
    public int Cash(Entity<WGSurveyLoggerComponent> logger)
    {
        var worth = (int) Worth(logger.Comp);
        logger.Comp.Surveys = 0;
        logger.Comp.Worlds = 0;
        return worth;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Tick;
        var loggers = EntityQueryEnumerator<WGSurveyLoggerComponent, TransformComponent>();
        while (loggers.MoveNext(out var uid, out var logger, out var xform))
        {
            // Only somewhere nobody has recorded yet; anywhere else it forgets what it was working on.
            var world = xform.MapUid is { } here && IsPocketWorld(here);
            if (xform.MapUid is not { } map || !world && !HasComp<WGPocketComponent>(map) || _recorded.Contains(map))
            {
                logger.Working = null;
                logger.Progress = 0f;
                continue;
            }

            if (logger.Working != map)
            {
                logger.Working = map;
                logger.Progress = 0f;
            }

            logger.Progress += (float) Tick.TotalSeconds;
            if (logger.Progress < (world ? logger.WorldSeconds : logger.SurveySeconds))
                continue;

            if (world)
                logger.Worlds++;
            else
                logger.Surveys++;

            logger.Working = null;
            logger.Progress = 0f;
            _recorded.Add(map);
            _popup.PopupEntity(Loc.GetString(world ? "wg-survey-logger-done-world" : "wg-survey-logger-done"), uid, PopupType.Medium);
        }
    }
}
