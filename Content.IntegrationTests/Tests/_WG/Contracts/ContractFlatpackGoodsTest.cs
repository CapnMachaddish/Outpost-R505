#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// A supply line asking for a machine's flatpack takes one a flatpacker made, which is a base flatpack set to the machine,
/// as well as the machine's own flatpack prototype and a faction's variant of the machine; not one of another machine, a
/// cheaper variant such as a small thruster, nor salvaged hardware. Every such line can be filled from a board.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractFlatpackGoodsTest
{
    [Test]
    public async Task FlatpackerFlatpacksFillTheirLine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var flatpacks = entMan.System<SharedFlatpackSystem>();
        var matches = typeof(WGContractSystem).GetMethod("Matches", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var thrusters = new WGContractGoods { Entity = "ThrusterFlatpack" };
        var gyroscopes = new WGContractGoods { Entity = "GyroscopeFlatpack" };

        await server.WaitAssertion(() =>
        {
            int Count(WGContractGoods line, EntityUid uid) => (int) matches.Invoke(contracts, new object[] { line, uid })!;

            EntityUid Pack(string flatpack, string machine)
            {
                var uid = entMan.SpawnEntity(flatpack, map.GridCoords);
                flatpacks.SetupSalvagedFlatpack(uid, machine, "flatpack", "flatpack");
                return uid;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Count(thrusters, entMan.SpawnEntity("ThrusterFlatpack", map.GridCoords)), Is.EqualTo(1),
                    "The line refused its own flatpack prototype.");
                Assert.That(Count(thrusters, Pack("BaseFlatpack", "Thruster")), Is.EqualTo(1),
                    "The line refused a thruster flatpack from a flatpacker.");
                Assert.That(Count(thrusters, Pack("BaseFlatpack", "ThrusterNfsd")), Is.EqualTo(1),
                    "The line refused a TSF thruster flatpack.");
                Assert.That(Count(gyroscopes, Pack("BaseFlatpack", "GyroscopeSecurity")), Is.EqualTo(1),
                    "The line refused a security gyroscope flatpack.");
                Assert.That(Count(thrusters, Pack("BaseFlatpack", "Gyroscope")), Is.Zero,
                    "The line took a gyroscope flatpack for a thruster.");
                Assert.That(Count(thrusters, Pack("BaseFlatpack", "SmallThruster")), Is.Zero,
                    "The line took a small thruster for a full one.");
                Assert.That(Count(gyroscopes, Pack("BaseFlatpack", "SmallGyroscopeNfsd")), Is.Zero,
                    "The line took a small gyroscope for a full one.");
                Assert.That(Count(thrusters, Pack("WGSalvagedFlatpack", "Thruster")), Is.Zero,
                    "The line took a salvaged thruster.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every supply line that names a flatpack has a board a flatpacker packs into a flatpack it takes.</summary>
    [Test]
    public async Task EveryFlatpackLineHasABoard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var contracts = server.EntMan.System<WGContractSystem>();

        await server.WaitAssertion(() =>
        {
            var boards = new List<EntProtoId>();
            foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract)
                    continue;

                if (proto.TryGetComponent<MachineBoardComponent>(out var machine, factory) && machine.Flatpackable)
                    boards.Add(machine.Prototype);
                else if (proto.TryGetComponent<ComputerBoardComponent>(out var computer, factory) && computer.Prototype is { } made)
                    boards.Add(made);
            }

            var problems = new List<string>();
            foreach (var contract in protos.EnumeratePrototypes<WGContractPrototype>())
            {
                if (contract.Objective is not WGContractSupply supply)
                    continue;

                foreach (var goods in supply.Goods)
                {
                    if (goods.Entity is not { } wanted
                        || !protos.Index<EntityPrototype>(wanted).TryGetComponent<FlatpackComponent>(out _, factory))
                        continue;

                    if (!boards.Any(made => contracts.FlatpackFits(wanted, made)))
                        problems.Add($"{contract.ID}: no board packs into {wanted}");
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        });

        await pair.CleanReturnAsync();
    }
}
