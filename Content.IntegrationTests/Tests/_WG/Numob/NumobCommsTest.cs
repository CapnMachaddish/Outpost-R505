#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A radio report reaches allies of the caller's group only after its delay, sends its responders and braces the rest,
/// sends no more than the net cap at one hostile across reports, never reaches another group, and a jammer stops it.
/// </summary>
[TestFixture]
[TestOf(typeof(MobCommsSystem))]
public sealed class NumobCommsTest
{
    [Test]
    public async Task RadioReportReachesCappedAlliesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var allies = new List<EntityUid>();
        EntityUid outsider = default, hostile = default, jammed = default;

        int Responding(EntityUid target) => allies.Count(ally => entMan.GetComponent<MobCommsComponent>(ally).RespondingTo == target);

        void Report(EntityUid caller, EntityUid target)
        {
            var position = entMan.System<SharedTransformSystem>().GetMapCoordinates(target);
            entMan.System<MobCommsSystem>().Report((caller, entMan.GetComponent<MobSensesComponent>(caller)), position,
                null, target, timing.CurTime);
            Assert.That(entMan.GetComponent<MobCommsComponent>(caller).Pending, Is.Not.Null, "the report did not start");
        }

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() =>
            {
                NumobTestKit.Floor(pair, map, 30, 6);
                var mapSys = entMan.System<SharedMapSystem>();
                var other = mapSys.CreateGridEntity(map.MapId);
                mapSys.SetTile(other, new Vector2i(0, 0), map.Tile.Tile);
                entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(4f, 8f)));

                hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 28, 3));
                jammed = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 28, 1));
                for (var i = 0; i < 8; i++)
                {
                    allies.Add(NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1 + i * 2, 3), awake: true));
                }

                // Same faction and in range, on another ship: another group.
                outsider = NumobTestKit.Mob(entMan, NumobTestKit.Merc, new EntityCoordinates(other, new Vector2(0.5f, 0.5f)), awake: true);
                foreach (var mob in allies.Append(outsider))
                {
                    Assert.That(entMan.GetComponent<MobCommsComponent>(mob).Kind, Is.EqualTo(MobCommsKind.Radio),
                        "Precondition: mercenaries carry radios.");
                    var senses = entMan.GetComponent<MobSensesComponent>(mob);
                    senses.NextSense = timing.CurTime + TimeSpan.FromHours(1);
                }

                var groups = entMan.System<MobGroupSystem>();
                Assert.That(groups.SameGroup(allies[0], allies[1]), Is.True, "Precondition: the allies are one group.");
                Assert.That(groups.SameGroup(allies[0], outsider), Is.False, "Precondition: the outsider is another group.");
                Assert.That(entMan.System<NumobSystem>().IsAlly(allies[0], outsider), Is.True, "Precondition: the outsider is an ally.");
                Report(allies[0], hostile);
                Assert.That(Responding(hostile), Is.Zero, "the report went out before its delay");
            });

            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
            {
                var comms = entMan.GetComponent<MobCommsComponent>(allies[0]);
                Assert.That(comms.Pending, Is.Null, "the report stayed pending after it went out");
                Assert.That(Responding(hostile), Is.EqualTo(comms.Responders), "the report sent other than its responders");
                Assert.That(entMan.GetComponent<MobCommsComponent>(allies[1]).RespondingTo, Is.EqualTo(hostile),
                    "the nearest ally was not sent");
                Assert.That(entMan.GetComponent<MobSensesComponent>(allies[7]).BracedUntil, Is.GreaterThan(timing.CurTime),
                    "an ally not sent was not braced");
                Assert.That(entMan.GetComponent<MobCommsComponent>(outsider).RespondingTo, Is.Null, "another group was sent");
                Assert.That(entMan.GetComponent<MobSensesComponent>(outsider).BracedUntil, Is.LessThan(timing.CurTime),
                    "another group heard the report");
                Report(allies[7], hostile);
            });

            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
            {
                var cap = entMan.GetComponent<MobCommsComponent>(allies[0]).NetCap;
                Assert.That(Responding(hostile), Is.EqualTo(cap), "a second report did not fill the net");
                Report(allies.First(ally => entMan.GetComponent<MobCommsComponent>(ally).RespondingTo == null
                    && entMan.GetComponent<MobCommsComponent>(ally).Pending == null && ally != allies[0] && ally != allies[7]), hostile);
            });

            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
            {
                var cap = entMan.GetComponent<MobCommsComponent>(allies[0]).NetCap;
                Assert.That(Responding(hostile), Is.EqualTo(cap), "reports chained past the net cap");

                // A jammer beside the caller keeps the next report off the air.
                var caller = allies.Last(ally => entMan.GetComponent<MobCommsComponent>(ally) is { RespondingTo: null, Pending: null }
                    && timing.CurTime >= entMan.GetComponent<MobCommsComponent>(ally).NextReport);
                var jammer = entMan.SpawnAttachedTo("RadioJammer", entMan.GetComponent<TransformComponent>(caller).Coordinates);
                entMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
                Report(caller, jammed);
            });

            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
            {
                Assert.That(Responding(jammed), Is.Zero, "a jammed report got through");
            });
        });

        await pair.CleanReturnAsync();
    }
}
