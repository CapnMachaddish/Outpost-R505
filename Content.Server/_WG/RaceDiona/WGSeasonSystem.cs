using System.Linq;
using Content.Server._WG.Fire;
using Content.Server.Body.Components;
using Content.Server.Humanoid;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Temperature;
using Content.Shared.Verbs;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Four seasons: a Diona turns its body toward the season it wants, and keeps it for a while. This does the turning, the
/// colours, and what a season does to the body itself. What spring and autumn give others is in <see cref="WGSeasonGiftSystem"/>.
/// </summary>
public sealed partial class WGSeasonSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGDionaBodySystem _body = default!;

    /// <summary>What a Diona can turn to. None is the body as it was made.</summary>
    private static readonly WGSeason[] Seasons = [WGSeason.None, WGSeason.Spring, WGSeason.Summer, WGSeason.Autumn, WGSeason.Winter];

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSeasonsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGSeasonsComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSeasonsComponent, WGTurnSeasonDoAfterEvent>(OnTurned);
        SubscribeLocalEvent<WGSeasonsComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSeasonsComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGSeasonsComponent, ModifyChangedTemperatureEvent>(OnTemperature);
        SubscribeLocalEvent<WGSeasonsComponent, WGFireStacksGainedEvent>(OnFireStacks);
        SubscribeLocalEvent<WGSeasonsComponent, WGNaturalMendAttemptEvent>(OnNaturalMend);
    }

    /// <summary>A clone starts with the season of the body it was made from, and everything that comes of it.</summary>
    private void OnStartup(Entity<WGSeasonsComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Sunlit = false;
        if (ent.Comp.Season != WGSeason.None)
            Apply(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSeasonsComponent>();
        while (query.MoveNext(out var uid, out var seasons))
        {
            if (seasons.Season != WGSeason.Summer || now < seasons.NextLook)
                continue;

            seasons.NextLook = now + seasons.Interval;
            Bask((uid, seasons));
        }
    }

    #region Turning

    private void OnGetVerbs(Entity<WGSeasonsComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract)
            return;

        var category = new VerbCategory("wg-diona-season-verbs", null);
        foreach (var season in Seasons)
        {
            if (season == ent.Comp.Season)
                continue;

            args.Verbs.Add(new Verb
            {
                Text = SeasonText("verb", season),
                Message = SeasonText("message", season),
                Category = category,
                Act = () => TryTurn(ent, season),
            });
        }
    }

    private string SeasonText(string kind, WGSeason season)
    {
        return Loc.GetString($"wg-diona-season-{kind}-{season.ToString().ToLowerInvariant()}");
    }

    /// <summary>Starts turning toward a season or back to none, or tells the Diona why it can't.</summary>
    public bool TryTurn(Entity<WGSeasonsComponent> ent, WGSeason season)
    {
        if (season == ent.Comp.Season || !_body.CanAct(ent))
            return false;

        var wait = ent.Comp.CanTurnAt - _timing.CurTime;
        if (wait > TimeSpan.Zero)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-season-wait", ("minutes", (int) Math.Ceiling(wait.TotalMinutes))), ent, ent);
            return false;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.TurnTime, new WGTurnSeasonDoAfterEvent(season), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
                CancelDuplicate = false,
            }))
            return false;

        _popup.PopupEntity(SeasonText("start", season), ent, ent);
        return true;
    }

    private void OnTurned(Entity<WGSeasonsComponent> ent, ref WGTurnSeasonDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        SetSeason(ent, args.Season);
        _popup.PopupEntity(Loc.GetString("wg-diona-season-turned", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
    }

    /// <summary>Puts a body in a season at once, and starts the time it has to keep it.</summary>
    public void SetSeason(Entity<WGSeasonsComponent> ent, WGSeason season)
    {
        TakeColoursOff(ent);
        ent.Comp.Season = season;
        ent.Comp.Sunlit = false;
        ent.Comp.CanTurnAt = _timing.CurTime + ent.Comp.KeepTime;
        ent.Comp.NextLook = _timing.CurTime;
        PutColoursOn(ent);
        Apply(ent);
    }

    private void OnRejuvenate(Entity<WGSeasonsComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.CanTurnAt = _timing.CurTime;
    }

    /// <summary>Gives the body what its season stands up to, and the pace of it.</summary>
    private void Apply(Entity<WGSeasonsComponent> ent)
    {
        Dirty(ent);
        if (TryComp<DamageableComponent>(ent, out var damageable))
        {
            // Something else may have changed what the body stands up to, such as an infection.
            if (damageable.DamageModifierSetId is { } now && (now == ent.Comp.OwnArmour || ent.Comp.Armour.ContainsValue(now)))
                _damageable.SetDamageModifierSetId(ent, ArmourFor(ent), damageable);
        }

        _speed.RefreshMovementSpeedModifiers(ent);
    }

    private string ArmourFor(WGSeasonsComponent seasons)
    {
        return seasons.Armour.TryGetValue(seasons.Season, out var set) ? set.Id : seasons.OwnArmour.Id;
    }

    #endregion

    #region Colours

    private void PutColoursOn(Entity<WGSeasonsComponent> ent)
    {
        if (!ent.Comp.Colours.TryGetValue(ent.Comp.Season, out var season) || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        ent.Comp.OwnSkin = humanoid.SkinColor;
        ent.Comp.WornSkin = Tint(humanoid.SkinColor);
        _humanoid.SetSkinColor(ent, ent.Comp.WornSkin.Value, sync: false, verify: false, humanoid);

        foreach (var (key, marking) in MarkingsOf(humanoid))
        {
            var own = marking.MarkingColors.ToList();
            var worn = own.Select(Tint).ToList();
            ent.Comp.OwnMarkings[key] = own;
            ent.Comp.WornMarkings[key] = worn;
            SetColours(marking, worn);
        }

        Dirty(ent, humanoid);
        return;

        Color Tint(Color own) => Color.InterpolateBetween(own, season.WithAlpha(own.A), ent.Comp.ColourShare);
    }

    /// <summary>Puts the body's own colours back wherever the season's are still there.</summary>
    private void TakeColoursOff(Entity<WGSeasonsComponent> ent)
    {
        if (TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
        {
            if (ent.Comp.OwnSkin is { } own && ent.Comp.WornSkin is { } worn && Same(humanoid.SkinColor, worn))
                _humanoid.SetSkinColor(ent, own, sync: false, verify: false, humanoid);

            foreach (var (key, marking) in MarkingsOf(humanoid))
            {
                if (ent.Comp.OwnMarkings.TryGetValue(key, out var ownColours) && ent.Comp.WornMarkings.TryGetValue(key, out var wornColours)
                    && ownColours.Count == marking.MarkingColors.Count && wornColours.Count == ownColours.Count
                    && marking.MarkingColors.Zip(wornColours).All(pair => Same(pair.First, pair.Second)))
                    SetColours(marking, ownColours);
            }

            Dirty(ent, humanoid);
        }

        ent.Comp.OwnSkin = null;
        ent.Comp.WornSkin = null;
        ent.Comp.OwnMarkings.Clear();
        ent.Comp.WornMarkings.Clear();
    }

    private static IEnumerable<(string Key, Marking Marking)> MarkingsOf(HumanoidAppearanceComponent humanoid)
    {
        foreach (var (category, markings) in humanoid.MarkingSet.Markings)
        {
            for (var i = 0; i < markings.Count; i++)
            {
                yield return ($"{category}:{i}:{markings[i].MarkingId}", markings[i]);
            }
        }
    }

    private static void SetColours(Marking marking, List<Color> colours)
    {
        for (var i = 0; i < colours.Count; i++)
        {
            marking.SetColor(i, colours[i]);
        }
    }

    private static bool Same(Color a, Color b)
    {
        return a.ToArgb() == b.ToArgb();
    }

    #endregion

    #region What a season does

    /// <summary>A summer body in bright light lives on it: food and water spent since the last look come back.</summary>
    private void Bask(Entity<WGSeasonsComponent> ent)
    {
        var sunlit = _mobState.IsAlive(ent) && _body.InBrightLight(ent);
        if (sunlit != ent.Comp.Sunlit)
        {
            ent.Comp.Sunlit = sunlit;
            Dirty(ent);
            _speed.RefreshMovementSpeedModifiers(ent);
            _popup.PopupEntity(Loc.GetString(sunlit ? "wg-diona-season-sun-in" : "wg-diona-season-sun-out"), ent, ent);
        }
        else if (sunlit)
        {
            // No more than living costs, so being sick or bearing fruit is still paid for.
            var seconds = (float) ent.Comp.Interval.TotalSeconds * 2f;
            if (TryComp<HungerComponent>(ent, out var hunger))
                _hunger.ModifyHunger(ent, Math.Clamp(ent.Comp.LastHunger - _hunger.GetHunger(hunger), 0f, hunger.ActualDecayRate * seconds), hunger);
            if (TryComp<ThirstComponent>(ent, out var thirst))
                _thirst.ModifyThirst(ent, thirst, Math.Clamp(ent.Comp.LastThirst - thirst.CurrentThirst, 0f, thirst.ActualDecayRate * seconds));
        }

        ent.Comp.LastHunger = TryComp<HungerComponent>(ent, out var nowHunger) ? _hunger.GetHunger(nowHunger) : 0f;
        ent.Comp.LastThirst = CompOrNull<ThirstComponent>(ent)?.CurrentThirst ?? 0f;
    }

    /// <summary>A winter body loses no heat it needs: it cools to its normal warmth and no further. In a cryo pod it cools like any other.</summary>
    private void OnTemperature(Entity<WGSeasonsComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        if (ent.Comp.Season != WGSeason.Winter || args.TemperatureDelta >= 0f || HasComp<InsideCryoPodComponent>(ent))
            return;

        var spare = 0f;
        if (TryComp<TemperatureComponent>(ent, out var temperature) && TryComp<ThermalRegulatorComponent>(ent, out var regulator))
            spare = Math.Max(0f, (temperature.CurrentTemperature - regulator.NormalBodyTemperature) * _temperature.GetHeatCapacity(ent, temperature));

        args.TemperatureDelta = Math.Max(args.TemperatureDelta, -spare);
    }

    /// <summary>A winter body only gets better by medicine and treatment.</summary>
    private void OnNaturalMend(Entity<WGSeasonsComponent> ent, ref WGNaturalMendAttemptEvent args)
    {
        if (ent.Comp.Season == WGSeason.Winter)
            args.Cancelled = true;
    }

    /// <summary>Dry autumn leaves catch twice as well.</summary>
    private void OnFireStacks(Entity<WGSeasonsComponent> ent, ref WGFireStacksGainedEvent args)
    {
        if (ent.Comp.Season == WGSeason.Autumn)
            args.Stacks *= 2f;
    }

    private void OnExamined(Entity<WGSeasonsComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Season == WGSeason.None || args.Examiner != ent.Owner && Identity.Name(ent, EntityManager) != Name(ent))
            return;

        args.PushMarkup(SeasonText("examine", ent.Comp.Season));
    }

    #endregion
}
