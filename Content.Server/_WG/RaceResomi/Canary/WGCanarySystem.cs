using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Speech.EntitySystems;
using Content.Shared._WG.Stealth;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceResomi.Canary;

/// <summary>
/// The canary: a bad gas in a breath drawn from the open air is named to the one who breathed it, once for each place,
/// and never with an amount. Those around only see the feathers rise.
/// </summary>
public sealed partial class WGCanarySystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StutteringSystem _stutter = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    /// <summary>Pressure in kPa under which there is no air to taste anything in.</summary>
    private const float MinPressure = 1f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCanaryComponent, WGBreathDrawnEvent>(OnBreath);
    }

    private void OnBreath(Entity<WGCanaryComponent> ent, ref WGBreathDrawnEvent args)
    {
        if (!TastesAir(ent))
            return;

        var bad = Taste(ent.Comp, args.Air);
        if (bad.Count == 0)
            return;

        Warn(ent, bad);
        React(ent);
    }

    /// <summary>Whether its own lungs meet the air around it: awake, with no internals and no sealed helmet.</summary>
    public bool TastesAir(Entity<WGCanaryComponent> ent)
    {
        return _mobState.IsAlive(ent) && !HasComp<SleepingComponent>(ent) && !_internals.AreInternalsWorking(ent)
               && !(_inventory.TryGetSlotEntity(ent, "head", out var hat) && _whitelist.IsWhitelistPass(ent.Comp.SealedHeadgear, hat.Value));
    }

    /// <summary>What is wrong with a breath. Oxygen in the answer means there is too little of it.</summary>
    public static List<Gas> Taste(WGCanaryComponent comp, GasMixture air)
    {
        var bad = new List<Gas>();
        if (Pressure(air, air.TotalMoles) < MinPressure)
            return bad;

        foreach (var (gas, trace) in comp.Traces)
        {
            if (Pressure(air, air.GetMoles(gas)) >= trace)
                bad.Add(gas);
        }

        if (Pressure(air, air.GetMoles(Gas.Oxygen)) < comp.ThinOxygen)
            bad.Add(Gas.Oxygen);

        return bad;
    }

    /// <summary>The partial pressure in kPa that part of a breath had before it was drawn in.</summary>
    private static float Pressure(GasMixture breath, float moles)
    {
        return moles * Atmospherics.R * breath.Temperature / Atmospherics.BreathVolume;
    }

    /// <summary>Names whatever this place has no warning for yet.</summary>
    private void Warn(Entity<WGCanaryComponent> ent, List<Gas> bad)
    {
        var now = _timing.CurTime;
        var here = _transform.GetMoverCoordinates(ent);
        var warnings = ent.Comp.Warnings;
        warnings.RemoveAll(warning => now >= warning.Until);
        bad.RemoveAll(gas => warnings.Any(warning => warning.Gas == gas && IsNear(ent.Comp, warning, here)));
        if (bad.Count == 0)
            return;

        foreach (var gas in bad)
        {
            warnings.Add(new WGCanaryWarning(gas, here, now + ent.Comp.Quiet));
        }

        var lines = new List<string>();
        var names = bad.Where(gas => gas != Gas.Oxygen)
            .Select(gas => Loc.GetString(_atmosphere.GetGas(gas).Name).ToLowerInvariant())
            .ToList();
        if (names.Count > 0)
            lines.Add(Loc.GetString("wg-resomi-canary-gas", ("gas", ContentLocalizationManager.FormatList(names))));

        if (bad.Contains(Gas.Oxygen))
            lines.Add(Loc.GetString("wg-resomi-canary-thin"));

        _popup.PopupEntity(string.Join(" ", lines), ent, ent, PopupType.MediumCaution);
        if (!_cloaks.IsCloaked(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-resomi-canary-others", ("bird", Identity.Entity(ent, EntityManager))), ent,
                Filter.PvsExcept(ent), true);
        }
    }

    private static bool IsNear(WGCanaryComponent comp, WGCanaryWarning warning, EntityCoordinates here)
    {
        return warning.Place.EntityId == here.EntityId && (warning.Place.Position - here.Position).Length() <= comp.PlaceRange;
    }

    /// <summary>The price of small lungs: a cough and a stutter, and no damage.</summary>
    private void React(Entity<WGCanaryComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextCough)
            return;

        ent.Comp.NextCough = _timing.CurTime + ent.Comp.CoughWait;
        _chat.TryEmoteWithChat(ent, ent.Comp.Cough.Id);
        _stutter.DoStutter(ent, ent.Comp.StutterTime, true);
    }
}
