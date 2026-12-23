#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.AdultContent;
using Content.Client._WG.Photography;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Labels;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Traits;
using Content.Shared._WG.AdultContent;
using Content.Shared._WG.Photography;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.WolfChem.Neuroware;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Nutrition;
using Content.Shared.Traits;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.AdultContent;

/// <summary>
/// Adult items, their machine, drugs and drinks are plain and do nothing for a player with Adult content off, and what they
/// are reaches only a player with it on.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedWGAdultContentSystem))]
public sealed class AdultContentTest
{
    private const string Item = "WhipPink";
    private const string Machine = "WGVendingMachineAdult";
    private const string Mask = "WGMeridianClothingMaskMuzzleBallgag";
    private const string Drink = "RandyStallion";
    private const string Glass = "DrinkGlass";
    private const string Blood = "chemicals";
    private const string Trait = "WGDependentAphrodisiac";
    private const string DrugStick = "WGNeurowareStickPomelustine";
    private const string Label = "House special";

    // Part of the path of the art of the item, the mask and the drink's glass.
    private const string ItemArt = "whip_pink";
    private const string MaskArt = "muzzle_ballgag";
    private const string GlassArt = "randystallion";

    private static readonly ProtoId<WGDrugProfilePrototype> Drug = "WGPomelustine";

    /// <summary>Ticks for a state change to reach the client and its next frame.</summary>
    private const int SyncTicks = 10;

    /// <summary>Gives a body a mind without a player. Nobody's switch counts for a body that has none.</summary>
    private static EntityUid AddMind(IEntityManager entMan, EntityUid body)
    {
        var minds = entMan.System<SharedMindSystem>();
        var mind = minds.CreateMind(null).Owner;
        minds.TransferTo(mind, body);
        return mind;
    }

    private static EntityUid SpawnDrink(IEntityManager entMan, EntityCoordinates coords)
    {
        var glass = entMan.SpawnAttachedTo(Glass, coords);
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(glass, "drink", out var solution, out _), Is.True);
        Assert.That(solutions.TryAddSolution(solution!.Value, new Solution(Drink, 30)), Is.True);
        return glass;
    }

    /// <summary>The look isn't sent with the switch off, is sent once it is on, and isn't shown once it is off again.</summary>
    [Test]
    public async Task LookReachesOnlyAdultViewers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var sEntMan = server.EntMan;
        var cEntMan = pair.Client.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);

        EntityUid item = default;
        EntityUid machine = default;
        await server.WaitPost(() =>
        {
            item = sEntMan.SpawnAttachedTo(Item, player.Map.GridCoords);
            machine = sEntMan.SpawnAttachedTo(Machine, player.Map.GridCoords);
        });
        await pair.RunTicksSync(SyncTicks);

        await AssertPlain("before the switch is on");
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(ClientContent(item)?.Look, Is.Null, "The item's look was sent to a player with Adult content off.");
            Assert.That(ClientContent(machine)?.Look, Is.Null, "The machine's look was sent to a player with Adult content off.");
            Assert.That(ClientContent(machine)?.Stock ?? new(), Is.Empty, "The machine's stock was sent to a player with Adult content off.");
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);
        await GenitalConsentTestHelpers.WaitFor(pair, () => ClientContent(item)?.Look != null, "the client to receive the item's look");
        await pair.RunTicksSync(SyncTicks);

        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.ToClientUid(item);
            var viewer = pair.ToClientUid(player.Body);
            var real = Loc.GetString($"wg-adult-item-{Item}");
            Assert.Multiple(() =>
            {
                Assert.That(Identity.Name(uid, cEntMan, viewer), Is.EqualTo(real));
                Assert.That(Identity.Name(uid, cEntMan), Is.Not.EqualTo(real), "Without a viewer the name stays plain.");
                Assert.That(ClientContent(item)!.Shown, Is.True);
                Assert.That(ClientContent(item)!.AddedLayers, Is.GreaterThan(0));
                Assert.That(ClientContent(machine)!.Stock, Does.ContainKey(Item));
                Assert.That(pair.Client.ProtoMan.Index<ReagentPrototype>(Drink).LocalizedName, Is.EqualTo(Loc.GetString("wg-adult-drink-randystallion")));
            });
        });
        await server.WaitAssertion(() =>
        {
            var text = sEntMan.System<ExamineSystemShared>().GetExamineText(item, player.Body).ToString();
            Assert.That(text, Does.Contain(Loc.GetString($"wg-adult-item-{Item}.desc")));
        });

        await GenitalConsentTestHelpers.SetPlayerConsent(pair);
        await pair.RunTicksSync(SyncTicks);
        await AssertPlain("once the switch is off again");

        await pair.CleanReturnAsync();
        return;

        WGAdultContentComponent? ClientContent(EntityUid uid)
        {
            return cEntMan.GetComponentOrNull<WGAdultContentComponent>(pair.ToClientUid(uid));
        }

        async Task AssertPlain(string when)
        {
            await pair.Client.WaitAssertion(() =>
            {
                var uid = pair.ToClientUid(item);
                var viewer = pair.ToClientUid(player.Body);
                var sprite = cEntMan.GetComponent<SpriteComponent>(uid);
                Assert.Multiple(() =>
                {
                    Assert.That(cEntMan.System<WGAdultContentClientSystem>().Showing, Is.False, when);
                    Assert.That(Identity.Name(uid, cEntMan, viewer), Is.EqualTo(Loc.GetString("ent-WGAdultItemBase")), when);
                    Assert.That(Identity.Name(pair.ToClientUid(machine), cEntMan, viewer), Is.EqualTo(Loc.GetString($"ent-{Machine}")), when);
                    Assert.That(sprite.AllLayers.Count(layer => layer.Visible), Is.EqualTo(1), $"Only the plain layer is drawn {when}.");
                    Assert.That(pair.Client.ProtoMan.Index<ReagentPrototype>(Drink).LocalizedName, Is.EqualTo(Loc.GetString("wg-adult-content-plain-drink")), when);
                });
            });
            await server.WaitAssertion(() =>
            {
                var text = sEntMan.System<ExamineSystemShared>().GetExamineText(item, player.Body).ToString();
                Assert.That(text, Does.Contain(Loc.GetString("ent-WGAdultItemBase.desc")), when);
                Assert.That(text, Does.Not.Contain(Loc.GetString($"wg-adult-item-{Item}.desc")), when);
            });
        }
    }

    /// <summary>The machine refuses a player with the switch off, and sells no drug to anyone.</summary>
    [Test]
    public async Task MachineOpensOnlyWithAdultContentOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var machine = entMan.SpawnAttachedTo(Machine, map.GridCoords);
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).NeedsPower = false;
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered = true;
            var user = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);

            bool Opens()
            {
                var ev = new ActivatableUIOpenAttemptEvent(user);
                entMan.EventBus.RaiseLocalEvent(machine, ev);
                return !ev.Cancelled;
            }

            RevokeConsent(entMan, user);
            Assert.That(Opens(), Is.False, "It opened with Adult content off.");
            GrantConsent(entMan, user);
            Assert.That(Opens(), Is.True, "It stayed shut with Adult content on.");

            var pack = server.ProtoMan.Index<VendingMachineInventoryPrototype>(entMan.GetComponent<VendingMachineComponent>(machine).PackPrototypeId);
            foreach (var id in pack.StartingInventory.Keys)
            {
                var item = server.ProtoMan.Index<EntityPrototype>(id);
                Assert.That(item.HasComp<SolutionContainerManagerComponent>(entMan.ComponentFactory), Is.False, $"{id} could hold a drug.");
                Assert.That(item.HasComp<WGNeurowareStickComponent>(entMan.ComponentFactory), Is.False, $"{id} could hold a drug's program.");
            }

            // A window that is open already is checked again for each thing bought in it.
            bool Buys()
            {
                var ev = new BoundUserInterfaceMessageAttempt(user, machine, VendingMachineUiKey.Key,
                    new VendingMachineEjectMessage(InventoryType.Regular, Item));
                entMan.EventBus.RaiseLocalEvent(machine, ref ev);
                return !ev.Cancelled;
            }

            Assert.That(Buys(), Is.True, "It refused a purchase with Adult content on.");
            RevokeConsent(entMan, user);
            Assert.That(Buys(), Is.False, "It took a purchase with Adult content off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The machine's window closes for a player who turns the switch off.</summary>
    [Test]
    public async Task MachineClosesWhenTurnedOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ui = server.System<SharedUserInterfaceSystem>();
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);

        EntityUid machine = default;
        await server.WaitPost(() =>
        {
            machine = entMan.SpawnAttachedTo(Machine, player.Map.GridCoords);
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).NeedsPower = false;
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered = true;
        });
        // A client opens the window twice if it comes with its first sight of the machine.
        await pair.RunTicksSync(SyncTicks);
        await server.WaitPost(() => ui.OpenUi(machine, VendingMachineUiKey.Key, player.Body));
        await pair.RunTicksSync(SyncTicks);
        await server.WaitAssertion(() =>
            Assert.That(ui.IsUiOpen(machine, VendingMachineUiKey.Key, player.Body), Is.True, "Precondition: the window is open."));

        await GenitalConsentTestHelpers.SetPlayerConsent(pair);
        await pair.RunTicksSync(SyncTicks);
        await server.WaitAssertion(() =>
            Assert.That(ui.IsUiOpen(machine, VendingMachineUiKey.Key, player.Body), Is.False, "The window stayed open."));

        await pair.CleanReturnAsync();
    }

    /// <summary>A glass of an adult drink reads and tastes as a plain one with the switch off, and keeps its label either way.</summary>
    [Test]
    public async Task GlassAndTasteFollowTheViewer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var on = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
            var off = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
            GrantConsent(entMan, on);
            RevokeConsent(entMan, off);

            var glass = SpawnDrink(entMan, map.GridCoords);
            var plain = Loc.GetString("transformable-container-component-glass", ("reagent", Loc.GetString("wg-adult-content-plain-drink")));
            var real = Loc.GetString("transformable-container-component-glass", ("reagent", Loc.GetString("wg-adult-drink-randystallion")));
            Assert.Multiple(() =>
            {
                Assert.That(Identity.Name(glass, entMan, on), Is.EqualTo(real));
                Assert.That(Identity.Name(glass, entMan, off), Is.EqualTo(plain));
                Assert.That(Identity.Name(glass, entMan), Is.EqualTo(plain));
            });

            server.System<LabelSystem>().Label(glass, Label);
            Assert.Multiple(() =>
            {
                Assert.That(Identity.Name(glass, entMan, on), Does.StartWith(real).And.Contains(Label));
                Assert.That(Identity.Name(glass, entMan, off), Does.StartWith(plain).And.Contains(Label));
            });

            var flavors = server.System<FlavorProfileSystem>();
            var drink = new Solution(Drink, 10);
            var taste = Loc.GetString(server.ProtoMan.Index<FlavorPrototype>("randystallion").FlavorDescription);
            var plainTaste = Loc.GetString(server.ProtoMan.Index<FlavorPrototype>("WGPlainDrink").FlavorDescription);
            Assert.Multiple(() =>
            {
                Assert.That(flavors.GetLocalizedFlavorsMessage(on, drink), Does.Contain(taste));
                Assert.That(flavors.GetLocalizedFlavorsMessage(off, drink), Does.Contain(plainTaste).And.Not.Contains(taste));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An item in hand, a worn mask, an item on the floor and a glass are drawn as what they are only with the switch on, and
    /// never in a photo.
    /// </summary>
    [Test]
    public async Task SpritesFollowTheSwitchAndArePlainInPhotos()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var sEntMan = server.EntMan;
        var cEntMan = client.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);

        EntityUid floor = default;
        EntityUid glass = default;
        await server.WaitAssertion(() =>
        {
            var coords = player.Map.GridCoords;
            floor = sEntMan.SpawnAttachedTo(Item, coords);
            glass = SpawnDrink(sEntMan, coords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(player.Body, sEntMan.SpawnAttachedTo(Item, coords)), Is.True);
            Assert.That(server.System<InventorySystem>().TryEquip(player.Body, sEntMan.SpawnAttachedTo(Mask, coords), "mask"), Is.True);
        });
        await pair.RunTicksSync(SyncTicks * 2);

        bool Draws(EntityUid uid, string art)
        {
            return cEntMan.GetComponent<SpriteComponent>(pair.ToClientUid(uid)).AllLayers
                .Any(layer => layer.Visible && layer.ActualRsi?.Path.ToString().Contains(art) == true);
        }

        void AssertDrawn(bool real, string when)
        {
            Assert.Multiple(() =>
            {
                Assert.That(Draws(floor, ItemArt), Is.EqualTo(real), $"The item on the floor {when}.");
                Assert.That(Draws(player.Body, ItemArt), Is.EqualTo(real), $"The item in hand {when}.");
                Assert.That(Draws(player.Body, MaskArt), Is.EqualTo(real), $"The worn mask {when}.");
                Assert.That(Draws(glass, GlassArt), Is.EqualTo(real), $"The glass {when}.");
            });
        }

        // The switch is read each frame, and a test client draws none.
        var adult = client.System<WGAdultContentClientSystem>();
        await client.WaitAssertion(() =>
        {
            adult.FrameUpdate(0f);
            AssertDrawn(true, "with Adult content on");

            var photos = client.System<PhotoCaptureSystem>();
            var body = pair.ToClientUid(player.Body);
            var square = new PhotoSquare(EntityUid.Invalid, client.System<SharedTransformSystem>().GetWorldPosition(body), Angle.Zero, 3);
            var map = client.Transform(body).MapID;
            var taken = false;
            photos.WithPhotoView(square, map, [], [], () =>
            {
                taken = true;
                AssertDrawn(false, "in a photo");
            });
            Assert.That(taken, Is.True);
            AssertDrawn(true, "right after a photo");

            Assert.Throws<InvalidOperationException>(() =>
                photos.WithPhotoView(square, map, [], [], () => throw new InvalidOperationException()));
            AssertDrawn(true, "after a photo that failed");
        });

        // The mask comes off the body then, so it is not drawn there at all.
        await GenitalConsentTestHelpers.SetPlayerConsent(pair);
        await pair.RunTicksSync(SyncTicks);
        await client.WaitAssertion(() =>
        {
            adult.FrameUpdate(0f);
            AssertDrawn(false, "with Adult content off");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An adult program on a data stick runs only on a host with the switch on, and stops when it is turned off.</summary>
    [Test]
    public async Task NeurowareDoesNothingWithAdultContentOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var neuroware = server.System<WGNeurowareSystem>();
            var intoxication = server.System<WGIntoxicationSystem>();

            EntityUid Loaded(bool agrees)
            {
                var host = entMan.SpawnAttachedTo("MobIPC", map.GridCoords);
                entMan.GetComponent<HumanoidAppearanceComponent>(host).Age = 30;
                GenitalConsentTestHelpers.SetSsd(entMan, host, false);
                if (agrees)
                    GrantConsent(entMan, host);
                else
                    RevokeConsent(entMan, host);

                var stick = entMan.SpawnAttachedTo(DrugStick, map.GridCoords);
                Assert.That(neuroware.Load((stick, entMan.GetComponent<WGNeurowareStickComponent>(stick)), host, host), Is.True);
                return host;
            }

            int Programs(EntityUid host)
            {
                return entMan.TryGetComponent<WGNeurowareComponent>(host, out var running) ? running.Programs.Count : 0;
            }

            var off = Loaded(false);
            var on = Loaded(true);
            Assert.Multiple(() =>
            {
                Assert.That(Programs(off), Is.Zero, "The program started with Adult content off.");
                Assert.That(Programs(on), Is.EqualTo(1), "The program didn't start with Adult content on.");
            });

            neuroware.Tick(1f);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(off, Drug), Is.Zero);
                Assert.That(intoxication.GetLevel(on, Drug), Is.GreaterThan(0f));
            });

            RevokeConsent(entMan, on);
            neuroware.Tick(1f);
            intoxication.Tick(1f);
            Assert.Multiple(() =>
            {
                Assert.That(Programs(on), Is.Zero, "The program outlasted the switch.");
                Assert.That(intoxication.GetLevel(on, Drug), Is.Zero, "The high outlasted the switch.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The adult trait and its items go only to a player with the switch on. A clone has the trait before its player and is
    /// asked once they arrive, and a habit stays with a body its player has left.
    /// </summary>
    [Test]
    public async Task TraitAsksThePlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var dependence = server.System<WGDependenceSystem>();
            var traits = server.System<TraitSystem>();
            var hands = server.System<SharedHandsSystem>();
            var minds = server.System<SharedMindSystem>();
            var profile = MakeProfile().WithTraitPreference(Trait, server.ProtoMan);
            Assert.That(profile.TraitPreferences, Does.Contain(new ProtoId<TraitPrototype>(Trait)));

            bool Depends(EntityUid mob)
            {
                return entMan.TryGetComponent<WGDependenceComponent>(mob, out var habit) && habit.Meter.ContainsKey(WGDrugFamily.Aphrodisiac);
            }

            List<string?> Held(EntityUid mob)
            {
                return hands.EnumerateHeld(mob).Select(item => entMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID).ToList();
            }

            // At spawn.
            var off = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
            AddMind(entMan, off);
            RevokeConsent(entMan, off);
            traits.WgApplyProfileTraits(off, pair.Player!, profile);

            var on = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
            var mind = AddMind(entMan, on);
            GrantConsent(entMan, on);
            traits.WgApplyProfileTraits(on, pair.Player!, profile);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGDependentAphrodisiacComponent>(off), Is.False, "The trait came with Adult content off.");
                Assert.That(Depends(off), Is.False);
                Assert.That(Held(off), Is.Empty, "The trait's items came with Adult content off.");
                Assert.That(Depends(on), Is.True, "The trait did nothing with Adult content on.");
                Assert.That(Held(on), Does.Contain("WGVialPomelustine"), "The trait's first dose is missing.");
            });

            // The player leaves the body, which clears its switches.
            minds.TransferTo(mind, null, createGhost: false);
            dependence.Tick(1f);
            Assert.That(Depends(on), Is.True, "The habit went when its player left the body.");

            // A clone gets the component first and its player later.
            foreach (var agrees in new[] { true, false })
            {
                var clone = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
                entMan.AddComponent<WGDependentAphrodisiacComponent>(clone);
                dependence.Tick(1f);
                Assert.That(Depends(clone), Is.False, "Decided before the player arrived.");

                AddMind(entMan, clone);
                if (agrees)
                    GrantConsent(entMan, clone);
                else
                    RevokeConsent(entMan, clone);

                dependence.Tick(1f);
                Assert.That(Depends(clone), Is.EqualTo(agrees), $"A clone whose player's switch is {agrees}.");

                GrantConsent(entMan, clone);
                dependence.Tick(1f);
                Assert.That(Depends(clone), Is.EqualTo(agrees), "The player was asked twice.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An adult drug gives no level, dependence or slowdown with the switch off, and stops when it is turned off.</summary>
    [Test]
    public async Task DrugDoesNothingWithAdultContentOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var intoxication = server.System<WGIntoxicationSystem>();
            var dependence = server.System<WGDependenceSystem>();
            var bloodstream = server.System<BloodstreamSystem>();

            EntityUid Drugged(bool agrees)
            {
                var mob = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
                AddMind(entMan, mob);
                if (agrees)
                    GrantConsent(entMan, mob);
                else
                    RevokeConsent(entMan, mob);

                Assert.That(bloodstream.TryAddToChemicals(mob, new Solution("Pomelustine", 15)), Is.True);
                intoxication.RegisterDose(mob, Drug, 5f);
                intoxication.AddLevel(mob, Drug, 5f);
                entMan.AddComponent<WGDependentAphrodisiacComponent>(mob);
                intoxication.Tick(1f);
                return mob;
            }

            var off = Drugged(false);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(off, Drug), Is.Zero, "The drug worked with Adult content off.");
                Assert.That(entMan.HasComponent<WGDependenceComponent>(off), Is.False, "The drug or the trait made a habit with Adult content off.");
            });

            var on = Drugged(true);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(on, Drug), Is.GreaterThan(0f), "The drug did nothing with Adult content on.");
                Assert.That(entMan.GetComponent<WGDependenceComponent>(on).Meter, Does.ContainKey(WGDrugFamily.Aphrodisiac));
            });

            // Disconnected counts as not agreeing.
            GenitalConsentTestHelpers.SetSsd(entMan, on, true);
            intoxication.Tick(1f);
            Assert.That(intoxication.GetLevel(on, Drug), Is.Zero, "The drug works on a disconnected player.");

            GenitalConsentTestHelpers.SetSsd(entMan, on, false);
            intoxication.RegisterDose(on, Drug, 1f);
            intoxication.Tick(1f);
            Assert.That(intoxication.GetLevel(on, Drug), Is.GreaterThan(0f), "The drug in the blood works again once the player is back.");

            RevokeConsent(entMan, on);
            intoxication.Tick(1f);
            dependence.Tick(1f);
            Assert.Multiple(() =>
            {
                Assert.That(intoxication.GetLevel(on, Drug), Is.Zero, "The high outlasted the switch.");
                Assert.That(!entMan.TryGetComponent<WGIntoxicationComponent>(on, out var high) || high.Crashes.Count == 0, Is.True, "It ended in a crash.");
                Assert.That(!entMan.TryGetComponent<WGDependenceComponent>(on, out var habit) || !habit.Meter.ContainsKey(WGDrugFamily.Aphrodisiac), Is.True, "The habit outlasted the switch.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A drunk adult drink puts nothing into the blood of someone with the switch off, and its drug and alcohol into that of someone with it on.</summary>
    [Test]
    public async Task DrinkDoesNothingWithAdultContentOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid off = default;
        EntityUid on = default;
        await server.WaitAssertion(() =>
        {
            // The stomach passes a drink on to the blood, where its organ metabolises it.
            var bloodstream = server.System<BloodstreamSystem>();

            EntityUid Drinker()
            {
                var mob = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);

                // Without the organ that breaks alcohol down, what the drink makes stays in the blood to be counted.
                foreach (var (organ, metabolizer, _) in server.System<SharedBodySystem>().GetBodyOrganEntityComps<MetabolizerComponent>(mob))
                {
                    var groups = metabolizer.MetabolismGroups?.Select(group => group.Id.Id).ToList() ?? new List<string>();
                    if (groups.Contains("Alcohol") && !groups.Contains("Drink"))
                        entMan.DeleteEntity(organ);
                }

                Assert.That(bloodstream.TryAddToChemicals(mob, new Solution(Drink, 20)), Is.True);
                return mob;
            }

            off = Drinker();
            on = Drinker();
            RevokeConsent(entMan, off);
            GrantConsent(entMan, on);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();

            float InBlood(EntityUid mob, string reagent)
            {
                Assert.That(solutions.TryGetSolution(mob, Blood, out _, out var solution), Is.True);
                return solution!.GetTotalPrototypeQuantity(reagent).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(InBlood(off, Drink), Is.LessThan(20f), "Precondition: the drink was metabolised.");
                Assert.That(InBlood(off, "Pomelustine"), Is.Zero, "The drink's drug reached someone with Adult content off.");
                Assert.That(InBlood(off, "Ethanol"), Is.Zero, "The drink's alcohol reached someone with Adult content off.");
                Assert.That(InBlood(on, "Pomelustine"), Is.GreaterThan(0f), "The drink did nothing with Adult content on.");
                Assert.That(InBlood(on, "Ethanol"), Is.GreaterThan(0f), "The drink had no alcohol with Adult content on.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An adult mask goes only on someone with the switch on and comes off when it is turned off. It stays on a body its
    /// player leaves, until someone with the switch off enters it.
    /// </summary>
    [Test]
    public async Task MaskFollowsTheWearersSwitch()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        var inventory = server.System<InventorySystem>();
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            mob = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, map.GridCoords);
            var mask = entMan.SpawnAttachedTo(Mask, map.GridCoords);
            var mind = AddMind(entMan, mob);

            RevokeConsent(entMan, mob);
            Assert.That(inventory.CanEquip(mob, mask, "mask", out _), Is.False, "It went on someone with Adult content off.");

            GrantConsent(entMan, mob);
            Assert.That(inventory.TryEquip(mob, mask, "mask"), Is.True, "It doesn't go on someone with Adult content on.");

            RevokeConsent(entMan, mob);
            Assert.That(inventory.TryGetSlotEntity(mob, "mask", out _), Is.False, "It stayed on after the switch was turned off.");

            GrantConsent(entMan, mob);
            Assert.That(inventory.TryEquip(mob, mask, "mask"), Is.True);
            server.System<SharedMindSystem>().TransferTo(mind, null, createGhost: false);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(mob, "mask", out _), Is.True, "It came off when the player left the body.");
            AddMind(entMan, mob);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
            Assert.That(inventory.TryGetSlotEntity(mob, "mask", out _), Is.False, "It stayed on someone new with the switch off."));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Everything adult is marked as such, so the gate covers it: the server only ever reads the plain name, and every drug
    /// that doses an adult profile, and every drink that makes one, is itself adult.
    /// </summary>
    [Test]
    public async Task EverythingAdultIsMarked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var intoxication = server.System<WGIntoxicationSystem>();
            Assert.Multiple(() =>
            {
                foreach (var profile in server.ProtoMan.EnumeratePrototypes<WGDrugProfilePrototype>())
                {
                    Assert.That(profile.Adult, Is.EqualTo(profile.Family == WGDrugFamily.Aphrodisiac), profile.ID);
                }

                var localization = server.ResolveDependency<ILocalizationManager>();
                var adult = new HashSet<string>();
                foreach (var reagent in server.ProtoMan.EnumeratePrototypes<ReagentPrototype>())
                {
                    if (intoxication.Doses(reagent.ID).Any(dose => server.ProtoMan.Index(dose.Profile).Adult))
                        Assert.That(reagent.WgAdult, Is.Not.Null, $"{reagent.ID} doses an adult drug.");

                    if (reagent.WgAdult is not { } real)
                        continue;

                    adult.Add(reagent.ID);
                    Assert.That(localization.TryGetString(real, out var name), Is.True, $"{reagent.ID} has no real name.");
                    Assert.That(reagent.LocalizedName, Is.Not.EqualTo(name), $"The server reads {reagent.ID}'s real name.");
                    Assert.That(reagent.LocalizedDescription, Is.Not.EqualTo(Loc.GetString($"{real}.desc")), $"The server reads {reagent.ID}'s real description.");
                }

                Assert.That(adult, Does.Contain("Pomelustine"));
                Assert.That(adult, Does.Contain(Drink));

                foreach (var reagent in server.ProtoMan.EnumeratePrototypes<ReagentPrototype>())
                {
                    if (reagent.Metabolisms == null || reagent.WgAdult != null)
                        continue;

                    foreach (var made in reagent.Metabolisms.SelectMany(entry => entry.Value.Effects).OfType<Content.Server.EntityEffects.Effects.AdjustReagent>())
                    {
                        Assert.That(made.Reagent == null || made.Amount <= 0 || !adult.Contains(made.Reagent), Is.True, $"{reagent.ID} makes {made.Reagent}.");
                    }
                }

                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<WGAdultContentComponent>(out var content, factory))
                        continue;

                    Assert.That(content.Look, Is.Not.Null, proto.ID);
                    Assert.That(localization.TryGetString(content.Look!.Text, out var name), Is.True, $"{proto.ID} has no real name.");
                    Assert.That(proto.Name, Is.Not.EqualTo(name), $"{proto.ID}'s own name isn't plain.");
                    Assert.That(proto.Description, Is.Not.EqualTo(Loc.GetString($"{content.Look.Text}.desc")), $"{proto.ID}'s own description isn't plain.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
