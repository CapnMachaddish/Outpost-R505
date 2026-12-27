using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.EntityEffects.EffectConditions;
using Content.Server.EntityEffects.Effects;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// EVA for any mob with <see cref="MobEvaComponent"/>: in bad air it gets on internals, in good air it comes off them.
/// Mobs check on their own schedule, an asleep one less often, as its lungs work either way: crew kitted for vacuum
/// sleep through a breach (<c>WGCrewSleepSystem</c>) and rely on this to go on internals. Air and tanks are judged by
/// the gas the mob's own lungs breathe (<see cref="Breath"/>), so a vox wants nitrogen and takes oxygen for poison.
/// The walks to safe air, a spare tank or an air supply are its <c>MobEva</c> job (MobEvaSystem.Job.cs).
/// </summary>
public sealed partial class MobEvaSystem : EntitySystem
{
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedGasTankSystem _tanks = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    /// <summary>The least partial pressure, in kPa, of the gas a body breathes that air needs to be breathable.</summary>
    private const float MinBreathGas = 16f;

    /// <summary>Ticks between two walks over the mobs for due air checks.</summary>
    private const int WalkTicks = 2;

    /// <summary>An asleep mob checks its air this many times less often.</summary>
    private const int AsleepSlowdown = 4;

    /// <summary>How far a mob looks for a loose spare tank.</summary>
    private const float SpareSearchRange = 8f;

    /// <summary>How long what a mob breathes is kept before its lungs are read again.</summary>
    private static readonly TimeSpan BreathMemory = TimeSpan.FromSeconds(30);

    private static readonly ProtoId<MetabolismGroupPrototype> GasGroup = "Gas";

    /// <summary>Lung effects that neither feed nor harm a body, so a gas with only these is neither breath nor foul.</summary>
    private static readonly HashSet<string> HarmlessEffects = new()
    {
        nameof(ModifyLungGas), "AdjustAlert", "PopupMessage", "Emote", "SatiateHunger",
    };

    private readonly HashSet<Entity<GasTankComponent>> _spares = new();
    private readonly Dictionary<EntityUid, (MobBreath Breath, TimeSpan Until)> _breaths = new();
    private TimeSpan _nextBreathPrune;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _breaths.Clear();
            _looseTanks.Clear();
            _spares.Clear();
            _nextBreathPrune = TimeSpan.Zero;
        });
        InitializeJob();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        PruneBreaths(now);
        // Every body that can wear a suit has the component and a check is due twice a second, so the walk that finds
        // the due ones is made every other tick.
        if (_timing.CurTick.Value % WalkTicks != 0)
            return;

        var query = EntityQueryEnumerator<MobEvaComponent>();
        while (query.MoveNext(out var uid, out var eva))
        {
            if (now < eva.NextCheck || !TryComp(uid, out TransformComponent? xform))
                continue;

            var interval = HasComp<ActiveNPCComponent>(uid) ? _ai.Pace(uid, eva.Interval) : eva.Interval * AsleepSlowdown;
            eva.NextCheck = now + interval * _random.NextFloat(0.9f, 1.1f);
            if (!_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid))
            {
                EndErrand((uid, eva));
                continue;
            }

            Check((uid, eva), xform, now);
            if (_ai.Tracing)
                TraceInternals((uid, eva), xform);
        }
    }

    /// <summary>Traces internals going on or off, with the air and the tank.</summary>
    private void TraceInternals(Entity<MobEvaComponent> ent, TransformComponent xform)
    {
        var working = _internals.AreInternalsWorking(ent.Owner);
        if (working == ent.Comp.InternalsWere)
            return;

        ent.Comp.InternalsWere = working;
        var breathable = InBreathableAir(ent.Owner, ent.Comp.FoulAir, xform);
        var tank = "none";
        if (CompOrNull<InternalsComponent>(ent.Owner)?.GasTankEntity is { } feeding)
        {
            var pressure = TryComp<GasTankComponent>(feeding, out var gas) ? gas.Air.Pressure : 0f;
            tank = $"{GetNetEntity(feeding).Id} {pressure:F0} kPa";
        }

        _ai.TraceNote(ent.Owner, "eva",
            $"internals {(working ? "on" : "off")}, air breathable {breathable}, tank {tank}"
            + (working ? $", by {ent.Comp.ConnectedBy}" : ""));
    }

    private void Check(Entity<MobEvaComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var uid = ent.Owner;
        var internals = CompOrNull<InternalsComponent>(uid);
        // Other gases must fall further before internals come off than it takes to put them on, so they don't flicker.
        var limit = internals?.GasTankEntity != null ? ent.Comp.CleanAir : ent.Comp.FoulAir;
        var breathable = InBreathableAir(uid, limit, xform);
        var immune = IsImmune(uid);
        var safe = breathable || immune;
        var ev = new MobEvaCheckEvent(safe, breathable);
        RaiseLocalEvent(uid, ref ev);
        DropStaleErrand(ent);

        if (!safe)
        {
            // Bad air ends a refill first, so the walk to safe air below can take its place.
            if (ent.Comp.Errand == MobEvaStage.Refill)
                EndErrand(ent);

            if (Ready(ent))
            {
                EndErrand(ent, MobEvaStage.SafeAir);
                return;
            }

            ent.Comp.ConnectedBy = "bad air";
            ConnectAnyTank(uid, internals);
            if (!_internals.AreInternalsWorking(uid))
                SeekSafeAir(ent, xform, now);
            return;
        }

        // Safe air reached, or a fresh tank no longer needs the spare.
        if (ent.Comp.Errand == MobEvaStage.SafeAir || ent.Comp.Errand == MobEvaStage.Spare && !LowTank(ent))
            EndErrand(ent);

        // Through the tank, so the tank and the internals agree: one still in its connect delay keeps them on until
        // the next check.
        if (internals is { GasTankEntity: { } feeding } && TryComp<GasTankComponent>(feeding, out var gas)
            && now >= ent.Comp.PreparedUntil)
            _tanks.DisconnectFromInternals((feeding, gas), uid);

        if (!immune)
            UpdateRefill(ent, xform, now);
    }

    /// <summary>Whether a mob neither needs pressure nor breathes, so bad air cannot hurt it.</summary>
    public bool IsImmune(EntityUid mob)
    {
        return HasComp<PressureImmunityComponent>(mob) && HasComp<BreathingImmunityComponent>(mob);
    }

    /// <summary>
    /// Whether bad air can hurt this body at all: pressure damage it isn't immune to, or lungs that can run out. Many
    /// hostile bodies have neither, such as a respirator whose suffocation threshold is below its lowest saturation.
    /// </summary>
    public bool HurtByBadAir(EntityUid mob)
    {
        if (HasComp<BarotraumaComponent>(mob) && !HasComp<PressureImmunityComponent>(mob))
            return true;

        return TryComp<RespiratorComponent>(mob, out var respirator) && !HasComp<BreathingImmunityComponent>(mob)
               && respirator.SuffocationThreshold > respirator.MinSaturation;
    }

    /// <summary>
    /// Whether a mob can stand in bad air: immune to it, or ready on internals (<see cref="Ready"/>). With
    /// <paramref name="ensure"/> a mob without EVA gets it first. Ready, it needs no walk to safe air or a spare.
    /// </summary>
    public bool Prepare(EntityUid mob, bool ensure = false, [System.Runtime.CompilerServices.CallerMemberName] string by = "")
    {
        if (IsImmune(mob))
            return true;

        var eva = ensure ? EnsureComp<MobEvaComponent>(mob) : CompOrNull<MobEvaComponent>(mob);
        if (eva == null || !Ready((mob, eva), $"Prepare from {by}"))
            return false;

        EndErrand((mob, eva), MobEvaStage.SafeAir);
        EndErrand((mob, eva), MobEvaStage.Spare);
        return true;
    }

    /// <summary>
    /// Whether the mob wears a pressure suit and helmet and breathes from a charged suit tank of gas it can breathe,
    /// connecting the tank if it must; a run-down tank is first swapped for a spare in reach. Ready keeps internals on
    /// a while in good air.
    /// </summary>
    public bool Ready(Entity<MobEvaComponent> ent, [System.Runtime.CompilerServices.CallerMemberName] string by = "")
    {
        var mob = ent.Owner;
        TryReplaceLowTank(ent);
        if (!HasSealedKit(mob, ent.Comp, out var tank, out var gas))
            return false;

        if (!gas.IsConnected)
        {
            ent.Comp.ConnectedBy = by;
            _tanks.ConnectToInternals((tank, gas), mob);
        }
        if (!_internals.AreInternalsWorking(mob))
            return false;

        ent.Comp.PreparedUntil = _timing.CurTime + ent.Comp.KeepOn;
        return true;
    }

    /// <summary>
    /// Whether the mob could stand in bad air if it had to, as <see cref="Prepare"/> would find, without connecting a
    /// tank or swapping one, so asking leaves its internals as they are.
    /// </summary>
    public bool CanPrepare(EntityUid mob)
    {
        if (IsImmune(mob))
            return true;

        return HasSealedKit(mob, EnsureComp<MobEvaComponent>(mob), out _, out _);
    }

    /// <summary>Whether the mob wears a sealed suit and helmet and a charged suit tank of gas it can breathe.</summary>
    private bool HasSealedKit(EntityUid mob, MobEvaComponent eva, out EntityUid tank, out GasTankComponent gas)
    {
        tank = default;
        gas = default!;
        return Sealed(mob, "outerClothing") && Sealed(mob, "head")
               && TryGetWornTank(mob, eva, out tank, out gas) && gas.Air.Pressure > eva.ReservePressure
               && IsBreathable(mob, gas.Air, Atmospherics.OneAtmosphere);
    }

    /// <summary>For the trace: which part of <see cref="CanPrepare"/> the mob lacks.</summary>
    public string ReadyDetail(EntityUid mob)
    {
        if (IsImmune(mob))
            return "immune";

        var eva = EnsureComp<MobEvaComponent>(mob);
        var tank = TryGetWornTank(mob, eva, out _, out var gas)
            ? $"{gas.Air.Pressure:0} kPa, breathable {IsBreathable(mob, gas.Air, Atmospherics.OneAtmosphere)}"
            : "none";
        return $"suit sealed {Sealed(mob, "outerClothing")}, helmet sealed {Sealed(mob, "head")}, tank {tank}";
    }

    /// <summary>Whether the suit tank is run down, for a mob that is not immune.</summary>
    public bool LowTank(Entity<MobEvaComponent> ent)
    {
        return !IsImmune(ent) && TryGetWornTank(ent, ent.Comp, out _, out var gas)
               && gas.Air.Pressure <= ent.Comp.ReservePressure;
    }

    /// <summary>
    /// The breathing tank the mob wears: the one in its tank slot, else one in any other worn slot such as a pocket,
    /// where many kits keep it. Jetpacks don't count.
    /// </summary>
    public bool TryGetWornTank(EntityUid mob, MobEvaComponent eva, out EntityUid tank, out GasTankComponent gas)
    {
        if (_inventory.TryGetSlotEntity(mob, eva.TankSlot, out var slotted) && !HasComp<JetpackComponent>(slotted)
            && TryComp(slotted, out GasTankComponent? held))
        {
            tank = slotted.Value;
            gas = held;
            return true;
        }

        if (_inventory.TryGetContainerSlotEnumerator(mob, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                if (slot.ContainedEntity is { } worn && !HasComp<JetpackComponent>(worn)
                    && TryComp(worn, out GasTankComponent? found))
                {
                    tank = worn;
                    gas = found;
                    return true;
                }
            }
        }

        tank = default;
        gas = default!;
        return false;
    }

    /// <summary>Whether the item in the slot keeps out vacuum.</summary>
    private bool Sealed(EntityUid mob, string slot)
    {
        return _inventory.TryGetSlotEntity(mob, slot, out var item)
               && TryComp<PressureProtectionComponent>(item, out var protection) && protection.LowPressureMultiplier >= 100;
    }

    /// <summary>
    /// A loose tank worth swapping to: not a jetpack, charged, and holding air breathable at regulator pressure for
    /// <paramref name="breather"/>, or for a human with none given.
    /// </summary>
    public bool IsUsableSpare(EntityUid uid, GasTankComponent gas, float reserve = 300f, EntityUid? breather = null)
    {
        return !HasComp<JetpackComponent>(uid)
               && gas.Air.Pressure > reserve * 2
               && IsBreathable(breather is { } mob ? Breath(mob) : MobBreath.Oxygen, gas.Air, Atmospherics.OneAtmosphere);
    }

    /// <summary>Whether the loose tank is one the mob may take as its spare: usable, unclaimed and not vetoed.</summary>
    private bool IsSpareFor(EntityUid mob, MobEvaComponent eva, EntityUid tank, GasTankComponent gas)
    {
        return IsUsableSpare(tank, gas, eva.ReservePressure, mob) && _errands.Free(mob, tank)
               && Allowed(mob, tank, MobEvaStage.Spare);
    }

    private void TryReplaceLowTank(Entity<MobEvaComponent> ent)
    {
        var (mob, eva) = ent;
        if (!_inventory.TryGetSlotEntity(mob, eva.TankSlot, out var old)
            || !TryComp<GasTankComponent>(old, out var oldGas) || oldGas.Air.Pressure > eva.ReservePressure)
            return;

        var now = _timing.CurTime;
        var xform = Transform(mob);
        if (now < eva.NextTankSearch || xform.GridUid == null)
            return;

        EntityUid? spare = null;
        var anySpare = false;
        _spares.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, SpareSearchRange, _spares, LookupFlags.Uncontained);
        foreach (var (candidate, gas) in _spares)
        {
            if (candidate == old || !IsSpareFor(mob, eva, candidate, gas))
                continue;

            anySpare = true;
            if (!_interaction.InRangeUnobstructed(mob, candidate))
                continue;

            spare = candidate;
            break;
        }

        if (spare is not { } replacement)
        {
            eva.NextTankSearch = now + (anySpare ? eva.ReachBackoff : eva.SearchBackoff);
            return;
        }

        SwapTo(ent, replacement);
    }

    /// <summary>
    /// Puts a mob in bad air on a tank it carries that holds gas it can breathe, when it has no full suit to be ready
    /// in. A tank of anything else, or one connected elsewhere, is passed over for the next.
    /// </summary>
    public void ConnectAnyTank(EntityUid mob, InternalsComponent? internals = null)
    {
        if (!Resolve(mob, ref internals, false) || internals.GasTankEntity != null || internals.BreathTools.Count == 0)
            return;

        var breath = Breath(mob);
        foreach (var item in _inventory.GetHandOrInventoryEntities(mob))
        {
            if (!TryComp<GasTankComponent>(item, out var gas) || gas.IsConnected || gas.Air.Pressure <= 0f
                || HasComp<JetpackComponent>(item)
                || !IsBreathable(breath, gas.Air, gas.OutputPressure)
                || !_tanks.CanConnectToInternals((item, gas)))
                continue;

            if (_tanks.ConnectToInternals((item, gas), mob))
                return;
        }
    }

    /// <summary>
    /// Whether the air where the mob stands is breathable for it with at most <paramref name="contaminants"/> kPa of
    /// gases foul to it.
    /// </summary>
    public bool InBreathableAir(EntityUid mob, float contaminants, TransformComponent? xform = null)
    {
        return Resolve(mob, ref xform) && CanBreatheAt(mob, xform, contaminants);
    }

    /// <summary>Judge an intended destination using the traveler's own lungs.</summary>
    public bool CanBreatheAt(EntityUid mob, TransformComponent destination, float contaminants)
    {
        if (destination.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var tile = _maps.TileIndicesFor(grid, map, destination.Coordinates);
        return BreathableAt(Breath(mob), grid, destination.MapUid, tile, contaminants);
    }

    /// <summary>Whether the air over the tile is breathable for the mob with at most <paramref name="contaminants"/> kPa of foul gases.</summary>
    public bool BreathableAt(EntityUid mob, EntityUid grid, Vector2i tile, float contaminants)
    {
        return BreathableAt(Breath(mob), grid, Transform(grid).MapUid, tile, contaminants);
    }

    /// <summary>Whether the air over the tile is breathable for a human with at most <paramref name="contaminants"/> kPa of other gases.</summary>
    public bool BreathableAt(EntityUid grid, Vector2i tile, float contaminants)
    {
        return BreathableAt(MobBreath.Oxygen, grid, Transform(grid).MapUid, tile, contaminants);
    }

    private bool BreathableAt(MobBreath breath, EntityUid grid, EntityUid? map, Vector2i tile, float contaminants)
    {
        var air = _atmos.GetTileMixture(grid, map, tile);
        return air != null && _atmos.IsMixtureProbablySafe(air) && float.IsFinite(air.Pressure)
               && IsBreathable(breath, air, air.Pressure, contaminants);
    }

    /// <summary>Whether the mix, regulated to the given pressure, is breathable for the mob. See <see cref="Breath"/>.</summary>
    public bool IsBreathable(EntityUid mob, GasMixture air, float pressure, float contaminantLimit = 0.1f)
    {
        return IsBreathable(Breath(mob), air, pressure, contaminantLimit);
    }

    /// <summary>
    /// Whether the mix, regulated to the given pressure, holds enough oxygen and almost nothing besides nitrogen: what a
    /// human breathes. Prefer the mob overload.
    /// </summary>
    public static bool IsBreathable(GasMixture air, float pressure, float contaminantLimit = 0.1f)
    {
        return IsBreathable(MobBreath.Oxygen, air, pressure, contaminantLimit);
    }

    /// <summary>Whether the mix, regulated to the given pressure, has enough of a gas the body breathes and almost none that is foul to it.</summary>
    public static bool IsBreathable(MobBreath breath, GasMixture air, float pressure, float contaminantLimit = 0.1f)
    {
        if (air.TotalMoles <= 0 || !float.IsFinite(air.TotalMoles) || !float.IsFinite(pressure))
            return false;

        var good = 0f;
        var foul = 0f;
        for (var gas = 0; gas < Atmospherics.TotalNumberOfGases; gas++)
        {
            var moles = air.GetMoles(gas);
            if (moles <= 0f)
                continue;

            if (breath.BreathesGas(gas))
                good += moles;
            else if (breath.FoulGas(gas))
                foul += moles;
        }

        var pressurePerMole = pressure / air.TotalMoles;
        return good * pressurePerMole >= MinBreathGas && foul * pressurePerMole <= contaminantLimit;
    }

    /// <summary>
    /// What the mob's lungs breathe and what poisons them, read as the respirator reads them: the lung reagent of each
    /// gas and its effects for the lungs' metabolizer types. A body with no lungs that breathe anything breathes as a
    /// human does. Kept for <see cref="BreathMemory"/>.
    /// </summary>
    public MobBreath Breath(EntityUid mob)
    {
        var now = _timing.CurTime;
        if (_breaths.TryGetValue(mob, out var cached) && now < cached.Until)
            return cached.Breath;

        var breath = ReadBreath(mob);
        _breaths[mob] = (breath, now + BreathMemory);
        return breath;
    }

    private MobBreath ReadBreath(EntityUid mob)
    {
        if (!TryComp<BodyComponent>(mob, out var body))
            return MobBreath.Oxygen;

        var lungs = _body.GetBodyOrganEntityComps<LungComponent>((mob, body));
        if (lungs.Count == 0)
            return MobBreath.Oxygen;

        var breathes = 0;
        var foul = 0;
        for (var gas = 0; gas < Atmospherics.TotalNumberOfGases; gas++)
        {
            if (_atmos.GasReagents[gas] is not { } reagentId
                || !_proto.TryIndex<ReagentPrototype>(reagentId, out var reagent)
                || reagent.Metabolisms == null
                || !reagent.Metabolisms.TryGetValue(GasGroup, out var entry))
                continue;

            foreach (var lung in lungs)
            {
                if (!TryComp<MetabolizerComponent>(lung.Owner, out var metabolizer))
                    continue;

                foreach (var effect in entry.Effects)
                {
                    if (!AppliesTo(effect, (lung.Owner, metabolizer)))
                        continue;

                    if (effect is Oxygenate { Factor: > 0f })
                        breathes |= 1 << gas;
                    else if (effect is not HealthChange && HarmlessEffects.Contains(effect.GetType().Name)
                             || effect is HealthChange health && !health.Damage.AnyPositive())
                        continue;
                    else
                        foul |= 1 << gas;
                }
            }
        }

        return breathes == 0 ? MobBreath.Oxygen : new MobBreath(breathes, foul & ~breathes);
    }

    /// <summary>Whether the effect's organ-type conditions pass for the lung. Thresholds are left out, as the respirator's own check does.</summary>
    private bool AppliesTo(EntityEffect effect, Entity<MetabolizerComponent?> lung)
    {
        if (effect.Conditions == null)
            return true;

        foreach (var condition in effect.Conditions)
        {
            if (condition is OrganType organ && !organ.Condition(lung, EntityManager))
                return false;
        }

        return true;
    }

    private void PruneBreaths(TimeSpan now)
    {
        if (now < _nextBreathPrune)
            return;

        _nextBreathPrune = now + BreathMemory;
        foreach (var (uid, entry) in _breaths)
        {
            if (now >= entry.Until)
                _breaths.Remove(uid);
        }
    }
}

/// <summary>
/// What a body breathes, as bit masks over gas indices: the gases its lungs draw breath from, and those that harm it
/// or put it under. Any other gas is neither.
/// </summary>
public readonly record struct MobBreath(int Breathes, int Foul)
{
    private const int AllGases = (1 << Atmospherics.TotalNumberOfGases) - 1;

    /// <summary>A human's: oxygen, with anything but oxygen and nitrogen foul.</summary>
    public static readonly MobBreath Oxygen = new(1 << (int) Gas.Oxygen,
        AllGases & ~(1 << (int) Gas.Oxygen) & ~(1 << (int) Gas.Nitrogen));

    /// <summary>Whether the body draws breath from the gas.</summary>
    public bool BreathesGas(int gas) => (Breathes & (1 << gas)) != 0;

    /// <summary>Whether the gas harms the body.</summary>
    public bool FoulGas(int gas) => (Foul & (1 << gas)) != 0;
}
