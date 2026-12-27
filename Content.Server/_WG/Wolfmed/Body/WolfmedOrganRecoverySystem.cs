using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.EntityEffects;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Wolfmed.Body;

/// <summary>
/// Flesh organs that still work mend: slowly by themselves while only lightly damaged, faster asleep or in a healing
/// bed, and at any damage under cryoxadone (<see cref="WolfmedMendOrgansEvent"/>). The brain, failed organs,
/// cybernetic organs and a chassis's are left to surgery and parts.
/// </summary>
public sealed partial class WolfmedOrganRecoverySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OrganHealthSystem _organs = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WolfmedConcussionSystem _concussion = default!;
    [Dependency] private WolfmedShutdownSystem _shutdown = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;

    // Long enough that the slowest rate still moves FixedPoint2's hundredths each tick.
    private const float TickSeconds = 10f;

    private float _accumulator;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WoundHostComponent, WolfmedMendOrgansEvent>(OnMend);
    }

    private void OnMend(Entity<WoundHostComponent> body, ref WolfmedMendOrgansEvent args)
    {
        if (args.Amount <= FixedPoint2.Zero)
            return;

        foreach (var organ in GetMendable(body, 0f))
        {
            _organs.ChangeHealth(organ, args.Amount);
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        _accumulator += frameTime;
        if (_accumulator < TickSeconds)
            return;

        var elapsed = _accumulator;
        _accumulator = 0f;

        var rate = _config.GetCVar(WolfmedCVars.OrganRecoveryRate);
        if (rate <= 0f)
            return;

        var above = Math.Clamp(_config.GetCVar(WolfmedCVars.OrganRecoveryAbove), 0f, 1f);
        var rest = MathF.Max(1f, _config.GetCVar(WolfmedCVars.OrganRecoveryRestMultiplier));

        var query = EntityQueryEnumerator<WoundHostComponent, BodyComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (_mobState.IsDead(uid))
                continue;

            var mend = new WGNaturalMendAttemptEvent();
            RaiseLocalEvent(uid, ref mend);
            if (mend.Cancelled)
                continue;

            var amount = FixedPoint2.New(rate * elapsed * (_concussion.IsResting(uid) ? rest : 1f));
            if (amount <= FixedPoint2.Zero)
                continue;

            foreach (var organ in GetMendable(uid, above))
            {
                _organs.ChangeHealth(organ, amount);
            }
        }
    }

    /// <summary>
    /// The damaged, working flesh organs of this body at or above <paramref name="above"/> of their max, buffered so a
    /// heal that moves an organ's band can't disturb the walk.
    /// </summary>
    public List<Entity<WolfmedOrganComponent>> GetMendable(EntityUid body, float above)
    {
        var mendable = new List<Entity<WolfmedOrganComponent>>();
        if (_shutdown.IsMechanical(body))
            return mendable;

        foreach (var (part, bodyPart) in _body.GetBodyChildren(body))
        {
            if (!_traits.IsOrganic(part))
                continue;

            foreach (var (organ, _) in _body.GetPartOrgans(part, bodyPart))
            {
                if (!TryComp(organ, out WolfmedOrganComponent? health) ||
                    health.Health <= FixedPoint2.Zero || health.Health >= health.MaxHealth ||
                    health.Fraction < above ||
                    HasComp<WolfmedBrainComponent>(organ) || HasComp<BrainComponent>(organ) ||
                    HasComp<CyberneticsComponent>(organ) ||
                    HasComp<WolfmedOrganFailedComponent>(organ))
                    continue;

                mendable.Add((organ, health));
            }
        }

        return mendable;
    }
}
