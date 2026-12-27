using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Intimacy;

/// <summary>Owner-only data for movement prediction, metabolism and the local belly overlay.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true, excludeReplays: true)]
public sealed partial class PregnancyStageComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField] public byte Stage;
    [AutoNetworkedField] public bool Effects;

    /// <summary>How full of eggs they are for the size of their body, from 0 to 3.</summary>
    [AutoNetworkedField] public byte Fullness;

    private int Steps => Effects ? Math.Clamp(Stage - 1, 0, 3) : 0;

    /// <summary>Natural hunger drain multiplier.</summary>
    public float Hunger => 1f + Steps * 0.1f;

    /// <summary>Natural thirst drain multiplier.</summary>
    public float Thirst => 1f + Steps * 0.05f;

    /// <summary>Passive stamina recovery multiplier.</summary>
    public float Recovery => 1f - Steps * 0.05f;

    /// <summary>Speed drops by three percent per stage after the second, or by how full of eggs they are if that is more.</summary>
    public float Speed => Math.Min(1f - Math.Max(0, Steps - 1) * 0.03f, !Effects ? 1f : Fullness switch
    {
        0 => 1f,
        1 => 0.9f,
        2 => 0.8f,
        _ => 0.65f,
    });
}

/// <summary>Apply the same speed multiplier on the server and the predicting client.</summary>
public sealed class PregnancyMovementSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PregnancyStageComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
    }

    private static void OnSpeed(Entity<PregnancyStageComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(ent.Comp.Speed);
    }
}
