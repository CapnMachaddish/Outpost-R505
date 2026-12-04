using System.Linq;
using Content.Shared._WG.LimbTargeting;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Robust.Shared.Prototypes;

namespace Content.Shared._Goobstation.Autosurgeon;

public sealed partial class AutoSurgeonSystem
{
    /// <summary>
    /// The part or organ an upgrading autosurgeon works on in a body, if it has one. Of several limbs it is the first,
    /// in the order they are aimed at, that doesn't have the upgrade yet.
    /// </summary>
    public EntityUid? WgUpgradeTarget(EntityUid body, AutoSurgeonComponent surgeon)
    {
        var target = surgeon.TargetOrgan == null
            ? _body.GetBodyChildrenOfType(body, surgeon.TargetBodyPart, symmetry: surgeon.TargetBodyPartSymmetry)
                .OrderBy(part => WgHasUpgrade(part.Id, surgeon))
                .ThenBy(part => CompOrNull<WGLimbComponent>(part.Id)?.Order ?? 0)
                .FirstOrDefault().Id
            : _body.GetBodyOrgans(body).FirstOrDefault(organ => organ.Component.SlotId == surgeon.TargetOrgan).Id;
        return target.Valid ? target : null;
    }

    /// <summary>
    /// Gives a body the upgrade an autosurgeon installs, as if it had been used on it; in <paramref name="part"/> if
    /// that is given.
    /// </summary>
    public bool WgApplyUpgrade(EntityUid body, AutoSurgeonComponent surgeon, EntityUid? part = null)
    {
        if (surgeon.NewPartProto != null || (part ?? WgUpgradeTarget(body, surgeon)) is not { } target)
            return false;

        var added = AddComponents(target, surgeon.ComponentsToPart);
        if (added != null && added.Count == 0)
            return false;

        // A copy: the handlers keep the registry on the part, and this one may belong to a prototype.
        var toUser = surgeon.ComponentsToUser == null ? null : new ComponentRegistry(surgeon.ComponentsToUser);
        if (surgeon.TargetOrgan == null)
            HandleBodyPart(body, target, toUser);
        else
            HandleOrgan(body, target, toUser);
        return true;
    }

    /// <summary>Whether a part or organ carries the upgrade an autosurgeon installs.</summary>
    public bool WgHasUpgrade(EntityUid target, AutoSurgeonComponent surgeon)
    {
        if (surgeon.NewPartProto != null)
            return false;

        if (surgeon.ComponentsToPart != null
            && surgeon.ComponentsToPart.Keys.Any(name => !HasComp(target, _componentFactory.GetRegistration(name).Type)))
            return false;

        if (surgeon.ComponentsToUser is not { Count: > 0 } toUser)
            return surgeon.ComponentsToPart is { Count: > 0 };

        var onAdd = surgeon.TargetOrgan == null
            ? CompOrNull<BodyPartComponent>(target)?.OnAdd
            : CompOrNull<OrganComponent>(target)?.OnAdd;
        return onAdd != null && toUser.Keys.All(onAdd.ContainsKey);
    }
}
