using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Actions;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Reagents;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Drugs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.Mind;

/// <summary>
/// The rules every power of a Skrell goes by: it is paid for with water, needs a reserve of it, and is refused to someone
/// who is cuffed, asleep, drugged or down.
/// </summary>
public sealed partial class WGSkrellMindSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGAlcoholSystem _alcohol = default!;
    [Dependency] private WGIntoxicationSystem _drugs = default!;
    [Dependency] private WolfmedPainReliefSystem _relief = default!;

    /// <summary>How close a Skrell has to be to touch someone, in tiles.</summary>
    private const float Touch = 1.5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellMindComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSkrellMindComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSkrellMindComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnMapInit(Entity<WGSkrellMindComponent> ent, ref MapInitEvent args)
    {
        foreach (var (power, numbers) in ent.Comp.Powers)
        {
            if (numbers.Action is not { } proto)
                continue;

            EntityUid? action = null;
            _actions.AddAction(ent, ref action, proto);
            ent.Comp.Actions[power] = action;
        }
    }

    private void OnShutdown(Entity<WGSkrellMindComponent> ent, ref ComponentShutdown args)
    {
        foreach (var action in ent.Comp.Actions.Values)
        {
            _actions.RemoveAction(ent, action);
        }
    }

    private void OnRejuvenate(Entity<WGSkrellMindComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.ReadyAt.Clear();
        foreach (var action in ent.Comp.Actions.Values)
        {
            _actions.ClearCooldown(action);
        }
    }

    /// <summary>The price and reach of a power for this Skrell, or null if they don't have it.</summary>
    public WGSkrellPowerNumbers? GetNumbers(Entity<WGSkrellMindComponent?> ent, WGSkrellPower power)
    {
        return Resolve(ent, ref ent.Comp, false) ? ent.Comp.Powers.GetValueOrDefault(power) : null;
    }

    /// <summary>Whether they can use the power now, or a line for them that says why not.</summary>
    public bool CanUse(Entity<WGSkrellMindComponent?> ent, WGSkrellPower power, [NotNullWhen(true)] out WGSkrellPowerNumbers? numbers,
        [NotNullWhen(false)] out string? reason)
    {
        numbers = GetNumbers(ent, power);
        if (numbers == null || !Resolve(ent, ref ent.Comp, false))
        {
            numbers = null;
            reason = Loc.GetString("wg-skrell-mind-none");
            return false;
        }

        reason = Refusal((ent, ent.Comp), power, numbers);
        if (reason == null)
            return true;

        numbers = null;
        return false;
    }

    private string? Refusal(Entity<WGSkrellMindComponent> ent, WGSkrellPower power, WGSkrellPowerNumbers numbers)
    {
        if (GetCut(ent) is { } cut)
            return Loc.GetString($"wg-skrell-mind-{cut.ToString().ToLowerInvariant()}");

        if (IsDown(ent))
            return Loc.GetString("wg-skrell-mind-down");

        if (GetWater(ent) < Math.Max(ent.Comp.Reserve, numbers.Water))
            return Loc.GetString("wg-skrell-mind-dry");

        if (!ent.Comp.ReadyAt.TryGetValue(power, out var ready) || ready <= _timing.CurTime)
            return null;

        return Loc.GetString("wg-skrell-mind-wait", ("seconds", (int) Math.Ceiling((ready - _timing.CurTime).TotalSeconds)));
    }

    /// <summary>What closes this person's mind to others right now, whatever their race. Null if nothing does.</summary>
    public WGMindCut? GetCut(EntityUid uid)
    {
        if (_mobState.IsDead(uid) || _mobState.IsCritical(uid)
            || TryComp<WolfmedConsciousnessComponent>(uid, out var consciousness) && consciousness.State == WolfmedConsciousness.Unconscious)
            return WGMindCut.Out;

        if (HasComp<SleepingComponent>(uid))
            return WGMindCut.Asleep;

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return WGMindCut.Cuffed;

        return IsDrugged(uid) ? WGMindCut.Drugged : null;
    }

    /// <summary>High on anything but nicotine, seeing things, drunk, or sedated far enough to feel it.</summary>
    private bool IsDrugged(EntityUid uid)
    {
        if (HasComp<SeeingRainbowsComponent>(uid) || _alcohol.DrunkPhase(uid) >= WGDrugPhase.Heavy
            || _relief.GetSedation(uid) >= _cfg.GetCVar(WolfmedCVars.SedationWarn))
            return true;

        if (!TryComp<WGIntoxicationComponent>(uid, out var high))
            return false;

        foreach (var family in Enum.GetValues<WGDrugFamily>())
        {
            // Smoking dulls nothing, and one drink doesn't either.
            var least = family == WGDrugFamily.Alcohol ? WGDrugPhase.Heavy : WGDrugPhase.Light;
            if (family != WGDrugFamily.Nicotine && _drugs.FamilyPhase(high, family) >= least)
                return true;
        }

        return false;
    }

    /// <summary>Whether someone is stunned, knocked over or down from their wounds, which ends most powers.</summary>
    public bool IsDown(EntityUid uid)
    {
        return HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
               || TryComp<WolfmedConsciousnessComponent>(uid, out var consciousness) && consciousness.State != WolfmedConsciousness.Up;
    }

    /// <summary>
    /// Whether a Skrell has no free hand or is too far away to lay it on someone. Ask this before anything about the other
    /// person, so that nobody learns from across a room who is dead, who plays dead or who has no player.
    /// </summary>
    public string? CannotTouch(EntityUid uid, EntityUid target, WGSkrellPowerNumbers numbers)
    {
        if (!_hands.TryGetEmptyHand(uid, out _))
            return Loc.GetString("wg-skrell-mind-hand");

        return uid == target || _interaction.InRangeUnobstructed(uid, target, Math.Min(numbers.Reach, Touch))
            ? null
            : Loc.GetString("wg-skrell-mind-far");
    }

    /// <summary>Whether someone is on their own feet, as anyone can see. Not in a seat, where the dead sit up too.</summary>
    public bool IsUpright(EntityUid uid)
    {
        return !_standing.IsDown(uid) && CompOrNull<BuckleComponent>(uid)?.Buckled != true;
    }

    /// <summary>How much water someone has left. None for a body that never drinks.</summary>
    public float GetWater(EntityUid uid)
    {
        return CompOrNull<ThirstComponent>(uid)?.CurrentThirst ?? 0f;
    }

    /// <summary>Takes water for one use of a power. Check <see cref="CanUse"/> first.</summary>
    public void Pay(EntityUid uid, float water)
    {
        if (TryComp<ThirstComponent>(uid, out var thirst))
            _thirst.ModifyThirst(uid, thirst, -water);
    }

    /// <summary>
    /// Takes the water for holding a power open for a while on this many people. False if that leaves them under their
    /// reserve, and then it has to end.
    /// </summary>
    public bool PayToHold(Entity<WGSkrellMindComponent?> ent, WGSkrellPower power, TimeSpan time, int people = 1)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !ent.Comp.Powers.TryGetValue(power, out var numbers))
            return false;

        Pay(ent, numbers.WaterPerMinute * people * (float) time.TotalMinutes);
        return GetWater(ent) >= ent.Comp.Reserve;
    }

    /// <summary>Betters one power of this one Skrell. Listening to a relic and answering it count as one.</summary>
    public void Deepen(Entity<WGSkrellMindComponent?> ent, WGSkrellPower power, WGSkrellDeepening kind)
    {
        Change(power);
        if (power == WGSkrellPower.HearRelic)
            Change(WGSkrellPower.AnswerRelic);

        return;

        void Change(WGSkrellPower which)
        {
            if (GetNumbers(ent, which) is not { } numbers)
                return;

            switch (kind)
            {
                case WGSkrellDeepening.Reach:
                    numbers.Reach *= 1.25f;
                    break;
                case WGSkrellDeepening.Water:
                    numbers.Water *= 0.75f;
                    numbers.WaterPerMinute *= 0.75f;
                    break;
                case WGSkrellDeepening.People:
                    numbers.People++;
                    break;
                case WGSkrellDeepening.Wait:
                    numbers.Wait *= 0.75;
                    break;
            }
        }
    }

    /// <summary>Starts the wait before the power can be used again, on the body and on its button.</summary>
    public void StartWait(Entity<WGSkrellMindComponent?> ent, WGSkrellPower power)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !ent.Comp.Powers.TryGetValue(power, out var numbers) || numbers.Wait <= TimeSpan.Zero)
            return;

        ent.Comp.ReadyAt[power] = _timing.CurTime + numbers.Wait;
        _actions.SetCooldown(ent.Comp.Actions.GetValueOrDefault(power), numbers.Wait);
    }
}

/// <summary>What closes someone's mind to others.</summary>
public enum WGMindCut : byte
{
    Out,
    Asleep,
    Cuffed,
    Drugged,
}
