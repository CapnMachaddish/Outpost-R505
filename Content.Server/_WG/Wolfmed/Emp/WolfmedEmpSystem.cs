using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfmed.Emp;

/// <summary>
/// An EMP burns out machine tissue: cybernetic limbs on anyone, and every part of an IPC or other chassis. Cyberware
/// in a body also feeds the pulse back: each cybernetic organ loses health, and the head takes pain for every piece
/// fitted, double for implants wired into the brainstem or spine.
/// </summary>
/// <remarks>
/// The pulse reaches body parts one at a time (the EMP lookup includes contained entities), so parts are collected
/// per body and resolved together at the end of the tick. That is what lets one pulse share a per-body budget: a
/// whole chassis takes a hard hit rather than ten separate ones, and a single cybernetic arm takes it all. After that
/// the body takes no more from pulses for wolfmed.emp_body_interval, so a burst of EMP rounds counts as one hit.
/// </remarks>
public sealed partial class WolfmedEmpSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private OrganHealthSystem _organHealth = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;
    [Dependency] private Content.Server._WG.Wolfmed.Gore.WolfmedMachineSparkSystem _sparks = default!;

    private static readonly ProtoId<DamageTypePrototype> Shock = "Shock";

    private readonly Dictionary<EntityUid, List<EntityUid>> _pending = new();

    /// <summary>Bodies a pulse reached this tick, for the cyberware feedback; one pulse or several count once.</summary>
    private readonly HashSet<EntityUid> _feedback = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WoundableComponent, EmpPulseEvent>(OnEmpPulse);
        SubscribeLocalEvent<BodyComponent, EmpPulseEvent>(OnBodyEmpPulse);
    }

    private void OnBodyEmpPulse(Entity<BodyComponent> body, ref EmpPulseEvent args)
    {
        if (HasComp<WoundHostComponent>(body))
            _feedback.Add(body);
    }

    private void OnEmpPulse(Entity<WoundableComponent> part, ref EmpPulseEvent args)
    {
        if (_config.GetCVar(WolfmedCVars.EmpPartDamage) <= 0f ||
            _traits.IsOrganic(part.AsNullable()) ||
            CompOrNull<BodyPartComponent>(part)?.Body is not { } body ||
            !HasComp<WoundHostComponent>(body))
            return;

        args.Affected = true;
        if (!_pending.TryGetValue(body, out var parts))
            _pending[body] = parts = new List<EntityUid>();

        if (!parts.Contains(part))
            parts.Add(part);
    }

    public override void Update(float frameTime)
    {
        DropRecovering();
        if (_feedback.Count > 0)
        {
            var reached = new List<EntityUid>(_feedback);
            _feedback.Clear();
            foreach (var body in reached)
            {
                Feedback(body);
            }
        }

        if (_pending.Count == 0)
            return;

        var perPart = _config.GetCVar(WolfmedCVars.EmpPartDamage);
        var perBody = _config.GetCVar(WolfmedCVars.EmpBodyDamage);
        var shock = _prototypes.Index(Shock);

        // Snapshot: the damage below can detach or destroy parts, and nothing may add to the map mid-walk.
        var bodies = new List<KeyValuePair<EntityUid, List<EntityUid>>>(_pending);
        _pending.Clear();

        foreach (var (body, parts) in bodies)
        {
            if (TerminatingOrDeleted(body) || parts.Count == 0)
                continue;

            var amount = perBody > 0f ? MathF.Min(perPart, perBody / parts.Count) : perPart;
            if (amount <= 0f)
                continue;

            foreach (var part in parts)
            {
                if (TerminatingOrDeleted(part))
                    continue;

                _routing.TryApplyPartDamage(body, part, new DamageSpecifier(shock, FixedPoint2.New(amount)),
                    ignoreResistances: true);
            }

            // A pulse also switches cybernetics off without wounding them; the spark system has to look either way.
            _sparks.QueueRefresh(body);
        }
    }

    /// <summary>Takes out the bodies an earlier pulse hurt too recently, and starts the wait for the rest.</summary>
    private void DropRecovering()
    {
        if (_feedback.Count == 0 && _pending.Count == 0)
            return;

        var interval = TimeSpan.FromSeconds(_config.GetCVar(WolfmedCVars.EmpBodyInterval));
        var reached = new HashSet<EntityUid>(_feedback);
        reached.UnionWith(_pending.Keys);
        foreach (var body in reached)
        {
            if (TerminatingOrDeleted(body))
                continue;

            if (TryComp(body, out WolfmedEmpRecoveryComponent? recovery) && _timing.CurTime < recovery.NextHit)
            {
                _feedback.Remove(body);
                // The pulse still switched its cybernetics off, which the spark system has to look at.
                if (_pending.Remove(body))
                    _sparks.QueueRefresh(body);
                continue;
            }

            recovery ??= AddComp<WolfmedEmpRecoveryComponent>(body);
            recovery.NextHit = _timing.CurTime + interval;
        }
    }

    /// <summary>The pulse's feedback through a body's cyberware: organ damage and pain in the head.</summary>
    private void Feedback(EntityUid body)
    {
        if (TerminatingOrDeleted(body))
            return;

        var organDamage = _config.GetCVar(WolfmedCVars.EmpCyberOrganDamage);
        var count = 0;
        foreach (var (organ, _) in _body.GetBodyOrgans(body))
        {
            if (!HasComp<CyberneticsComponent>(organ))
                continue;

            count++;
            if (organDamage > 0f && TryComp(organ, out WolfmedOrganComponent? health) && health.Health > FixedPoint2.Zero)
                _organHealth.ChangeHealth((organ, health), -FixedPoint2.New(organDamage));
        }

        foreach (var (part, _) in _body.GetBodyChildren(body))
        {
            if (HasComp<CyberneticsComponent>(part))
                count++;
        }

        if (HasComp<WGPainEditorComponent>(body))
            count += 2;
        if (HasComp<WGReflexBoosterComponent>(body))
            count += 2;

        var pain = MathF.Min(count * _config.GetCVar(WolfmedCVars.EmpCyberPain), _config.GetCVar(WolfmedCVars.EmpCyberPainMax));
        if (pain <= 0f)
            return;

        // Set rather than changed: the gain modifiers (a pain inhibitor among them) are what the pulse just shorted.
        foreach (var (head, _) in _body.GetBodyChildrenOfType(body, BodyPartType.Head))
        {
            _pain.SetPain(head, _pain.GetRawPain(head) + FixedPoint2.New(pain));
            break;
        }
    }
}
