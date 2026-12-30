#nullable enable
using System.Linq;
using Content.Server._WG.MeridianTraits;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.Augments;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.MeridianTraits;

/// <summary>
/// Every Meridian trait applies to a human, Deaf survives its deafness being removed, and exclusive traits can't be
/// taken together.
/// </summary>
[TestFixture]
public sealed class MeridianTraitsTest
{
    // Exclusive traits go on separate mobs.
    private static readonly string[][] TraitSets =
    {
        new[] { "WGDeaf", "WGPseudobulbarAffect", "WGIlluminated", "WGRadFiend", "WGHardenedSoles", "WGCanineTraits" },
        new[] { "WGFragility" },
        new[] { "WGAvianTraits" },
        new[] { "WGReptilianTraits" },
    };

    [Test]
    public async Task TraitsApplyAndDeafnessStays()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var map = await pair.CreateTestMap();

        var mobs = new EntityUid[TraitSets.Length];
        await server.WaitPost(() =>
        {
            for (var i = 0; i < TraitSets.Length; i++)
            {
                mobs[i] = entMan.Spawn("MobHuman", map.MapCoords);
                foreach (var id in TraitSets[i])
                {
                    entMan.AddComponents(mobs[i], protoMan.Index<TraitPrototype>(id).Components, false);
                }
            }

            entMan.RemoveComponent<DeafComponent>(mobs[0]);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < TraitSets.Length; i++)
            {
                foreach (var id in TraitSets[i])
                {
                    foreach (var entry in protoMan.Index<TraitPrototype>(id).Components.Values)
                    {
                        Assert.That(entMan.HasComponent(mobs[i], entry.Component.GetType()),
                            $"{id} should add {entry.Component.GetType().Name}.");
                    }
                }
            }

            Assert.That(entMan.HasComponent<WGPermanentDeafComponent>(mobs[0]));
            Assert.That(entMan.HasComponent<DeafComponent>(mobs[0]), "Permanent deafness should come back.");
            Assert.That(entMan.GetComponent<DamageProtectionBuffComponent>(mobs[0]).Modifiers, Contains.Key("radFiend"));
            Assert.That(entMan.GetComponent<DamageProtectionBuffComponent>(mobs[1]).Modifiers, Contains.Key("fragility"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Feedback #2121: a mob holds one damage buff, so Rad Fiend was dropped on a body with Dermal Armor, and the armor
    /// on a body with Rad Fiend. Both count in either order, a torso hurt until it switches off takes only the armor
    /// and gives it back healed, and taking the armor out leaves the trait.
    /// </summary>
    [Test]
    public async Task DamageTraitJoinsDermalArmorTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        await server.WaitAssertion(() =>
        {
            var surgeons = entMan.System<AutoSurgeonSystem>();
            var kit = entMan.GetComponent<AutoSurgeonComponent>(entMan.SpawnAttachedTo("AutosurgeonDermalArmorPDV", map.GridCoords));
            var station = entMan.SpawnAttachedTo(null, map.GridCoords);

            string[] Buffs(EntityUid mob) => entMan.TryGetComponent(mob, out DamageProtectionBuffComponent? buff)
                ? buff.Modifiers.Keys.ToArray()
                : System.Array.Empty<string>();

            // What a badly hurt torso raises, and again once it has healed.
            void SwitchTorso(EntityUid mob, bool on)
            {
                var torso = entMan.System<SharedBodySystem>().GetBodyChildrenOfType(mob, BodyPartType.Torso).Single().Id;
                var ev = new BodyPartEnableChangedEvent(on);
                entMan.EventBus.RaiseLocalEvent(torso, ref ev);
            }

            // The spawn order: implants are fitted with the body, traits once it has a player.
            foreach (var (trait, key) in new[] { ("WGRadFiend", "radFiend"), ("WGFragility", "fragility"), ("HardenedLymphocytes", "lymphocytes") })
            {
                var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                Assert.That(surgeons.WgApplyUpgrade(mob, kit), "The armor didn't go in.");
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithTraitPreference(trait, server.ProtoMan);
                entMan.EventBus.RaiseLocalEvent(mob,
                    new PlayerSpawnCompleteEvent(mob, session, "Contractor", false, true, 1, station, profile), true);
                Assert.That(Buffs(mob), Is.EquivalentTo(new[] { "dermal", key }), $"{trait} was dropped on a body with Dermal Armor.");

                SwitchTorso(mob, false);
                Assert.That(Buffs(mob), Is.EquivalentTo(new[] { key }), $"A disabled torso took {trait} along with the armor.");
                SwitchTorso(mob, true);
                Assert.That(Buffs(mob), Is.EquivalentTo(new[] { "dermal", key }), $"The healed torso didn't give the armor back beside {trait}.");
                entMan.DeleteEntity(mob);
            }

            // Armor bought after the spawn, then taken out.
            var late = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            ProtoId<TraitPrototype> radFiend = "WGRadFiend";
            entMan.AddComponents(late, server.ProtoMan.Index(radFiend).Components, false);
            Assert.That(surgeons.WgApplyUpgrade(late, kit), "The armor didn't go in.");
            Assert.That(Buffs(late), Is.EquivalentTo(new[] { "dermal", "radFiend" }), "Dermal Armor was dropped on a body with Rad Fiend.");
            SwitchTorso(late, false);
            Assert.That(Buffs(late), Is.EquivalentTo(new[] { "radFiend" }), "A disabled torso took Rad Fiend along with the armor.");
            SwitchTorso(late, true);
            Assert.That(Buffs(late), Is.EquivalentTo(new[] { "dermal", "radFiend" }), "The healed torso didn't give the armor back.");

            var torso = entMan.System<SharedBodySystem>().GetBodyChildrenOfType(late, BodyPartType.Torso).Single();
            entMan.System<WGAugmentExtractionSystem>().Remove((torso.Id, torso.Component), kit);
            Assert.That(Buffs(late), Is.EquivalentTo(new[] { "radFiend" }), "Taking the armor out took the trait with it.");
        });

        await pair.CleanReturnAsync();
    }

    private static readonly ProtoId<TraitPrototype>[] SpeciesAccentTraits =
    {
        "WGCanineTraits",
        "WGAvianTraits",
        "WGReptilianTraits",
    };

    [Test]
    public async Task ExclusiveTraitsAreDropped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies();
            var traits = new ProtoId<TraitPrototype>[] { "WGRadFiend", "WGFragility" };
            Assert.That(profile.GetValidTraits(traits, server.ProtoMan),
                Is.EquivalentTo(new ProtoId<TraitPrototype>[] { "WGFragility" }));

            for (var i = 0; i < SpeciesAccentTraits.Length; i++)
            {
                for (var j = i + 1; j < SpeciesAccentTraits.Length; j++)
                {
                    var pairing = new[] { SpeciesAccentTraits[i], SpeciesAccentTraits[j] };
                    Assert.That(profile.GetValidTraits(pairing, server.ProtoMan), Has.Count.EqualTo(1),
                        $"Only one species accent trait should be kept from {pairing[0]} and {pairing[1]}.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
