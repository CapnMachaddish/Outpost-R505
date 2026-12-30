using Content.Shared._WG.CharacterSize;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;

namespace Content.Shared.Movement.Pulling.Systems;

public sealed partial class PullingSystem
{
    [Dependency] private SharedCharacterSizeSystem _sizes = default!;

    /// <summary>Pulling and the haul frame that cancels it must use exactly the same modifiers.</summary>
    public (float Walk, float Sprint) WgDragModifiers(EntityUid uid, PullerComponent puller, EntityUid load)
    {
        var (walk, sprint) = TryComp<HeldSpeedModifierComponent>(load, out var held)
            ? _clothingMoveSpeed.GetHeldMovementSpeedModifiers(load, held)
            : (puller.WalkSpeedModifier, puller.SprintSpeedModifier);
        return _sizes.Drag(uid, load, walk, sprint);
    }
}
