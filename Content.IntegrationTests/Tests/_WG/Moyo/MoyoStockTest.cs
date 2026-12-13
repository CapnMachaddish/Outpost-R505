#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Atmos.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.VendingMachines;
using Content.Shared.Weapons.Melee;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// Every piece of Moyo gear can be picked in character setup and bought in a round: clothing at the ClothesMate, the
/// hardsuit at AstroVend, the blade beside the machete. A new piece is found by its sprite, so it can't be left out.
/// </summary>
[TestFixture]
public sealed class MoyoStockTest : WolfmedGameTest
{
    private static readonly ProtoId<RoleLoadoutPrototype> Contractor = "JobContractor";
    private static readonly ProtoId<VendingMachineInventoryPrototype> ClothesMate = "ClothesMateInventory";
    private static readonly ProtoId<VendingMachineInventoryPrototype> AstroVend = "AstroVendInventory";
    private static readonly ProtoId<VendingMachineInventoryPrototype> Weaponry = "WeaponryWorksVendPOIMercInventory";

    private IPrototypeManager _prototypes = default!;
    private IComponentFactory _factory = default!;

    [Test]
    public async Task EveryPieceIsInTheLoadoutAndAVendorTest()
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Resolve();
            var gear = Gear();
            Assert.That(gear, Has.Count.GreaterThanOrEqualTo(13), "The Moyo gear was not found by its sprites.");

            var offered = _prototypes.Index(Contractor).Groups
                .Select(g => _prototypes.Index(g))
                .Where(g => !g.Hidden)
                .SelectMany(Listed)
                .SelectMany(l => Items(_prototypes.Index(l)))
                .ToHashSet();

            Assert.Multiple(() =>
            {
                foreach (var item in gear)
                {
                    // A recolourable copy stands in for the piece it copies, and the other way round.
                    var kin = gear.Where(g => g == item || IsChild(g, item) || IsChild(item, g)).Select(g => g.ID).ToList();
                    var vendor = item.TryGetComponent<MeleeWeaponComponent>(out _, _factory) ? Weaponry
                        : item.TryGetComponent<PressureProtectionComponent>(out _, _factory) ? AstroVend
                        : ClothesMate;

                    Assert.That(kin.Any(offered.Contains), $"{item.ID} can't be picked in character setup.");
                    Assert.That(kin.Any(_prototypes.Index(vendor).StartingInventory.ContainsKey), $"{vendor} does not sell {item.ID}.");
                }
            });
        });
    }

    /// <summary>A group that offers one ungated Moyo garment for a slot offers them all, each once.</summary>
    [Test]
    public async Task EveryJobOffersTheWholeWardrobeTest()
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Resolve();
            var gear = Gear().Select(g => g.ID).ToHashSet();
            var wardrobe = _prototypes.EnumeratePrototypes<LoadoutPrototype>()
                .Where(l => l.Effects.Count == 0 && l.Equipment.Count == 1 && gear.Contains(l.Equipment.Values.First()))
                .ToLookup(l => l.Equipment.Keys.First(), l => l.ID);
            Assert.That(wardrobe["jumpsuit"].Count(), Is.GreaterThanOrEqualTo(5));

            var groups = _prototypes.EnumeratePrototypes<RoleLoadoutPrototype>()
                .SelectMany(r => r.Groups).Distinct()
                .Select(g => _prototypes.Index(g)).Where(g => !g.Hidden);

            Assert.Multiple(() =>
            {
                foreach (var group in groups)
                {
                    var listed = Listed(group).Select(l => l.Id).ToList();
                    foreach (var slot in wardrobe)
                    {
                        var here = listed.Where(slot.Contains).ToList();
                        if (here.Count > 0)
                            Assert.That(here, Is.EquivalentTo(slot), $"{group.ID} does not offer each Moyo {slot.Key} piece once.");
                    }
                }
            });
        });
    }

    private void Resolve()
    {
        _prototypes = Pair.Server.ResolveDependency<IPrototypeManager>();
        _factory = Pair.Server.ResolveDependency<IComponentFactory>();
    }

    /// <summary>The clothing and weapons drawn from the Moyo's own sprites, without the hoods and helmets that come with a piece.</summary>
    private List<EntityPrototype> Gear()
    {
        var worn = _prototypes.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.TryGetComponent<ClothingComponent>(out var clothing, _factory) &&
                        clothing.RsiPath?.StartsWith("_WG/Moyo/") == true)
            .ToList();
        var attached = worn
            .SelectMany(p => p.TryGetComponent<ToggleableClothingComponent>(out var toggle, _factory)
                ? toggle.ClothingPrototypes.Values.Select(c => c.Id)
                : [])
            .ToHashSet();
        return worn.Where(p => !attached.Contains(p.ID)).ToList();
    }

    private static bool IsChild(EntityPrototype child, EntityPrototype parent) => child.Parents?.Contains(parent.ID) == true;

    /// <summary>What a loadout window lists for a group: its own loadouts, then each subgroup's, one level down.</summary>
    private IEnumerable<ProtoId<LoadoutPrototype>> Listed(LoadoutGroupPrototype group) =>
        group.Loadouts.Concat(group.Subgroups.SelectMany(s => _prototypes.Index(s).Loadouts));

    private static IEnumerable<string> Items(LoadoutPrototype loadout) =>
        loadout.Equipment.Values.Concat(loadout.Storage.Values.SelectMany(i => i)).Select(i => i.Id);
}
