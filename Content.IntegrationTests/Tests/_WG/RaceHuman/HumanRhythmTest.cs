using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared._WG.RaceHuman.Rhythm;
using Content.Shared.Burial;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._WG.RaceHuman;

/// <summary>A Human's jobs get shorter while they keep to one kind, and only then. Oni keep the flat bonus of the same hands.</summary>
[TestFixture]
[TestOf(typeof(WGWorkRhythmSystem))]
public sealed class HumanRhythmTest
{
    private const string Quick = "WGTestRhythmHuman";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestRhythmHuman
  parent: MobHuman
  components:
  - type: WGWorkRhythm
    window: 5
";

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    [Test]
    public async Task JobKindsNameRealEvents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var known = server.ResolveDependency<IReflectionManager>().GetAllChildren<DoAfterEvent>().Select(type => type.Name).ToHashSet();
            var listed = new HashSet<string>();
            Assert.Multiple(() =>
            {
                foreach (var kind in server.ProtoMan.EnumeratePrototypes<WGJobKindPrototype>())
                {
                    foreach (var name in kind.Events)
                    {
                        Assert.That(known, Does.Contain(name), $"{kind.ID} lists an event that doesn't exist");
                        Assert.That(listed.Add(name), Is.True, $"{name} is in two kinds of job");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RhythmBuildsAndResets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var doAfter = entMan.System<SharedDoAfterSystem>();
        var godmode = entMan.System<SharedGodmodeSystem>();

        EntityUid human = default, oni = default;
        await server.WaitAssertion(() =>
        {
            var real = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(entMan.GetComponent<WGWorkRhythmComponent>(real).Window, Is.EqualTo(TimeSpan.FromSeconds(60)));
            entMan.DeleteEntity(real);

            // The break is cut short, since the test map has no air or warmth and a minute there downs a body.
            human = entMan.SpawnAttachedTo(Quick, map.GridCoords);
            oni = entMan.SpawnAttachedTo("MobOni", map.GridCoords.Offset(new System.Numerics.Vector2(2f, 0f)));
            VacuumProof.Protect(entMan, human);
            VacuumProof.Protect(entMan, oni);
        });

        await Job(human, new WeldFinishedEvent(), 0.85, "the first job");
        await Job(human, new WeldFinishedEvent(), 0.81, "the second");
        await Job(human, new WeldFinishedEvent(), 0.77, "the third");
        await Job(human, new WeldFinishedEvent(), 0.73, "the fourth");
        await Job(human, new WeldFinishedEvent(), 0.73, "the fifth");
        await Job(human, new AmmoFillDoAfterEvent(), 0.85, "reloading in the rhythm");
        await Job(human, new WeldFinishedEvent(), 0.73, "welding after a reload");
        await Job(human, new GraveDiggingDoAfterEvent(), 0.85, "another kind of job");
        await Job(human, new WeldFinishedEvent(), 0.85, "welding after another job");
        await Job(human, new WeldFinishedEvent(), 0.81, "welding again");

        await server.WaitAssertion(() =>
        {
            var rhythm = entMan.GetComponent<WGWorkRhythmComponent>(human);
            var until = rhythm.Until;
            Assert.That(doAfter.TryStartDoAfter(new DoAfterArgs(entMan, human, 1f, new WeldFinishedEvent(), human), out var dropped), Is.True);
            Assert.That(rhythm.Until, Is.GreaterThan(until), "a job under way doesn't hold the rhythm open");
            doAfter.Cancel(dropped);
            Assert.That(rhythm.Until, Is.EqualTo(until), "a dropped job won time");
            Assert.That(rhythm.Steps, Is.EqualTo(2));

            var airlock = entMan.SpawnAttachedTo("Airlock", map.GridCoords.Offset(new System.Numerics.Vector2(0f, 3f)));
            var door = new DoAfterArgs(entMan, human, 1f, new WeldFinishedEvent(), human, airlock);
            Assert.That(entMan.System<WGJobKindSystem>().TryGetKind(door, out _), Is.False, "welding a door counts as a job");
            entMan.DeleteEntity(airlock);
        });

        await server.WaitAssertion(() =>
        {
            // A body with wounds reports its damage as ticks, so this has to come through the hit on a part.
            godmode.DisableGodmode(human);
            var hit = new DamageSpecifier(server.ProtoMan.Index(Blunt), 5);
            entMan.System<DamageableSystem>().TryChangeDamage(human, hit, ignoreResistances: true);
            Assert.That(entMan.GetComponent<WGWorkRhythmComponent>(human).Steps, Is.Zero, "a hit left the rhythm going");
            godmode.EnableGodmode(human);
        });
        await Job(human, new WeldFinishedEvent(), 0.85, "the first job after a hit");

        await pair.RunSeconds(6);
        await Job(human, new WeldFinishedEvent(), 0.85, "a job after a long break");

        await Job(oni, new WeldFinishedEvent(), 0.81, "an oni's first job");
        await Job(oni, new WeldFinishedEvent(), 0.81, "an oni's second job");

        await pair.CleanReturnAsync();
        return;

        async Task Job(EntityUid user, DoAfterEvent ev, double expected, string what)
        {
            await server.WaitAssertion(() =>
            {
                var args = new DoAfterArgs(entMan, user, 1f, ev, user);
                Assert.That(doAfter.TryStartDoAfter(args), Is.True, what);
                Assert.That(args.Delay.TotalSeconds, Is.EqualTo(expected).Within(0.005), what);
            });
            await pair.RunSeconds(1.1f);
        }
    }
}
