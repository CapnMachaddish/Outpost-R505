using System.Linq;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.CyborgModules;

/// <summary>Which bought modules go into which cyborg types, what they cost, and how they are stored.</summary>
public static class WGCyborgModuleRules
{
    /// <summary>
    /// How an owned module is stored in the profile's augment unlocks, and a switched-on one in its augments, where a
    /// rollback of a round already covers them.
    /// </summary>
    public const string Entry = "CyborgModule";

    /// <summary>What follows an owned module that was given for nothing.</summary>
    private const string FreeEntry = "Free";

    private const char EntrySeparator = ';';
    private const char FieldSeparator = ':';

    /// <summary>The most modules read from a profile a client sent.</summary>
    private const int MaxModules = 256;

    /// <summary>The cyborgs players can spawn as, for the types they can pick.</summary>
    private static readonly EntProtoId[] Chassis =
    [
        "BorgChassisSelectable",
        "BorgChassisSelectableTSF",
        "BorgChassisSelectablePDV",
        "BorgChassisSelectableWGViperGroup",
    ];

    /// <summary>What selling a module back pays, if it was paid for.</summary>
    public static int Refund(WGCyborgModulePrototype module) => module.Price * WGAugmentRules.RefundPercent / 100;

    /// <summary>What a character gets for a module it owns: nothing for one it was given.</summary>
    public static int Refund(HumanoidCharacterProfile profile, WGCyborgModulePrototype module)
    {
        return profile.CyborgModulesFree.Contains(module.ID) ? 0 : Refund(module);
    }

    /// <summary>Every module for sale, in the order the page lists them.</summary>
    public static List<WGCyborgModulePrototype> All(IPrototypeManager proto)
    {
        return proto.EnumeratePrototypes<WGCyborgModulePrototype>().OrderBy(module => module.Order).ThenBy(module => module.ID).ToList();
    }

    /// <summary>Every type a player's cyborg can pick, the civilian ones first.</summary>
    public static List<BorgTypePrototype> Types(IPrototypeManager proto, IComponentFactory factory)
    {
        var types = new List<BorgTypePrototype>();
        foreach (var chassis in Chassis)
        {
            if (!proto.TryIndex(chassis, out var entity) || !entity.TryComp(out BorgSwitchableTypeComponent? switchable, factory))
                continue;

            foreach (var type in switchable.TypeWhitelist)
            {
                if (proto.TryIndex(type, out var index))
                    types.Add(index);
            }
        }

        return types;
    }

    /// <summary>
    /// What becomes of each module when a cyborg picks a type: they go in in this order, until the type's spare slots
    /// are full.
    /// </summary>
    public static List<(WGCyborgModulePrototype Module, WGCyborgModuleFit Fit)> Evaluate(BorgTypePrototype type,
        IEnumerable<ProtoId<WGCyborgModulePrototype>> modules,
        IPrototypeManager proto,
        IComponentFactory factory)
    {
        var results = new List<(WGCyborgModulePrototype, WGCyborgModuleFit)>();
        var standard = type.DefaultModules.ToHashSet();
        var jobs = standard.SelectMany(module => Jobs(module, proto, factory)).ToHashSet();
        var slots = type.ExtraModuleCount;

        foreach (var id in modules)
        {
            if (proto.TryIndex(id, out var module))
                results.Add((module, Fit(module)));
        }

        return results;

        WGCyborgModuleFit Fit(WGCyborgModulePrototype module)
        {
            if (!TypeTakes(type, module.Module, proto, factory))
                return WGCyborgModuleFit.WrongType;
            if (standard.Contains(module.Module))
                return WGCyborgModuleFit.Standard;

            var replaced = module.Replaces is { } old && standard.Contains(old) ? old : (EntProtoId?) null;
            var freed = replaced is { } gone ? Jobs(gone, proto, factory) : new HashSet<string>();
            var own = Jobs(module.Module, proto, factory);
            if (own.Any(job => jobs.Contains(job) && !freed.Contains(job)))
                return WGCyborgModuleFit.Duplicate;

            if (replaced is { } removed)
            {
                standard.Remove(removed);
                jobs.ExceptWith(freed);
            }
            else if (slots <= 0)
            {
                return WGCyborgModuleFit.NoSlot;
            }
            else
            {
                slots--;
            }

            jobs.UnionWith(own);
            return WGCyborgModuleFit.Fits;
        }
    }

    /// <summary>Whether a type's own rules let a module in, slots aside.</summary>
    public static bool TypeTakes(BorgTypePrototype type, EntProtoId module, IPrototypeManager proto, IComponentFactory factory)
    {
        if (type.ModuleWhitelist?.Tags is not { } allowed)
            return true;

        if (!proto.TryIndex(module, out var entity) || !entity.TryComp(out TagComponent? tag, factory))
            return false;

        foreach (var own in tag.Tags)
        {
            if (allowed.Contains(own))
                return true;
        }

        return false;
    }

    /// <summary>What a module counts as: a cyborg refuses a second one of the same.</summary>
    private static HashSet<string> Jobs(EntProtoId module, IPrototypeManager proto, IComponentFactory factory)
    {
        var jobs = new HashSet<string>();
        if (!proto.TryIndex(module, out var entity))
            return jobs;

        if (entity.TryComp(out ItemBorgModuleComponent? tools, factory))
            jobs.Add("tools " + tools.ModuleId);
        if (entity.TryComp(out DroppableBorgModuleComponent? hands, factory))
            jobs.Add("hands " + hands.ModuleId);
        return jobs;
    }

    /// <summary>What saving the profile takes from the bank for its modules, less what it pays back.</summary>
    public static int Net(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        return profile.CyborgModuleOrder.Sum(id => proto.TryIndex(id, out var bought) ? bought.Price : 0)
               - profile.CyborgModuleSales.Sum(id => proto.TryIndex(id, out var sold) ? Refund(profile, sold) : 0);
    }

    /// <summary>The modules of a list a client sent that exist, each once.</summary>
    public static List<ProtoId<WGCyborgModulePrototype>> Known(IEnumerable<ProtoId<WGCyborgModulePrototype>>? modules, IPrototypeManager proto)
    {
        return modules == null
            ? new List<ProtoId<WGCyborgModulePrototype>>()
            : modules.Take(MaxModules).Where(id => proto.HasIndex(id)).Distinct().ToList();
    }

    /// <summary>Adds the modules to the augments or unlocks a profile stores, in their order.</summary>
    public static string AddTo(string stored, IEnumerable<ProtoId<WGCyborgModulePrototype>> modules)
    {
        var entries = modules.Select(module => Entry + ":" + module.Id);
        return string.Join(EntrySeparator, stored.Length > 0 ? entries.Prepend(stored) : entries);
    }

    /// <summary>Adds the owned modules to the unlocks a profile stores, those that were given marked as free.</summary>
    public static string AddOwnedTo(string stored,
        IEnumerable<ProtoId<WGCyborgModulePrototype>> owned,
        IReadOnlyCollection<ProtoId<WGCyborgModulePrototype>> free)
    {
        var paid = AddTo(stored, owned.Where(module => !free.Contains(module)));
        var given = free.Select(module => Entry + ":" + module.Id + ":" + FreeEntry);
        return string.Join(EntrySeparator, paid.Length > 0 ? given.Prepend(paid) : given);
    }

    /// <summary>Reads the modules of stored augments or unlocks.</summary>
    public static List<ProtoId<WGCyborgModulePrototype>> FromStored(string? stored) => FromStored(stored, false);

    /// <summary>Reads the owned modules that were given for nothing.</summary>
    public static List<ProtoId<WGCyborgModulePrototype>> FreeFromStored(string? stored) => FromStored(stored, true);

    private static List<ProtoId<WGCyborgModulePrototype>> FromStored(string? stored, bool freeOnly)
    {
        var modules = new List<ProtoId<WGCyborgModulePrototype>>();
        if (string.IsNullOrEmpty(stored))
            return modules;

        foreach (var entry in stored.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = entry.Split(FieldSeparator);
            if (fields.Length >= 2 && fields[0] == Entry && (!freeOnly || fields.Length > 2 && fields[2] == FreeEntry))
                modules.Add(fields[1]);
        }

        return modules;
    }
}
