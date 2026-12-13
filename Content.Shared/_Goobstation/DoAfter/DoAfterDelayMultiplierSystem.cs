using Content.Shared._Shitmed.Cybernetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;

namespace Content.Shared._Goobstation.DoAfter;

public sealed class DoAfterDelayMultiplierSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DoAfterDelayMultiplierComponent, GetDoAfterDelayMultiplierEvent>(OnGetMultiplier);
        SubscribeLocalEvent<DoAfterDelayMultiplierComponent, BodyPartRelayedEvent<GetDoAfterDelayMultiplierEvent>>(
            OnGetBodyPartMultiplier);
    }

    [Dependency] private SharedBodySystem _wgBody = default!; // WOLFGATE(BodyRig)

    private void OnGetBodyPartMultiplier(Entity<DoAfterDelayMultiplierComponent> ent,
        ref BodyPartRelayedEvent<GetDoAfterDelayMultiplierEvent> args)
    {
        // WOLFGATE(BodyRig) START: each hand multiplies, so a custom body's many count together as two
        // if (TryComp(ent, out CyberneticsComponent? cybernetics) && cybernetics.Disabled)
        //     args.Args.Multiplier *= 10f;
        //
        // args.Args.Multiplier *= ent.Comp.Multiplier;
        var multiplier = ent.Comp.Multiplier;
        if (TryComp(ent, out CyberneticsComponent? cybernetics) && cybernetics.Disabled)
            multiplier *= 10f;

        if (CompOrNull<BodyPartComponent>(ent)?.Body is { } body && _wgBody.WgHandShare(body) is var share and < 1f)
            multiplier = MathF.Pow(multiplier, share);

        args.Args.Multiplier *= multiplier;
        // WOLFGATE END
    }

    private void OnGetMultiplier(Entity<DoAfterDelayMultiplierComponent> ent, ref GetDoAfterDelayMultiplierEvent args)
    {
        args.Multiplier *= ent.Comp.Multiplier;
    }
}

public sealed class GetDoAfterDelayMultiplierEvent(float multiplier = 1f) : EntityEventArgs, IBodyPartRelayEvent
{
    public float Multiplier = multiplier;

    public BodyPartType TargetBodyPart => BodyPartType.Hand;
}