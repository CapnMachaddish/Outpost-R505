#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CyborgModules;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CyborgModules;

/// <summary>What is on sale, which types it fits, and how it is stored beside the augments.</summary>
[TestFixture]
[TestOf(typeof(WGCyborgModuleRules))]
public sealed class CyborgModuleRulesTest
{
    private const string Box = "SafetyDepositBoxLarge";

    /// <summary>Nothing is sold that a safety deposit box refuses, and everything sold fits some type that doesn't start with it.</summary>
    [Test]
    public async Task OnlyStorableModulesAreSoldTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var storage = entMan.System<SharedStorageSystem>();
            var types = WGCyborgModuleRules.Types(server.ProtoMan, entMan.ComponentFactory);
            var sold = WGCyborgModuleRules.All(server.ProtoMan);
            var box = entMan.SpawnAttachedTo(Box, map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(types, Has.Count.EqualTo(15), "Six civilian types and three each for the TSF, the PDV and the Viper Group.");
                Assert.That(sold.Select(module => module.Module), Is.Unique);
                foreach (var module in sold)
                {
                    var item = entMan.SpawnAttachedTo(module.Module, map.GridCoords);
                    Assert.That(storage.CanInsert(box, item, out _), $"{module.ID} is sold, but a safety deposit box refuses it.");
                    entMan.EnsureComponent<WGCyborgModulePaidComponent>(item);
                    Assert.That(storage.CanInsert(box, item, out _), Is.False, $"A box takes a bought {module.ID}.");
                    entMan.DeleteEntity(item);

                    Assert.That(module.Price, Is.GreaterThan(0));
                    Assert.That(loc.HasString(module.Name) && loc.HasString(module.Description), $"{module.ID} has no name or description.");
                    Assert.That(types.Any(type => Fit(server.ProtoMan, entMan, type.ID, module.ID).Single() == WGCyborgModuleFit.Fits), $"{module.ID} fits no type.");
                }

                foreach (var toy in new[] { "WGCyborgModuleMusique", "WGCyborgModuleClowning" })
                {
                    Assert.That(types.Where(type => type.ID != "service").Select(type => Fit(server.ProtoMan, entMan, type.ID, toy).Single()),
                        Is.All.EqualTo(WGCyborgModuleFit.Fits), $"{toy} should fit every type.");
                }
            });

            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Modules go in in their order until the slots are full; one that replaces a standard module takes no slot.</summary>
    [Test]
    public async Task FitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            List<WGCyborgModuleFit> Of(string type, params string[] modules)
            {
                return Fit(server.ProtoMan, server.EntMan, type, modules);
            }

            const WGCyborgModuleFit fits = WGCyborgModuleFit.Fits;
            Assert.Multiple(() =>
            {
                Assert.That(Of("medical", "WGCyborgModuleAdvancedSurgery", "WGCyborgModuleAdvancedTreatment", "WGCyborgModuleAdvancedParamedic",
                        "WGCyborgModuleCable", "WGCyborgModuleFireExtinguisher", "WGCyborgModulePhotography", "WGCyborgModuleArtifact"),
                    Is.EqualTo(new[] { fits, fits, fits, fits, fits, fits, WGCyborgModuleFit.NoSlot }));
                Assert.That(Of("engineering", "WGCyborgModuleCable", "WGCyborgModuleAdvancedTreatment", "WGCyborgModuleAdvancedTool"),
                    Is.EqualTo(new[] { WGCyborgModuleFit.Standard, WGCyborgModuleFit.WrongType, fits }));
                Assert.That(Of("tsfassault", "WGCyborgModuleJetpack", "WGCyborgModuleMusique"),
                    Is.EqualTo(new[] { WGCyborgModuleFit.Standard, fits }));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Modules share the augments' columns, keep their order, and neither reads the other's entries.</summary>
    [Test]
    public void StorageTest()
    {
        var modules = new ProtoId<WGCyborgModulePrototype>[] { "WGCyborgModuleJetpack", "WGCyborgModuleCable" };
        foreach (var augments in new[] { "", "WGAugmentCyberEyes;WGAugmentCyberEyes:Found" })
        {
            var stored = WGCyborgModuleRules.AddTo(augments, modules);
            Assert.Multiple(() =>
            {
                Assert.That(WGCyborgModuleRules.FromStored(stored), Is.EqualTo(modules));
                Assert.That(WGAugmentRules.UnlocksFromStored(stored), Is.EqualTo(WGAugmentRules.UnlocksFromStored(augments)));
                Assert.That(WGAugmentRules.FromStored(stored), Is.Empty);
                Assert.That(WGAugmentRules.ImplantsFromStored(stored), Is.Empty);
                var free = WGCyborgModuleRules.AddOwnedTo(augments, modules, new[] { modules[1] });
                Assert.That(WGCyborgModuleRules.FromStored(free), Is.EquivalentTo(modules));
                Assert.That(WGCyborgModuleRules.FreeFromStored(free), Is.EqualTo(new[] { modules[1] }));
                Assert.That(WGCyborgModuleRules.FreeFromStored(stored), Is.Empty);
                Assert.That(WGAugmentRules.UnlocksFromStored(free), Is.EqualTo(WGAugmentRules.UnlocksFromStored(augments)));
                Assert.That(WGCyborgModuleRules.AddTo(augments, new List<ProtoId<WGCyborgModulePrototype>>()), Is.EqualTo(augments));
            });
        }
    }

    /// <summary>The page has a card for every module, and lists the ones that are switched on.</summary>
    [Test]
    public async Task PageTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithCyborgModules(["WGCyborgModuleCable", "WGCyborgModuleJetpack"], ["WGCyborgModuleJetpack", "WGCyborgModuleCable"]);
            var editor = new WGCyborgModuleEditor();
            List<ProtoId<WGCyborgModulePrototype>>? order = null;
            editor.OnChanged += (fitted, _, _) => order = fitted;
            editor.SetProfile(profile);

            var buttons = Descendants(editor).OfType<Button>().ToList();
            Assert.That(buttons.Count(button => button.ToggleMode && button.Pressed), Is.EqualTo(2), "Two owned modules are switched on.");
            Assert.That(buttons.Count(button => button.ToolTip == Loc.GetString("wg-cyborg-modules-up-tooltip")), Is.EqualTo(2));
            Assert.That(order, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    private static List<WGCyborgModuleFit> Fit(IPrototypeManager proto, IEntityManager entMan, string type, params string[] modules)
    {
        return WGCyborgModuleRules.Evaluate(proto.Index<BorgTypePrototype>(type),
                modules.Select(module => new ProtoId<WGCyborgModulePrototype>(module)),
                proto,
                entMan.ComponentFactory)
            .Select(entry => entry.Fit)
            .ToList();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}
