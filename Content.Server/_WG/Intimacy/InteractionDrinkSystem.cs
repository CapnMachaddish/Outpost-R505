using System.Linq;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server.Body.Components;
using Content.Server.Popups;
using Content.Shared._Common.Consent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Alert;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>A private serving, tablet or standalone neuroware cartridge.</summary>
[RegisterComponent]
public sealed partial class WGPrivateDoseComponent : Component
{
    [DataField] public Aphrodisiac Effect;
    [DataField] public float Level;
}

/// <summary>Aphrodisiacs in the blood, tablets and cartridges. The Aphrodisiacs consent toggle is the only gate.</summary>
public sealed partial class InteractionDrinkSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private WGIntoxicationSystem _intoxication = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private SharedArousalSystem _arousal = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PopupSystem _popup = default!;
    private IntimacySystem _sessions = default!;

    internal static readonly ProtoId<ConsentTogglePrototype> DrinkConsent = "WGAphrodisiacs";
    private static readonly ProtoId<AlertPrototype> RoseAlert = "WGRoseglow";
    private static readonly ProtoId<AlertPrototype> SunAlert = "WGSunbright";

    private readonly Dictionary<EntityUid, Dose> _doses = new();
    private TimeSpan _nextCheck;

    private sealed class Dose(ICommonSession player, TimeSpan now)
    {
        public readonly ICommonSession Player = player;
        public int Rose = -1;
        public int Sun = -1;
        public float RoseProgram;
        public float SunProgram;
        public TimeSpan LastUpdate = now;
        public TimeSpan NextGain;
        public TimeSpan NextLine;
        public string? LastLine;
    }

    public override void Initialize()
    {
        base.Initialize();
        _sessions = EntityManager.System<IntimacySystem>();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _doses.Clear());
        SubscribeLocalEvent<GenitalsComponent, WGDrankEvent>(OnDrank);
        SubscribeLocalEvent<GenitalsComponent, WGAphrodisiacMetabolizedEvent>(OnMetabolized);
        SubscribeLocalEvent<WGPrivateDoseComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<WGPrivateDoseComponent, MapInitEvent>((uid, _, _) =>
        {
            if (!WolfgateCVars.AllowsAphrodisiacs(_cfg))
                QueueDel(uid);
        });
        Subs.CVar(_cfg, WolfgateCVars.IntimacyAphrodisiacsEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
    }

    private void OnFlag(bool enabled)
    {
        if (enabled)
            return;

        foreach (var (uid, dose) in _doses.ToArray())
            Stop(uid, dose);
        var items = AllEntityQuery<WGPrivateDoseComponent>();
        while (items.MoveNext(out var item, out _))
            QueueDel(item);
        EntityManager.System<IntimacyFluidSystem>().ClearWorldFluid("WGRoseglow", "WGSunbright",
            "WGRoseglowExtract", "WGSunbrightExtract", LullSystem.Reagent);
    }

    /// <summary>Without the server switches and the player's own opt-in a dose does nothing at all.</summary>
    private bool Affects(EntityUid uid, ICommonSession player) => WolfgateCVars.AllowsAphrodisiacs(_cfg)
        && player.Status == SessionStatus.InGame && player.AttachedEntity == uid
        && _sessions.OptedIn(uid) && _consent.HasStrictConsent(uid, DrinkConsent) && _arousal.CanBeAroused((uid, null));

    /// <summary>Whether aphrodisiacs do anything to a body now.</summary>
    internal bool Affects(EntityUid uid) => TryComp<ActorComponent>(uid, out var actor) && Affects(uid, actor.PlayerSession);

    /// <summary>How much of a reagent is in someone's blood.</summary>
    internal float Units(EntityUid uid, string reagent) => Blood(uid)?.GetTotalPrototypeQuantity(reagent).Float() ?? 0f;

    private void OnDrank(Entity<GenitalsComponent> body, ref WGDrankEvent args)
    {
        if (!args.Forced && WolfgateCVars.AllowsUrination(_cfg))
            EntityManager.System<BladderSystem>().Drink(body.Owner, args.Drunk.Volume.Float());
    }

    /// <summary>The strength follows the units left in the blood, however they got there.</summary>
    private void OnMetabolized(Entity<GenitalsComponent> body, ref WGAphrodisiacMetabolizedEvent args)
    {
        if (!TryComp<ActorComponent>(body.Owner, out var actor) || !Affects(body.Owner, actor.PlayerSession))
            return;

        Refresh(body.Owner, actor.PlayerSession, args.Blood);
        if (args.Blood.GetTotalPrototypeQuantity(LullSystem.Reagent) > 0)
            EntityManager.System<LullSystem>().Begin(body.Owner);
    }

    private void OnUse(Entity<WGPrivateDoseComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || ent.Comp.Effect == Aphrodisiac.None || !_hands.IsHolding(args.User, ent)
            || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        if (!EntityManager.System<WGNeurowareSystem>().RunsPrograms(args.User))
        {
            _popup.PopupEntity(Loc.GetString("wg-intimacy-dose-host"), args.User, args.User);
            return;
        }

        if (TryComp<ActorComponent>(args.User, out var actor) && Affects(args.User, actor.PlayerSession)
            && Refresh(args.User, actor.PlayerSession, Blood(args.User), ent.Comp))
            QueueDel(ent);
        else
            _popup.PopupEntity(Loc.GetString("wg-intimacy-dose-nothing"), args.User, args.User);
    }

    private Solution? Blood(EntityUid uid)
    {
        return TryComp<BloodstreamComponent>(uid, out var body)
            && _solutions.TryGetSolution(uid, body.ChemicalSolutionName, out _, out var blood) ? blood : null;
    }

    /// <summary>Read actual reagent quantities and decay private programs with WolfChem's neuroware rules.</summary>
    private bool Refresh(EntityUid uid, ICommonSession player, Solution? blood, WGPrivateDoseComponent? cartridge = null)
    {
        var now = _time.CurTime;
        var profile = _proto.Index(AphrodisiacView.Profile);
        if (!_doses.TryGetValue(uid, out var dose) || dose.Player != player)
            dose = new Dose(player, now);

        if (dose.RoseProgram > 0 || dose.SunProgram > 0)
        {
            var seconds = (float) (now - dose.LastUpdate).TotalSeconds * _intoxication.ToleranceFactor(uid, profile.Family);
            dose.RoseProgram = WGIntoxicationSystem.Decayed(profile, dose.RoseProgram, seconds);
            dose.SunProgram = WGIntoxicationSystem.Decayed(profile, dose.SunProgram, seconds);
        }
        dose.LastUpdate = now;
        if (cartridge?.Effect == Aphrodisiac.Roseglow)
            dose.RoseProgram += cartridge.Level;
        if (cartridge?.Effect == Aphrodisiac.Sunbright)
            dose.SunProgram += cartridge.Level;

        float Units(string id) => blood?.GetTotalPrototypeQuantity(id).Float() ?? 0f;
        var rose = profile.TierAt(Units("WGRoseglow") + 2 * Units("WGRoseglowExtract") + dose.RoseProgram);
        var sun = profile.TierAt(Units("WGSunbright") + 2 * Units("WGSunbrightExtract") + dose.SunProgram);
        if (rose < 0 && sun < 0)
        {
            if (_doses.ContainsKey(uid))
                Stop(uid, dose, "wg-intimacy-dose-end");
            return false;
        }
        if (rose == dose.Rose && sun == dose.Sun)
            return true;

        _doses[uid] = dose;
        string? line = null;
        if (rose >= 0 && dose.Rose < 0)
        {
            _alerts.ShowAlert(uid, RoseAlert);
            dose.NextGain = now + TimeSpan.FromSeconds(5);
            line = "wg-intimacy-dose-start-Roseglow";
        }
        else if (rose < 0 && dose.Rose >= 0)
            _alerts.ClearAlert(uid, RoseAlert);

        if (sun >= 0 && dose.Sun < 0)
        {
            _alerts.ShowAlert(uid, SunAlert);
            line = line == null ? "wg-intimacy-dose-start-Sunbright" : "wg-intimacy-dose-start-both";
        }
        else if (sun < 0 && dose.Sun >= 0)
            _alerts.ClearAlert(uid, SunAlert);

        dose.Rose = rose;
        dose.Sun = sun;
        if (line != null)
            dose.NextLine = now + TimeSpan.FromSeconds(_random.Next(15, 25));
        Send(dose, line);
        return true;
    }

    private void Send(Dose dose, string? line = null)
    {
        if (dose.Player.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new AphrodisiacView(dose.Rose, dose.Sun, line),
                Filter.SinglePlayer(dose.Player), recordReplay: false);
    }

    private void Stop(EntityUid uid, Dose dose, string? line = null)
    {
        _doses.Remove(uid);
        dose.Rose = dose.Sun = -1;
        _alerts.ClearAlert(uid, RoseAlert);
        _alerts.ClearAlert(uid, SunAlert);
        Send(dose, line);
    }

    /// <summary>Boost only the owner's own interactions. Preserve zero sensitivity and the profile cap.</summary>
    internal int Sensitivity(EntityUid uid)
    {
        var value = _sessions.Settings(uid).Sensitivity;
        if (_doses.TryGetValue(uid, out var dose) && dose.Sun >= 0 && Affects(uid, dose.Player))
            return Math.Min(200, value * (100 + AphrodisiacView.Bonus(dose.Sun)) / 100);
        return value;
    }

    /// <summary>End on loss of consent, control or eligibility. Recovery skips pulses without banking them.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _time.CurTime;
        if (_doses.Count == 0 || now < _nextCheck)
            return;

        _nextCheck = now + TimeSpan.FromSeconds(0.2);
        foreach (var (uid, dose) in _doses.ToArray())
        {
            if (!Affects(uid, dose.Player))
            {
                Stop(uid, dose);
                continue;
            }

            if (!Refresh(uid, dose.Player, Blood(uid)))
                continue;

            var awake = _blocker.CanConsciouslyPerformAction(uid);
            if (now >= dose.NextGain)
            {
                dose.NextGain = now + TimeSpan.FromSeconds(10);
                if (awake && dose.Rose >= 0 && !_sessions.Recovering(uid))
                    _arousal.TryAdjustArousal((uid, null), AphrodisiacView.Gain(dose.Rose), DrinkConsent);
            }
            if (now < dose.NextLine)
                continue;
            dose.NextLine = now + TimeSpan.FromSeconds(_random.Next(20, 36));
            if (awake)
                Send(dose, Line(dose));
        }
    }

    /// <summary>One of three lines for the current drug and strength, never the same twice in a row.</summary>
    private string Line(Dose dose)
    {
        var rose = dose.Rose >= 0 && (dose.Sun < 0 || _random.Prob(0.5f));
        var key = $"wg-intimacy-dose-{(rose ? Aphrodisiac.Roseglow : Aphrodisiac.Sunbright)}-{(rose ? dose.Rose : dose.Sun)}";
        var lines = Enumerable.Range(1, 3).Select(i => $"{key}-{i}").Where(l => l != dose.LastLine).ToArray();
        return dose.LastLine = _random.Pick(lines);
    }
}
