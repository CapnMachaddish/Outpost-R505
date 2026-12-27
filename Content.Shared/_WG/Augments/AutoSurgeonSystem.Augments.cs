using System.Linq;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Traits;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Shared._Goobstation.Autosurgeon;

public sealed partial class AutoSurgeonSystem
{
    [Dependency] private IPrototypeManager _wgProto = default!;
    [Dependency] private SharedPopupSystem _wgPopup = default!;
    [Dependency] private WGDamageBuffSystem _wgDamageBuffs = default!;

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
        if (HasComp<WGBioStatusComponent>(body) || surgeon.NewPartProto != null
            || (part ?? WgUpgradeTarget(body, surgeon)) is not { } target)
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

    /// <summary>Recheck genetic incompatibility before a delayed replacement removes the old tissue.</summary>
    private bool WgRefusesBio(Entity<AutoSurgeonComponent> surgeon, EntityUid body, EntityUid user)
    {
        if (!HasComp<WGBioStatusComponent>(body))
            return false;

        _wgPopup.PopupClient(Loc.GetString("wg-bio-refuse-hardware"), surgeon, user);
        return true;
    }

    /// <summary>
    /// Whether an augment's autosurgeon refuses a body, telling the user why: an implant made for flesh won't go in a
    /// synthetic part, nor one made for a chassis in flesh, as in the creator.
    /// </summary>
    public bool WgRefusesHost(Entity<AutoSurgeonComponent> surgeon, EntityUid body, EntityUid user)
    {
        if (WgRefusesBio(surgeon, body, user))
            return true;

        if (Prototype(surgeon)?.ID is not { } id || WgUpgradeTarget(body, surgeon.Comp) is not { } target)
            return false;

        var operation = new WGOperationAttemptEvent(user, target, null);
        RaiseLocalEvent(body, ref operation);
        if (operation.Cancelled)
            return true;

        foreach (var augment in _wgProto.EnumeratePrototypes<WGAugmentPrototype>())
        {
            if (augment.Autosurgeon != id || WGAugmentRules.HostFits(augment, WgSynthetic(target)))
                continue;

            var message = augment.Host == WGAugmentHost.Organic ? "wg-autosurgeon-needs-organic" : "wg-autosurgeon-needs-synthetic";
            _wgPopup.PopupClient(Loc.GetString(message, ("surgeon", surgeon.Owner)), surgeon, user);
            return true;
        }

        return false;
    }

    /// <summary>Whether a part or organ is synthetic: cyberware, or built to take damage as a machine does.</summary>
    private bool WgSynthetic(EntityUid target)
    {
        if (HasComp<CyberneticsComponent>(target))
            return true;

        return TryComp<DamageableComponent>(target, out var damageable)
               && damageable.DamageContainerID is { } container
               && container.Id != "Biological"
               && container.Id != "OrganicPart";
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

        if (surgeon.TargetOrgan == null && TryComp<WGPartUpgradeKeysComponent>(target, out var mirror))
            return toUser.Keys.All(mirror.Keys.Contains);

        var onAdd = surgeon.TargetOrgan == null
            ? CompOrNull<BodyPartComponent>(target)?.OnAdd
            : CompOrNull<OrganComponent>(target)?.OnAdd;
        return onAdd != null && toUser.Keys.All(onAdd.ContainsKey);
    }

    /// <summary>
    /// Copies a part's <c>OnAdd</c> keys to its networked mirror, after the server changes them, so the client sees the
    /// same upgrades.
    /// </summary>
    public void WgSyncUpgradeKeys(Entity<BodyPartComponent> part)
    {
        if (_netManager.IsClient)
            return;

        var mirror = EnsureComp<WGPartUpgradeKeysComponent>(part);
        mirror.Keys.Clear();
        if (part.Comp.OnAdd != null)
            mirror.Keys.UnionWith(part.Comp.OnAdd.Keys);
        Dirty(part, mirror);
    }
}
