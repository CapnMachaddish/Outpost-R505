#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.BodyRig.UI;
using Content.Client._WG.CharacterStudio;
using Content.Client._WG.CharacterStudio.UI;
using Content.IntegrationTests.Tests._WG.CharacterStudio;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.InnateOrgans;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>The studio's organs on the species' own body and on a custom one, and organs in a custom body's tail and wings.</summary>
[TestOf(typeof(CharacterStudioWindow))]
public sealed class InnateOrganStudioTest : InteractionTest
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private HumanoidCharacterProfile _profile = default!;
    private CharacterStudioWindow _window = default!;
    private BodyRigData _human = default!;

    protected override string PlayerPrototype => "MobHuman";

    public override async Task Setup()
    {
        await base.Setup();
        _profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        await Client.WaitPost(() =>
        {
            _human = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!;
            _window = new CharacterStudioWindow(() => _profile)
            {
                OnBodyChanged = hash => _profile = _profile.WithBodyRig(hash),
                OnWornChanged = worn => _profile = _profile.WithCustomMarkings(worn),
                OnOrgansChanged = organs => _profile = _profile.WithInnateOrgans(organs),
            };
            _window.OpenCentered();
            _window.SetMode(StudioMode.Organs);
        });
        await RunTicks(10);
    }

    [TearDown]
    public async Task CloseStudio()
    {
        await Client.WaitPost(() => CharacterStudioTest.CloseStudio(_window));
        await RunTicks(5);
    }

    private object? Call(string method, params object?[] args) => typeof(CharacterStudioWindow).GetMethod(method, Private)!.Invoke(_window, args);

    private Button Toggle(string option) => Under(_window).OfType<Button>().Single(button => button.Name == $"Organ{option}");

    private static IEnumerable<Control> Under(Control control) => control.Children.SelectMany(child => Under(child).Prepend(child));

    private string[] Picks => _window.Document.Organs.Select(pick => $"{pick.Option}@{pick.Host}").ToArray();

    [Test]
    public async Task PickOnSpeciesBodyTest()
    {
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Under(_window).Any(control => control.Name == "OrganWGVenomGland"), Is.False, "The groups start closed.");
            _window.OpenOrganGroups(true);
        });
        await RunTicks(5);
        Assert.That(Toggle("WGVenomGland").Disabled, Is.False, Toggle("WGVenomGland").ToolTip);
        await ClickControl(Toggle("WGVenomGland"));
        Assert.That(Picks, Is.EqualTo(new[] { "WGVenomGland@Chest" }));
        Assert.That(Toggle("WGNightEyes").Disabled, Is.True, "It costs more than is left.");

        await Client.WaitAssertion(() =>
        {
            // Dragged from the torso's pin to the left hand's.
            Vector2 Pin(WGAugmentPlace place) => (Vector2) Call("OrganPin", place)!;
            var from = (Vector2i) Pin(WGAugmentSlot.Chest);
            var to = (Vector2i) Pin(WGAugmentSlot.LeftHand);
            Call("GrabOrgan", from);
            Call("DropOrgan", to, true);
            Assert.That(Picks, Is.EqualTo(new[] { "WGVenomGland@LeftHand" }));

            // Clicked, a part lists only what fits it.
            Call("GrabOrgan", to);
            Call("DropOrgan", to, false);
            Assert.That(Under(_window).Any(control => control.Name == "OrganWGNightEyes"), Is.False);
            Call("FilterOrgans", (WGAugmentPlace?) null);

            _window.AddOrgan("WGFlightMuscles", WGAugmentSlot.Chest);
            Call("Undo");
            Assert.That(Picks, Has.Length.EqualTo(1));
            _window.ScatterOrgans();
            Assert.That(Picks, Has.Length.EqualTo(1));
            _window.MoveOrgan("WGVenomGland", WGAugmentSlot.LeftHand);

            Assert.That(_profile.InnateOrgans, Is.Empty, "Nothing is worn before it is saved.");
            _window.Save(true, false);
        });
        await RunTicks(10);
        Assert.That(_profile.InnateOrgans.Select(pick => $"{pick.Option}@{pick.Host}"), Is.EqualTo(new[] { "WGVenomGland@LeftHand" }));
    }

    /// <summary>Organs are in no library, so the plain Save puts them on the character and nothing is left unsaved.</summary>
    [Test]
    public async Task PlainSaveKeepsOrgansTest()
    {
        bool Unsaved() => (bool) typeof(CharacterStudioWindow).GetProperty("HasUnsavedChanges", Private)!.GetValue(_window)!;
        await Client.WaitAssertion(() =>
        {
            _window.AddOrgan("WGVenomGland", WGAugmentSlot.Chest);
            Assert.That(Unsaved(), Is.True);
            _window.Save(false, false);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_profile.InnateOrgans.Select(pick => pick.Option.Id), Is.EqualTo(new[] { "WGVenomGland" }));
            Assert.That(Unsaved(), Is.False);
            _window.Close();
            Assert.That(_window.IsOpen, Is.False, "Nothing is left to ask about.");
        });
    }

    /// <summary>A picked organ goes on top and stays there, and a search finds the others in any group.</summary>
    [Test]
    public async Task ListIsShortTest()
    {
        bool Shown(string name) => Under(_window).Any(control => control.Name == name);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Shown("OrganGroupPlacement"), Is.True);
            Assert.That(Shown("OrganWGMovedHeart"), Is.False);

            _window.AddOrgan("WGVenomGland", WGAugmentSlot.Chest);
            Assert.That(Shown("OrganWGVenomGland"), Is.True, "Picked organs are always listed.");
            Assert.That(Shown("HostWGVenomGland"), Is.True);

            var search = (LineEdit) typeof(CharacterStudioWindow).GetField("_organSearch", Private)!.GetValue(_window)!;
            search.Text = "night eyes";
            Call("FillOrgans");
            Assert.That(Shown("OrganWGNightEyes"), Is.True);
            Assert.That(Shown("OrganWGVenomGland"), Is.True);
            Assert.That(Shown("OrganGroupPlacement"), Is.False);
            search.Text = string.Empty;
            Call("FillOrgans");
            Assert.That(Shown("OrganWGNightEyes"), Is.False);
        });
    }

    /// <summary>The organs of an open group are set in from its header, and picked ones are not.</summary>
    [Test]
    public async Task GroupedOrgansAreIndentedTest()
    {
        await Client.WaitPost(() =>
        {
            _window.AddOrgan("WGVenomGland", WGAugmentSlot.Chest);
            _window.OpenOrganGroups(true);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            float Left(string name) => Under(_window).Single(control => control.Name == name).GlobalPosition.X;
            var header = Left("OrganGroupSenses");
            Assert.That(Left("MoreWGNightEyes") - header, Is.EqualTo(24).Within(0.5f), "As far as the group's name.");
            Assert.That(Left("MoreWGVenomGland") - header, Is.LessThan(24), "Picked organs are under no group.");
        });
    }

    /// <summary>A closed organ is marked when it has a limit, and hovering over it tells that limit.</summary>
    [Test]
    public async Task LimitShowsOnHoverTest()
    {
        await Client.WaitAssertion(() =>
        {
            _window.OpenOrganGroups(true);
            var line = Under(_window).Single(control => control.Name == "MoreWGNightEyes");
            Assert.That(line.ToolTip, Does.StartWith($"{Loc.GetString("wg-organ-night-eyes")}\n{Loc.GetString("wg-organ-night-eyes-desc")}"));
            Assert.That(line.ToolTip, Does.EndWith(Loc.GetString("wg-organ-night-eyes-limit")));
            Assert.That(Under(line).Count(control => control.Name == "LimitWGNightEyes"), Is.EqualTo(1));
        });
    }

    /// <summary>Adult organs are only listed for a player who turned private interactions on.</summary>
    [Test]
    public async Task AdultOrgansNeedConsentTest()
    {
        bool Listed() => Under(_window).Any(control => control.Name == "OrganWGTailMaw");
        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true));
            await RunTicks(10);
            await Client.WaitAssertion(() =>
            {
                Call("FillOrgans");
                Assert.That(Listed(), Is.False);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(Pair, GenitalTestHelpers.MasterToggle, "WGIntimacy");
            await Client.WaitAssertion(() =>
            {
                _window.OpenOrganGroups(true);
                Assert.That(Listed(), Is.True);
                _window.AddOrgan("WGPrehensileTail", WGAugmentSlot.Chest);
                Assert.That((List<(string Id, string Text)>) Call("OrganProblems")!, Has.Count.EqualTo(1), "A human has no tail.");
            });
            await Server.WaitPost(() => Server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false));
            await RunTicks(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Listed(), Is.False, "An open studio drops them as the server turns them off.");
                Assert.That((List<(string Id, string Text)>) Call("OrganProblems")!, Is.Empty);
            });
        }
        finally
        {
            await GenitalConsentTestHelpers.SetPlayerConsent(Pair);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false));
            await RunTicks(5);
        }
    }

    /// <summary>What is wrong with the picks is said before they are saved.</summary>
    [Test]
    public async Task ProblemsAreListedTest()
    {
        await Client.WaitAssertion(() =>
        {
            var problems = () => (List<(string Id, string Text)>) Call("OrganProblems")!;
            Assert.That(problems(), Is.Empty);
            _window.AddOrgan("WGFlightMuscles", WGAugmentSlot.Chest);
            Assert.That(problems(), Has.Count.EqualTo(1), "It needs wings.");
            _window.AddOrgan("WGVenomGland", WGAugmentSlot.Tail);
            Assert.That(problems(), Has.Count.EqualTo(3), "A human has no tail, and it is too much.");

            var stats = (BodyRigStatsPanel) typeof(CharacterStudioWindow).GetField("_stats", Private)!.GetValue(_window)!;
            _window.SetRoom(StudioRoom.Check);
            Assert.That(stats.Stats.Count(stat => stat.Group == BodyRigStatGroup.Organs), Is.EqualTo(3), "The gas and two organs.");
        });
    }

    /// <summary>In a custom body a gland goes in the tail and is lost with it, and a part marked as a wing flies it.</summary>
    [Test]
    public async Task CustomBodyTest()
    {
        BodyRigData rig = default!;
        await Client.WaitAssertion(() =>
        {
            rig = StudioDocument.Copy(_human);
            Paint(StudioBody.Add(rig, 0, "Tail"), BodyRigKind.Tail);
            var wing = StudioBody.Add(rig, 0, "Wing");
            rig.Parts[wing].Pixels = (byte[]) rig.Parts[0].Pixels.Clone();
            StudioBody.SetAbility(rig, wing, BodyRigAbility.Wing, true);
            Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
            var stored = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), Content.Server._WG.BodyRig.BodyRigPixels.Read);
            Assert.That(stored!.Parts[wing].Abilities, Is.EqualTo(BodyRigAbility.Wing), "It is saved with the body.");

            var body = InnateOrganBody.Of(_profile, ProtoMan, CEntMan.ComponentFactory, rig);
            Assert.That(body.Wings, Is.True);
            Assert.That(body.HasPlace(WGAugmentSlot.Tail), Is.True);

            void Paint(int part, BodyRigKind kind)
            {
                rig.Parts[part].Pixels = (byte[]) rig.Parts[0].Pixels.Clone();
                StudioBody.SetKind(rig, part, kind);
            }
        });

        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<SharedBodySystem>();
            var organs = SEntMan.System<InnateOrganSystem>();
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);

            // The body arrives after the picks, as one that has to be read from the database does.
            organs.SetPicks(SPlayer, new[] { new WGOrganPick("WGVenomGland", WGAugmentSlot.Tail), new WGOrganPick("WGFlightMuscles", WGAugmentSlot.Chest) });
            humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, humanoid.BodyRig, rig);

            var tail = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
            var glands = bodies.GetBodyOrgans(SPlayer).Where(organ => organ.Component.SlotId == "wg_innate_venom").ToList();
            Assert.That(glands, Has.Count.EqualTo(1));
            Assert.That(SEntMan.GetComponent<TransformComponent>(glands[0].Id).ParentUid, Is.EqualTo(tail));
            Assert.That(SEntMan.HasComponent<WGStrikerComponent>(SPlayer), Is.True);
            Assert.That(SEntMan.GetComponent<WGWingedFlyerComponent>(SPlayer).Wingless, Is.False);
            var flight = SEntMan.System<CESharedZFlightSystem>();
            Assert.That(flight.TryActivateFlight(SPlayer), Is.True);
            flight.DeactivateFlight(SPlayer);

            var (on, slot) = bodies.GetParentPartAndSlotOrNull(tail)!.Value;
            Assert.That(bodies.DetachPart(on, slot, tail), Is.True);
            Assert.That(bodies.GetBodyOrgans(SPlayer).Any(organ => organ.Component.SlotId == "wg_innate_venom"), Is.False, "It isn't grown back elsewhere.");
        });
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<WGStrikerComponent>(SPlayer), Is.False));
    }
}
