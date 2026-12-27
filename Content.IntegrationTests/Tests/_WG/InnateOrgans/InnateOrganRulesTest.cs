#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Body.Components;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Prototypes;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>The organ options as they are written, and which picks a character may keep.</summary>
[TestFixture]
[TestOf(typeof(InnateOrganRules))]
public sealed class InnateOrganRulesTest
{
    private static readonly InnateOrganRules.Limits Limits = new(6, 4, 2);

    private static WGOrganPick Pick(string option, WGAugmentPlace? host = null) => new(option, host ?? WGAugmentSlot.Chest);

    /// <summary>Every option has an organ, a slot, strings and settings that exist, and no slot can be taken for another.</summary>
    [Test]
    public async Task OptionsAreSoundTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            var loc = server.ResolveDependency<ILocalizationManager>();
            var natural = proto.EnumeratePrototypes<SpeciesPrototype>()
                .Select(species => InnateOrganBody.Of(HumanoidCharacterProfile.DefaultWithSpecies(species.ID), proto, factory).Body)
                .OfType<BodyPrototype>()
                .SelectMany(body => body.Slots.Values)
                .SelectMany(part => part.Organs.Keys)
                .ToHashSet();
            var options = proto.EnumeratePrototypes<WGOrganOptionPrototype>().ToList();
            var slots = natural.Concat(options.Select(option => option.Slot)).Distinct().ToList();

            Assert.That(options, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var option in options)
                {
                    Assert.That(loc.HasString(option.Name), Is.True, $"{option.ID} has no name.");
                    Assert.That(loc.HasString(option.Description), Is.True, $"{option.ID} has no description.");
                    Assert.That(option.Limit is { } limit && loc.HasString(limit), Is.True, $"{option.ID} doesn't say what holds it back.");
                    Assert.That(option.Note is not { } note || loc.HasString(note), Is.True, $"{option.ID} has no note for medics.");
                    Assert.That(loc.HasString($"wg-organ-group-{option.Group.ToString().ToLowerInvariant()}"), Is.True);
                    Assert.That(InnateOrganRules.IsAdded(option.Slot) || natural.Contains(option.Slot), Is.True, $"{option.ID}: no body has a {option.Slot}.");
                    Assert.That(slots.Where(slot => slot != option.Slot && (slot.Contains(option.Slot) || option.Slot.Contains(slot))), Is.Empty,
                        $"{option.ID}: the body can't tell {option.Slot} from these.");

                    if (option.Organ is { } organ)
                    {
                        Assert.That(proto.TryIndex(organ, out var entity), Is.True, $"{option.ID}: no {organ}.");
                        Assert.That(entity!.TryComp<OrganComponent>(out var comp, factory) && comp.SlotId == option.Slot, Is.True,
                            $"{organ} says it goes in another slot than {option.Slot}.");
                    }

                    if (option.Adult)
                        Assert.That(option is { Cost: 0, MoveCost: 0, Active: false }, Is.True, $"{option.ID} is for private interactions, so it is free.");

                    foreach (var setting in option.Settings)
                    {
                        Assert.That(setting.Options, Is.Not.Empty);
                        Assert.That(loc.HasString($"wg-organ-setting-{setting.Id}"), Is.True);
                        foreach (var value in setting.Options)
                        {
                            Assert.That(loc.HasString($"wg-organ-setting-{setting.Id}-{value}"), Is.True, $"{value} has no name.");
                            if (setting.Id is "venom" or "aphrodisiac")
                                Assert.That(proto.HasIndex<ReagentPrototype>(value), Is.True);
                        }
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Adult organs leave the points alone, have a limit of their own and need an adult character.</summary>
    [Test]
    public async Task AdultOrgansTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var body = InnateOrganBody.Of(HumanoidCharacterProfile.DefaultWithSpecies("Human"), server.ProtoMan, server.EntMan.ComponentFactory);
            Assert.That(body.Adult, Is.True);
            var picks = new[] { Pick("WGVenomGland"), Pick("WGProducerGland"), Pick("WGTailMaw"), Pick("WGOvipositor"), Pick("WGPheromoneGland"), Pick("WGLongTongue", WGAugmentSlot.Head) };
            var kept = InnateOrganRules.Validate(picks, body, Limits, server.ProtoMan);
            Assert.That(kept.Select(pick => pick.Option.Id), Is.EqualTo(new[] { "WGVenomGland", "WGProducerGland", "WGTailMaw", "WGOvipositor", "WGPheromoneGland" }));

            body.Adult = false;
            kept = InnateOrganRules.Validate(picks, body, Limits, server.ProtoMan);
            Assert.That(kept.Select(pick => pick.Option.Id), Is.EqualTo(new[] { "WGVenomGland", "WGProducerGland" }));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Glass bones aren't offered to a species without bones, which would be points for nothing.</summary>
    [Test]
    public async Task GlassBonesNeedBonesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            var option = proto.Index<WGOrganOptionPrototype>("WGGlassBones");
            Assert.Multiple(() =>
            {
                foreach (var species in proto.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
                {
                    var body = InnateOrganBody.Of(HumanoidCharacterProfile.DefaultWithSpecies(species.ID), proto, factory);
                    if (InnateOrganRules.Refusal(option, body) != null)
                        continue;

                    var bones = body.Body!.Slots.Values.Any(slot => slot.Part is { } part
                        && proto.Index<EntityPrototype>(part).TryComp<WolfmedBodyPartComponent>(out var made, factory)
                        && made.FractureProfile != null);
                    Assert.That(bones, Is.True, $"{species.ID} has no bones.");
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Lungs aren't offered to a species that breathes the same way already, which would be points for nothing.</summary>
    [Test]
    public async Task LungsChangeSomethingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            Assert.Multiple(() =>
            {
                foreach (var species in proto.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
                {
                    var body = InnateOrganBody.Of(HumanoidCharacterProfile.DefaultWithSpecies(species.ID), proto, factory);
                    var own = body.Body?.Slots.Values.SelectMany(part => part.Organs)
                        .FirstOrDefault(organ => organ.Key == "lungs").Value;
                    if (own == null)
                        continue;

                    foreach (var option in proto.EnumeratePrototypes<WGOrganOptionPrototype>())
                    {
                        if (option.Breathes != null && InnateOrganRules.Refusal(option, body) == null)
                            Assert.That(Types(option.Organ!.Value), Is.Not.EquivalentTo(Types(own)), $"{option.ID} does nothing for {species.ID}.");
                    }
                }
            });

            IEnumerable<string> Types(string organ)
            {
                return proto.Index<EntityPrototype>(organ).TryComp<MetabolizerComponent>(out var comp, factory)
                    ? comp.MetabolizerTypes?.Select(type => type.Id) ?? []
                    : [];
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A character saved with the traits that became organs loads with the organs, those its body can have.</summary>
    [Test]
    public async Task FormerTraitsBecomeOrgansTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var factory = server.ResolveDependency<IComponentFactory>();

            string[] Load(string species, WGBiotype biotype, params string[] traits)
            {
                var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithBiotype(biotype);
                var saved = (HashSet<ProtoId<TraitPrototype>>) profile.TraitPreferences;
                saved.UnionWith(traits.Select(trait => new ProtoId<TraitPrototype>(trait)));
                profile.WithTraitsAsOrgans();
                Assert.That(profile.TraitPreferences, Is.Empty);
                return InnateOrganRules.Validate(profile.InnateOrgans, InnateOrganBody.Of(profile, proto, factory), Limits, proto)
                    .Select(pick => pick.Option.Id).ToArray();
            }

            Assert.Multiple(() =>
            {
                foreach (var (trait, options, _, _) in InnateOrganRules.FormerTraits)
                {
                    Assert.That(proto.HasIndex<TraitPrototype>(trait), Is.False, $"{trait} is still a trait.");
                    Assert.That(options.All(proto.HasIndex<WGOrganOptionPrototype>), Is.True, $"{trait} became nothing.");
                }

                Assert.That(Load("Human", WGBiotype.Default, "PlateletFactories", "BionicSpinarette"), Is.EquivalentTo(new[] { "WGMendingMarrow", "WGProducerGland" }));
                Assert.That(Load("Human", WGBiotype.Default, "LiquorLifeline"), Is.EqualTo(new[] { "WGDwarfLiver" }));
                Assert.That(Load("Human", WGBiotype.Default, "WGRadFiend"), Is.EqualTo(new[] { "WGRadSpleen" }));
                Assert.That(Load("IPC", WGBiotype.Default, "WGRadFiend", "NaniteRepairDrones"), Is.EquivalentTo(new[] { "WGRadShielding", "WGRepairNanites" }));
                Assert.That(Load("Human", WGBiotype.Default, "WGHemophagia"), Is.EqualTo(new[] { "WGHemophageTumor" }));
                Assert.That(Load("Human", WGBiotype.Default, "PlateletFactories", "WGHemophagia"), Is.EqualTo(new[] { "WGHemophageTumor" }), "It has no marrow of its own.");
                Assert.That(Load("Vox", WGBiotype.Default, "WGHemophagia"), Is.Empty, "It only grows in red blood.");

                var masked = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithInnateOrgans(new[] { Pick("WGMovedHeart", WGAugmentSlot.LeftArm) });
                ((HashSet<ProtoId<TraitPrototype>>) masked.TraitPreferences).Add("WGHemophagiaMasquerade");
                var kept = InnateOrganRules.Validate(masked.WithTraitsAsOrgans().InnateOrgans, InnateOrganBody.Of(masked, proto, factory), Limits, proto).Single();
                Assert.That(kept.Option.Id, Is.EqualTo("WGHemophageTumor"), "The tumor always took the heart, wherever it was.");
                Assert.That(kept.Settings["diet"], Is.EqualTo("Masquerade"));
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A marking named like a wing is listed as one or as none.</summary>
    [Test]
    public async Task WingMarkingsAreListedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var lists = server.ProtoMan.EnumeratePrototypes<WGWingMarkingsPrototype>().ToList();
            Assert.Multiple(() =>
            {
                foreach (var marking in lists.SelectMany(list => list.Markings.Concat(list.NotWings)))
                {
                    Assert.That(server.ProtoMan.HasIndex(marking), Is.True, $"{marking} is no marking.");
                }

                foreach (var marking in server.ProtoMan.EnumeratePrototypes<MarkingPrototype>())
                {
                    if (marking.MarkingCategory != MarkingCategories.Wings && !Regex.IsMatch(marking.ID, "Wing|wings"))
                        continue;

                    var listed = lists.Exists(list => list.Markings.Contains(marking.ID)) != lists.Exists(list => list.NotWings.Contains(marking.ID));
                    Assert.That(listed, Is.True, $"List {marking.ID} in _WG/InnateOrgans/wings.yml under markings or notWings.");
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ValidationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");

            List<string> Kept(HumanoidCharacterProfile profile, params WGOrganPick[] picks)
            {
                return InnateOrganRules.Validate(picks, InnateOrganBody.Of(profile, proto, factory), Limits, proto)
                    .Select(pick => $"{pick.Option}@{pick.Host}")
                    .ToList();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Kept(human, Pick("NoSuchOrgan"), Pick("WGProducerGland")), Is.EqualTo(new[] { "WGProducerGland@Chest" }), "Unknown options go.");
                Assert.That(Kept(human, Pick("WGNitrogenLungs"), Pick("WGVerdantLungs")), Is.EqualTo(new[] { "WGNitrogenLungs@Chest" }), "One organ a slot.");
                Assert.That(Kept(human, Pick("WGNightEyes", WGAugmentSlot.LeftArm)), Is.EqualTo(new[] { "WGNightEyes@Head" }), "An organ moves to where it can go.");
                Assert.That(Kept(human, Pick("WGVenomGland", WGAugmentSlot.Tail)), Is.EqualTo(new[] { "WGVenomGland@Chest" }), "A human has no tail.");
                Assert.That(Kept(human, Pick("WGVenomGland"), Pick("WGNightEyes")), Is.EqualTo(new[] { "WGNightEyes@Head" }), "7 points: the dearest goes.");
                Assert.That(Kept(human, Pick("WGVenomGland"), Pick("WGNightEyes"), Pick("WGSmallStomach")), Has.Count.EqualTo(3), "A drawback pays for it.");
                Assert.That(Kept(human, Pick("WGProducerGland"), Pick("WGFlightMuscles"), Pick("WGNitrogenLungs")), Has.Count.EqualTo(3), "7 - 1 is 6.");
                Assert.That(Kept(human.WithBiotype(WGBiotype.Synthetic), Pick("WGProducerGland")), Is.Empty, "No flesh in a synthetic body.");
                Assert.That(Kept(human.WithBiotype(WGBiotype.Synthetic), Pick("WGThreadSpinner", WGAugmentSlot.LeftArm)), Is.EqualTo(new[] { "WGThreadSpinner@LeftArm" }), "Metal limbs hold modules.");
                Assert.That(Kept(human, Pick("WGThreadSpinner")), Is.Empty, "No modules in flesh.");
                Assert.That(Kept(human.WithBiotype(WGBiotype.Synthetic), Pick("WGMovedPump", WGAugmentSlot.LeftLeg)), Has.Count.EqualTo(1));
                Assert.That(Kept(HumanoidCharacterProfile.DefaultWithSpecies("Synth"), Pick("WGMovedHeart", WGAugmentSlot.LeftLeg)), Has.Count.EqualTo(1));
                Assert.That(Kept(HumanoidCharacterProfile.DefaultWithSpecies("Moth"), Pick("WGFlightMuscles")), Is.Empty, "A moth has its own.");
                Assert.That(Kept(HumanoidCharacterProfile.DefaultWithSpecies("Vox"), Pick("WGNitrogenLungs")), Is.Empty);
                Assert.That(Kept(HumanoidCharacterProfile.DefaultWithSpecies("SlimePerson"), Pick("WGSmallStomach")), Is.Empty, "A slime has no stomach.");
            });

            // Three abilities, with points to spare.
            var three = InnateOrganRules.Validate(new[] { Pick("WGProducerGland"), Pick("WGVenomGland"), Pick("WGFlightMuscles") },
                InnateOrganBody.Of(human, proto, factory), new InnateOrganRules.Limits(99, 4, 2), proto);
            Assert.That(three.Select(pick => pick.Option.Id), Is.EqualTo(new[] { "WGProducerGland", "WGVenomGland" }));

            // What drawbacks give back is capped.
            Assert.That(InnateOrganRules.Spent(new[] { Pick("WGSmallStomach"), Pick("WGNitrogenLungs"), Pick("WGNightEyes", WGAugmentSlot.Head) }, 1, proto), Is.EqualTo(2));

            // An unknown choice falls back to the default.
            var venom = InnateOrganRules.Validate(new[] { Pick("WGVenomGland").With("venom", "Omnizine").With("other", "x") },
                InnateOrganBody.Of(human, proto, factory), Limits, proto).Single();
            Assert.That(venom.Settings, Is.EqualTo(new Dictionary<string, string> { ["venom"] = "WGVenomSlow" }));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A profile from a client keeps only what the rules allow, and what it keeps survives another check.</summary>
    [Test]
    public async Task ProfileKeepsValidPicksTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithInnateOrgans(new[] { Pick("WGVenomGland", WGAugmentSlot.LeftHand), Pick("WGFlightMuscles"), null! });
            profile.EnsureValid(pair.Player!, server.InstanceDependencyCollection);
            Assert.That(profile.InnateOrgans.Select(pick => $"{pick.Option}@{pick.Host}"), Is.EqualTo(new[] { "WGVenomGland@LeftHand" }));

            var copy = new HumanoidCharacterProfile(profile);
            Assert.That(copy.MemberwiseEquals(profile), Is.True);
            Assert.That(copy.WithInnateOrgans([]).MemberwiseEquals(profile), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
