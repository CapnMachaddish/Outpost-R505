using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Shitmed.BodyEffects;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared.Body.Part;
using Content.Shared.Damage.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>On a surgery: only for a torso or head carrying an upgrade augment.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGAugmentExtractConditionComponent : Component;

/// <summary>On a surgery step: takes one upgrade augment out of the part. Done once the part carries none.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGAugmentExtractStepComponent : Component;

/// <summary>
/// Which upgrade augments a torso or head carries, and taking one out. The surgery window runs the checks on the
/// client; the server's step hands back the spent autosurgeon.
/// </summary>
public sealed class WGAugmentExtractionSystem : EntitySystem
{
    [Dependency] private AutoSurgeonSystem _autoSurgeon = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAugmentExtractConditionComponent, SurgeryValidEvent>(OnValid);
        SubscribeLocalEvent<WGAugmentExtractStepComponent, SurgeryStepCompleteCheckEvent>(OnCheck);
    }

    private void OnValid(Entity<WGAugmentExtractConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (Upgrades(args.Part).Count == 0)
            args.Cancelled = true;
    }

    private void OnCheck(Entity<WGAugmentExtractStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (Upgrades(args.Part).Count > 0)
            args.Cancelled = true;
    }

    /// <summary>The upgrade augments a torso or head carries, with the autosurgeon that fits each.</summary>
    public List<(WGAugmentPrototype Augment, AutoSurgeonComponent Surgeon)> Upgrades(EntityUid part)
    {
        var found = new List<(WGAugmentPrototype, AutoSurgeonComponent)>();
        if (!TryComp<BodyPartComponent>(part, out var comp) || comp.PartType is not (BodyPartType.Torso or BodyPartType.Head))
            return found;

        foreach (var augment in _proto.EnumeratePrototypes<WGAugmentPrototype>())
        {
            if (augment.Kind != WGAugmentKind.Upgrade
                || augment.Autosurgeon is not { } id
                || !_proto.TryIndex(id, out var entity)
                || !entity.TryComp(out AutoSurgeonComponent? surgeon, _factory)
                || surgeon.NewPartProto != null
                || surgeon.TargetOrgan != null
                || surgeon.TargetBodyPart != comp.PartType
                || surgeon.ComponentsToUser is not { Count: > 0 }
                || !_autoSurgeon.WgHasUpgrade(part, surgeon))
                continue;

            found.Add((augment, surgeon));
        }

        return found;
    }

    /// <summary>Takes an upgrade out of a part: off the part's list, and what it gave the body off the body.</summary>
    public void Remove(Entity<BodyPartComponent> part, AutoSurgeonComponent surgeon)
    {
        if (surgeon.ComponentsToUser is not { } toUser || part.Comp.OnAdd is not { } onAdd)
            return;

        // A copy: the list may be the one the autosurgeon handed over.
        var left = new ComponentRegistry(onAdd);
        TryComp<BodyPartEffectComponent>(part, out var effect);
        foreach (var (key, data) in toUser)
        {
            left.Remove(key);
            effect?.Active.Remove(key);
            if (part.Comp.Body is not { } body)
                continue;

            // The buff is shared with medicine such as potassium iodide: take off only this upgrade's modifiers.
            if (data.Component is DamageProtectionBuffComponent given
                && TryComp<DamageProtectionBuffComponent>(body, out var buff))
            {
                foreach (var modifier in given.Modifiers.Keys)
                    buff.Modifiers.Remove(modifier);
                if (buff.Modifiers.Count == 0)
                    RemComp(body, buff);
                continue;
            }

            RemComp(body, data.Component.GetType());
        }

        part.Comp.OnAdd = left;
        Dirty(part);
        _autoSurgeon.WgSyncUpgradeKeys(part);
    }
}
