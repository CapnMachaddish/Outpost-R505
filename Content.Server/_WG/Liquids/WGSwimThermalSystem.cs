using Content.Server._WG.Warmth;
using Content.Shared._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Examine;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>
/// Sets each <see cref="WGSwimThermalComponent"/> swimmer's speed and stamina multipliers from the water around it,
/// the moment it touches new water and once a second while it swims, so a pool warming up or a suit going on is felt.
/// </summary>
public sealed partial class WGSwimThermalSystem : EntitySystem
{
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGSeaSpillSystem _liquids = default!;
    [Dependency] private WGWarmthSystem _warmth = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSwimThermalComponent, WGLiquidContactEvent>(OnContact);
        SubscribeLocalEvent<WGSwimThermalComponent, ExaminedEvent>(OnExamined);
    }

    private void OnContact(Entity<WGSwimThermalComponent> ent, ref WGLiquidContactEvent args)
    {
        Sample(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;
        _next = _timing.CurTime + Interval;

        var query = EntityQueryEnumerator<WGSwimThermalComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_water.Swimming(uid))
                Sample((uid, comp));
        }
    }

    /// <summary>Read the water at the body and apply it. A sealed suit gives 1; with no reading the last one is kept. Public for tests.</summary>
    public void Sample(Entity<WGSwimThermalComponent> ent)
    {
        // Checked first: a body strapped into a chair has no immersion reading, but a suit still seals it.
        if (_warmth.Sealed(ent))
            Apply(ent, 1f, 1f);
        else if (_liquids.Immersion(ent, out _) is { } kelvin)
            Apply(ent, kelvin - Atmospherics.T0C);
    }

    /// <summary>Set the multipliers for water at this temperature, as if the body swam in it. Public for tests.</summary>
    public void Apply(Entity<WGSwimThermalComponent> ent, float celsius)
    {
        Apply(ent, WGSwimThermal.Evaluate(ent.Comp.Speed, celsius), WGSwimThermal.Evaluate(ent.Comp.Effort, celsius));
    }

    private void Apply(Entity<WGSwimThermalComponent> ent, float speed, float effort)
    {
        if (MathF.Abs(ent.Comp.CurrentSpeed - speed) < 0.001f && MathF.Abs(ent.Comp.CurrentEffort - effort) < 0.001f)
            return;

        ent.Comp.CurrentSpeed = speed;
        ent.Comp.CurrentEffort = effort;
        Dirty(ent);
        if (HasComp<MovementSpeedModifierComponent>(ent))
            _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnExamined(Entity<WGSwimThermalComponent> ent, ref ExaminedEvent args)
    {
        if (args.Examiner != ent.Owner || !args.IsInDetailsRange || !_water.Swimming(ent))
            return;

        var text = ent.Comp.CurrentSpeed > 1.005f ? ent.Comp.FasterText
            : ent.Comp.CurrentSpeed < 0.995f ? ent.Comp.SlowerText
            : null;
        if (text != null)
            args.PushMarkup(Loc.GetString(text));
    }
}
