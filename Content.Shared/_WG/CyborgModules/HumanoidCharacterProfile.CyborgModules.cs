using System.Linq;
using Content.Shared._WG.CyborgModules;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>The start modules this character owns. Only the server adds to it.</summary>
    [DataField]
    public List<ProtoId<WGCyborgModulePrototype>> CyborgModules { get; set; } = new();

    /// <summary>The owned modules the character was given for nothing, which sell for nothing. Only the server adds to it.</summary>
    [DataField]
    public List<ProtoId<WGCyborgModulePrototype>> CyborgModulesFree { get; set; } = new();

    /// <summary>The modules fitted at the start of a shift, first come first served while the cyborg has spare slots.</summary>
    [DataField]
    public List<ProtoId<WGCyborgModulePrototype>> CyborgModulesFitted { get; set; } = new();

    /// <summary>The modules the player asked to buy, bought by the server on the next save. Never stored.</summary>
    [DataField]
    public List<ProtoId<WGCyborgModulePrototype>> CyborgModuleOrder { get; set; } = new();

    /// <summary>The owned modules the player put up for sale, sold by the server on the next save. Never stored.</summary>
    [DataField]
    public List<ProtoId<WGCyborgModulePrototype>> CyborgModuleSales { get; set; } = new();

    /// <summary>Copy of this profile with the player's changes to its modules.</summary>
    public HumanoidCharacterProfile WithCyborgModuleDraft(IEnumerable<ProtoId<WGCyborgModulePrototype>> fitted,
        IEnumerable<ProtoId<WGCyborgModulePrototype>> order,
        IEnumerable<ProtoId<WGCyborgModulePrototype>> sales)
    {
        return new(this) { CyborgModulesFitted = fitted.ToList(), CyborgModuleOrder = order.ToList(), CyborgModuleSales = sales.ToList() };
    }

    /// <summary>
    /// Copy of this profile that owns these modules and fits these, with nothing left to buy or sell. Unless told which
    /// are free, the ones it still owns stay as they were.
    /// </summary>
    public HumanoidCharacterProfile WithCyborgModules(IEnumerable<ProtoId<WGCyborgModulePrototype>> owned,
        IEnumerable<ProtoId<WGCyborgModulePrototype>> fitted,
        IEnumerable<ProtoId<WGCyborgModulePrototype>>? free = null)
    {
        var kept = owned.Distinct().ToList();
        return new(this)
        {
            CyborgModules = kept,
            CyborgModulesFree = (free ?? CyborgModulesFree).Where(kept.Contains).Distinct().ToList(),
            CyborgModulesFitted = fitted.Where(kept.Contains).Distinct().ToList(),
            CyborgModuleOrder = new(),
            CyborgModuleSales = new(),
        };
    }

    /// <summary>
    /// Copy of this profile as the server will most likely save it, for the client to go on with until it hears back.
    /// The orders and sales are gone, so a second save doesn't repeat them.
    /// </summary>
    public HumanoidCharacterProfile WithCyborgModulesSent()
    {
        return WithCyborgModules(CyborgModules.Concat(CyborgModuleOrder).Except(CyborgModuleSales), CyborgModulesFitted);
    }

    private void CopyCyborgModules(HumanoidCharacterProfile other)
    {
        CyborgModules = new(other.CyborgModules);
        CyborgModulesFree = new(other.CyborgModulesFree);
        CyborgModulesFitted = new(other.CyborgModulesFitted);
        CyborgModuleOrder = new(other.CyborgModuleOrder);
        CyborgModuleSales = new(other.CyborgModuleSales);
    }

    private bool CyborgModulesEqual(HumanoidCharacterProfile other)
    {
        return CyborgModules.ToHashSet().SetEquals(other.CyborgModules)
               && CyborgModulesFree.ToHashSet().SetEquals(other.CyborgModulesFree)
               && CyborgModulesFitted.SequenceEqual(other.CyborgModulesFitted)
               && CyborgModuleOrder.ToHashSet().SetEquals(other.CyborgModuleOrder)
               && CyborgModuleSales.ToHashSet().SetEquals(other.CyborgModuleSales);
    }

    private void EnsureCyborgModulesValid(IPrototypeManager proto)
    {
        // Crafted network data can deliver null.
        CyborgModules = WGCyborgModuleRules.Known(CyborgModules, proto);
        CyborgModulesFree = WGCyborgModuleRules.Known(CyborgModulesFree, proto).Where(CyborgModules.Contains).ToList();
        CyborgModuleSales = WGCyborgModuleRules.Known(CyborgModuleSales, proto).Where(CyborgModules.Contains).ToList();
        CyborgModuleOrder = WGCyborgModuleRules.Known(CyborgModuleOrder, proto).Where(id => !CyborgModules.Contains(id)).ToList();
        CyborgModulesFitted = WGCyborgModuleRules.Known(CyborgModulesFitted, proto)
            .Where(id => CyborgModules.Contains(id) && !CyborgModuleSales.Contains(id) || CyborgModuleOrder.Contains(id))
            .ToList();
    }
}
