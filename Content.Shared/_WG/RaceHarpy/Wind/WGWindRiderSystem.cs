using System.Numerics;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._WG.RaceHarpy.Wind;

/// <summary>Carries whoever rides the wind along with it. Shared, so the rider's own client predicts the drift.</summary>
public sealed partial class WGWindRiderSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWindRiderComponent, BeforeStaminaDamageEvent>(OnStamina);
    }

    /// <summary>The wind holds it up, but it is no rest.</summary>
    private void OnStamina(Entity<WGWindRiderComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (ent.Comp.Riding && args.Value < 0f)
            args.Cancelled = true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGWindRiderComponent, CEZFlyerComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var rider, out var flyer, out var body))
        {
            // A client only moves what it predicts, which is its own body.
            if (!rider.Riding || !flyer.Active || rider.Drift == Vector2.Zero || _net.IsClient && !body.Predict)
                continue;

            var speed = rider.Drift.Length();
            var way = rider.Drift / speed;
            var missing = speed - Vector2.Dot(body.LinearVelocity, way);
            if (missing > 0f)
                _physics.SetLinearVelocity(uid, body.LinearVelocity + way * MathF.Min(missing, rider.Pull * frameTime), body: body);
        }
    }

    /// <summary>Says whether the wind holds it up, and how hard it blows.</summary>
    public void SetRiding(Entity<WGWindRiderComponent> ent, bool riding, Vector2 wind)
    {
        var strength = wind.Length();
        var drift = riding && strength > 0f
            ? wind / strength * MathF.Min(strength * ent.Comp.DriftShare, ent.Comp.MaxDrift)
            : Vector2.Zero;
        if (ent.Comp.Riding == riding && ent.Comp.Drift == drift)
            return;

        ent.Comp.Riding = riding;
        ent.Comp.Drift = drift;
        Dirty(ent);
    }

    /// <summary>Notes the action it was given.</summary>
    public void SetAction(Entity<WGWindRiderComponent> ent, EntityUid? action)
    {
        ent.Comp.ActionEntity = action;
    }
}