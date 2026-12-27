using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Shared._WG.ShiftEnd;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.ShiftEnd;

/// <summary>
/// Puts a pulsing, shimmering glow on the action bar button that reopens the shift-end panel, for as long as a button
/// holds that action.
/// </summary>
public sealed partial class WGShiftEndActionGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>How often the action bar is searched for the button; the glow itself animates every frame.</summary>
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(0.5);

    private TimeSpan _nextSearch;
    private readonly List<ActionButton> _add = new();
    private readonly List<WGShiftEndActionGlow> _remove = new();

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_timing.RealTime < _nextSearch)
            return;

        _nextSearch = _timing.RealTime + SearchInterval;

        // Changed after the walk, so no control's children change while they are being read.
        Search(_ui.RootControl);
        foreach (var button in _add)
            button.AddChild(new WGShiftEndActionGlow(this, button));
        foreach (var glow in _remove)
            glow.Orphan();

        _add.Clear();
        _remove.Clear();
    }

    private void Search(Control control)
    {
        foreach (var child in control.Children)
        {
            if (child is ActionButton button)
            {
                var glow = FindGlow(button);
                if (IsPanelAction(button.ActionId))
                {
                    if (glow == null)
                        _add.Add(button);
                }
                else if (glow != null)
                {
                    _remove.Add(glow);
                }

                continue;
            }

            Search(child);
        }
    }

    private static WGShiftEndActionGlow? FindGlow(ActionButton button)
    {
        foreach (var child in button.Children)
        {
            if (child is WGShiftEndActionGlow glow)
                return glow;
        }

        return null;
    }

    /// <summary>Whether an action is the one that reopens the shift-end panel.</summary>
    public bool IsPanelAction(EntityUid? action)
    {
        return action is { } uid
               && TryComp(uid, out MetaDataComponent? meta)
               && meta.EntityPrototype?.ID == WGShiftEndCommands.PanelAction;
    }
}
