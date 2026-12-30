#nullable enable
using System.Linq;
using Content.Server._WG.BloodChemistry;
using Content.Server._WG.BloodColour;
using Content.Server.Body.Components;
using Content.Shared._WG.BloodColour;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// A pick swaps a mob's blood for the chemistry's reagent and clearing it gives the native blood back; a profile does
/// the same and keeps its blood colour on the new blood; locked and unnamed bloods ignore a pick.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBloodChemistrySystem))]
public sealed class BloodChemistryApplyTest
{
    private static readonly Color Green = Color.FromHex("#20C040");

    [Test]
    public async Task ApplyAndClearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();

        EntityUid picked = default, fresh = default;
        await server.WaitPost(() =>
        {
            picked = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            fresh = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
        });

        // Lets the forensics system give the blood its DNA first.
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var stream = entMan.GetComponent<BloodstreamComponent>(picked);
            var volume = BloodChemistryKit.Blood(entMan, picked);
            var dna = Dna(entMan, picked);
            Assert.That(dna, Is.Not.Empty, "The blood carries no DNA to keep.");

            chemistry.Apply(picked, BloodChemistryKit.Haemerythrin);
            Assert.Multiple(() =>
            {
                Assert.That(stream.BloodReagent.Id, Is.EqualTo("WGHaemerythrinBlood"));
                Assert.That(BloodChemistryKit.Blood(entMan, picked), Is.EqualTo(volume), "The swap changed the blood volume.");
                Assert.That(Held(entMan, picked), Is.EquivalentTo(new[] { "WGHaemerythrinBlood" }));
                Assert.That(Dna(entMan, picked), Is.EquivalentTo(dna), "The swap lost the blood's DNA.");
                Assert.That(entMan.TryGetComponent(picked, out WGBloodChemistryComponent? comp), "No pick was recorded.");
                Assert.That(comp?.Chemistry, Is.EqualTo(BloodChemistryKit.Haemerythrin));
                Assert.That(comp?.NativeReagent.Id, Is.EqualTo("Blood"));
            });

            chemistry.Apply(picked, null);
            Assert.Multiple(() =>
            {
                Assert.That(stream.BloodReagent.Id, Is.EqualTo("Blood"), "Clearing the pick didn't restore Blood.");
                Assert.That(BloodChemistryKit.Blood(entMan, picked), Is.EqualTo(volume));
                Assert.That(Held(entMan, picked), Is.EquivalentTo(new[] { "Blood" }));
                Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(picked), Is.False);
            });

            var freshStream = entMan.GetComponent<BloodstreamComponent>(fresh);
            var freshVolume = BloodChemistryKit.Blood(entMan, fresh);
            chemistry.Apply(fresh, null);
            Assert.Multiple(() =>
            {
                Assert.That(freshStream.BloodReagent.Id, Is.EqualTo("Blood"), "Clearing nothing changed the blood.");
                Assert.That(BloodChemistryKit.Blood(entMan, fresh), Is.EqualTo(freshVolume));
                Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(fresh), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loaded profile applies its pick before the blood colour, so the colour lands on the new blood.</summary>
    [Test]
    public async Task ProfileTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        await server.WaitAssertion(() =>
        {
            var humanoid = entMan.System<SharedHumanoidAppearanceSystem>();
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human");

            var plain = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            humanoid.LoadProfile(plain, profile.WithBloodColor(null).WithBloodChemistry(BloodChemistryKit.Haemerythrin));
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<BloodstreamComponent>(plain).BloodReagent.Id, Is.EqualTo("WGHaemerythrinBlood"),
                    "The profile's pick was not applied.");
                Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(plain));
            });

            var coloured = entMan.SpawnAttachedTo(BloodChemistryKit.Human, map.GridCoords);
            humanoid.LoadProfile(coloured, profile.WithBloodColor(Green).WithBloodChemistry(BloodChemistryKit.Haemerythrin));
            var colour = entMan.GetComponent<WGBloodColourComponent>(coloured);
            var blood = BloodChemistryKit.BloodSolution(entMan, coloured);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<BloodstreamComponent>(coloured).BloodReagent.Id, Is.EqualTo("WGHaemerythrinBlood"));
                Assert.That(colour.Color, Is.EqualTo(Green));
                Assert.That(colour.Reagent?.Id, Is.EqualTo("WGHaemerythrinBlood"), "The colour was set for the old blood.");
                Assert.That(entMan.System<WGBloodColourSystem>().GetColour(coloured), Is.EqualTo(Green));
                Assert.That(blood.Contents.All(r => r.Reagent.Prototype == "WGHaemerythrinBlood"
                                                    && WGBloodColourData.ColourOf(r.Reagent) == Green),
                    "The new blood doesn't carry the profile's colour.");
            });

            entMan.DeleteEntity(plain);
            entMan.DeleteEntity(coloured);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AvaliPickClearsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();

        await server.WaitAssertion(() =>
        {
            var avali = entMan.SpawnAttachedTo(BloodChemistryKit.Avali, map.GridCoords);
            var stream = entMan.GetComponent<BloodstreamComponent>(avali);
            Assert.That(stream.BloodReagent.Id, Is.EqualTo("AvaliBlood"), "The fixture is not Avali-blooded.");

            chemistry.Apply(avali, BloodChemistryKit.Haemerythrin);
            Assert.That(stream.BloodReagent.Id, Is.EqualTo("WGHaemerythrinBlood"), "The pick was not applied to an Avali.");

            chemistry.Apply(avali, null);
            Assert.Multiple(() =>
            {
                Assert.That(stream.BloodReagent.Id, Is.EqualTo("AvaliBlood"), "Clearing the pick didn't give the Avali its own blood.");
                Assert.That(Held(entMan, avali), Is.EquivalentTo(new[] { "AvaliBlood" }));
                Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(avali), Is.False);
            });

            entMan.DeleteEntity(avali);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PickIgnoredTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var chemistry = entMan.System<WGBloodChemistrySystem>();

        await server.WaitAssertion(() =>
        {
            var slime = entMan.SpawnAttachedTo(BloodChemistryKit.SlimePerson, map.GridCoords);
            var ipc = entMan.SpawnAttachedTo(BloodChemistryKit.Ipc, map.GridCoords);
            var slimeBlood = entMan.GetComponent<BloodstreamComponent>(slime).BloodReagent.Id;
            var ipcBlood = entMan.GetComponent<BloodstreamComponent>(ipc).BloodReagent.Id;
            Assert.Multiple(() =>
            {
                Assert.That(chemistry.GetChemistry(slime)?.Locked, Is.True, "Slime blood should be a locked chemistry.");
                Assert.That(chemistry.GetChemistry(ipc), Is.Null, "An IPC's fluid should belong to no chemistry.");
            });

            chemistry.Apply(slime, BloodChemistryKit.Haemerythrin);
            chemistry.Apply(ipc, BloodChemistryKit.Haemerythrin);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<BloodstreamComponent>(slime).BloodReagent.Id, Is.EqualTo(slimeBlood),
                    "A slime person's locked blood took a pick.");
                Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(slime), Is.False);
                Assert.That(entMan.GetComponent<BloodstreamComponent>(ipc).BloodReagent.Id, Is.EqualTo(ipcBlood),
                    "An IPC's fluid took a pick.");
                Assert.That(entMan.HasComponent<WGBloodChemistryComponent>(ipc), Is.False);
            });

            entMan.DeleteEntity(slime);
            entMan.DeleteEntity(ipc);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The distinct reagents in a mob's bloodstream.</summary>
    private static string[] Held(IEntityManager entMan, EntityUid mob)
    {
        return BloodChemistryKit.BloodSolution(entMan, mob).Contents.Select(r => r.Reagent.Prototype).Distinct().ToArray();
    }

    /// <summary>The distinct DNA strings on a mob's blood.</summary>
    private static string[] Dna(IEntityManager entMan, EntityUid mob)
    {
        return BloodChemistryKit.BloodSolution(entMan, mob).Contents
            .SelectMany(r => r.Reagent.Data?.OfType<DnaData>() ?? Enumerable.Empty<DnaData>())
            .Select(d => d.DNA)
            .Distinct()
            .ToArray();
    }
}
