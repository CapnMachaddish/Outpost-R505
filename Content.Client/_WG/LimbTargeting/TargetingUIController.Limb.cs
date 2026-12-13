using Content.Shared._Shitmed.Targeting;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Client._WG.Screentips;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Body.Part;
using Robust.Shared.Timing;

namespace Content.Client._Shitmed.UserInterface.Systems.Targeting;

public sealed partial class TargetingUIController
{
    /// <summary>What was last asked for, as the server's answer comes a moment later.</summary>
    private (TargetBodyPart Part, byte Limb) _wgAimed;

    /// <summary>How often the limbs under the cursor are named anew, in seconds.</summary>
    private const float WgHoverInterval = 0.1f;

    private float _wgHoverTime;

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _wgHoverTime += args.DeltaSeconds;
        if (_wgHoverTime < WgHoverInterval || _targetingComponent == null || TargetingControl is not { } control)
            return;

        _wgHoverTime = 0f;
        control.WgShowAim(_wgAimed.Part, _wgAimed.Limb, UIManager.GetUIController<ScreentipUIController>().Visible(out _) is { } body
            ? WgNames(body, _wgAimed.Part, _wgAimed.Limb)
            : null);
    }

    /// <summary>What a hit on a zone of a custom body lands on, as its player named it; null for any other body.</summary>
    public string? WgNames(EntityUid body, TargetBodyPart zone, byte limb)
    {
        if (!_entManager.HasComponent<WGLimbPlacesComponent>(body) || !SharedTargetingSystem.IsSelectable(zone))
            return null;

        var names = new List<string>();
        foreach (var part in _entManager.System<WoundTargetResolver>().Aimed(body, zone, limb, out var lost))
        {
            var name = _entManager.GetComponent<MetaDataComponent>(part).EntityName;
            if (_entManager.TryGetComponent(part, out BodyPartComponent? comp) && comp.PartType is BodyPartType.Torso or BodyPartType.Head)
                name = TargetingControl.WgPartName(comp.PartType == BodyPartType.Head ? TargetBodyPart.Head : TargetBodyPart.Torso);

            if (lost != null)
                name = Loc.GetString("wg-limb-targeting-lost", ("limb", lost), ("part", name));

            if (!names.Contains(name))
                names.Add(name);
        }

        return string.Join("\n", names);
    }

    /// <summary>The zone already targeted was picked again: aims at the next of its limbs.</summary>
    private void WgCycleLimb(TargetBodyPart part)
    {
        if (WGLimbTargeting.HasLimbs(part))
            WgSetLimb(part, WGLimbTargeting.Next(_wgAimed.Limb));
    }

    /// <summary>Aims at one limb of a zone, or at any with 0.</summary>
    public void WgAim(TargetBodyPart part, byte limb)
    {
        if (_playerManager.LocalEntity is not { } user
            || !_entManager.TryGetComponent<TargetingComponent>(user, out var targeting))
            return;

        if (targeting.Target != part || _wgAimed.Part != part)
            CycleTarget(part);

        // A body saved before zones were limited can have limbs past the ones that can be told apart: any of them, then.
        if (WGLimbTargeting.HasLimbs(part))
            WgSetLimb(part, limb > WGLimbTargeting.MaxLimb ? (byte) 0 : limb);
    }

    private void WgSetLimb(TargetBodyPart part, byte limb)
    {
        _wgAimed = (part, limb);
        _net.SendSystemNetworkMessage(new WGTargetLimbEvent(limb));
        TargetingControl?.WgShowAim(part, limb);
    }

    /// <summary>A zone was targeted anew, which aims at any of its limbs.</summary>
    private void WgTargeted(TargetBodyPart part)
    {
        _wgAimed = (part, 0);
        TargetingControl?.WgShowAim(part, 0);
    }

    /// <summary>Shows what a body just taken control of aims at.</summary>
    private void WgShowTarget(TargetingComponent targeting)
    {
        _wgAimed = (targeting.Target, targeting.Limb);
        TargetingControl?.WgShowAim(targeting.Target, targeting.Limb);
    }
}
