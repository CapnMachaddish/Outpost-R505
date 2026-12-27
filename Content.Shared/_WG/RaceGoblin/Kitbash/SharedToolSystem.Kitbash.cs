using Content.Shared.Tools.Components;

namespace Content.Shared.Tools.Systems;

public abstract partial class SharedToolSystem
{
    /// <summary>Has one tool do the job of another, at a share of its speed. Both keep their own components.</summary>
    public void WgActAs(EntityUid uid, EntityUid other, float speed)
    {
        if (!TryComp<ToolComponent>(uid, out var tool) || !TryComp<ToolComponent>(other, out var from))
            return;

        tool.Qualities = from.Qualities;
        tool.SpeedModifier = from.SpeedModifier * speed;
        tool.UseSound = from.UseSound;
    }
}
