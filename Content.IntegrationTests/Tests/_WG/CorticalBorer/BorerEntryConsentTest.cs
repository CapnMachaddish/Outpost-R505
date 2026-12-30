using System.Collections.Generic;
using Content.Server._WG.CorticalBorer;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Body.Components;
using Content.Shared._Common.Consent;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Body.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CorticalBorer;

/// <summary>
/// The borer entry toggle starts on, an explicit "off" refuses borers, and only the non-default state is stored.
/// A synthetic brain refuses a borer whatever the toggle says.
/// </summary>
[TestFixture]
[TestOf(typeof(BorerEntryConsentSystem))]
public sealed class BorerEntryConsentTest
{
    private const string HostProto = "MobHuman";
    private const string BorerProto = "MobCorticalBorer";

    [Test]
    public async Task ToggleGatesEntry()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var entry = entMan.System<BorerEntryConsentSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var borer = entMan.SpawnAttachedTo(BorerProto, map.GridCoords);
            var host = entMan.SpawnAttachedTo(HostProto, map.GridCoords);
            Assert.That(entry.Allows(borer, host), Is.True, "A body with no consent settings refused a borer.");

            var consent = entMan.EnsureComponent<ConsentComponent>(host);
            Assert.That(entry.Allows(borer, host), Is.True, "The toggle didn't default to on.");

            consent.ConsentSettings = new PlayerConsentSettings(string.Empty,
                new Dictionary<ProtoId<ConsentTogglePrototype>, string> { [BorerEntryConsentSystem.Toggle] = "off" });
            Assert.That(entry.Allows(borer, host), Is.False, "Turning the toggle off didn't refuse the borer.");

            var off = new PlayerConsentSettings(string.Empty,
                new Dictionary<ProtoId<ConsentTogglePrototype>, string> { [BorerEntryConsentSystem.Toggle] = "off" });
            off.EnsureValid(cfg, protoMan);
            Assert.That(off.Toggles.ContainsKey(BorerEntryConsentSystem.Toggle), Is.True, "An off state wasn't stored.");

            var on = new PlayerConsentSettings(string.Empty,
                new Dictionary<ProtoId<ConsentTogglePrototype>, string> { [BorerEntryConsentSystem.Toggle] = "on" });
            on.EnsureValid(cfg, protoMan);
            Assert.That(on.Toggles.ContainsKey(BorerEntryConsentSystem.Toggle), Is.False, "The default state was stored.");

            entMan.DeleteEntity(borer);
            entMan.DeleteEntity(host);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A consenting host with a synthetic brain refuses a borer (#1068); a consenting organic one doesn't.</summary>
    [Test]
    public async Task SyntheticBrainRefusesEntry()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var entry = entMan.System<BorerEntryConsentSystem>();
        var intoxication = entMan.System<WGIntoxicationSystem>();
        var body = entMan.System<SharedBodySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            EntityUid Consenting(string proto)
            {
                var host = entMan.SpawnAttachedTo(proto, map.GridCoords);
                entMan.EnsureComponent<ConsentComponent>(host).ConsentSettings = new PlayerConsentSettings(string.Empty,
                    new Dictionary<ProtoId<ConsentTogglePrototype>, string> { [BorerEntryConsentSystem.Toggle] = "on" });
                return host;
            }

            var borer = entMan.SpawnAttachedTo(BorerProto, map.GridCoords);
            var organic = Consenting(HostProto);
            Assert.That(intoxication.IsNeurowareHost(organic), Is.False, "A human spawned with a synthetic brain.");
            Assert.That(entry.Allows(borer, organic), Is.True, "A consenting organic host refused a borer.");

            // A human whose brain was swapped for a neuroware host, the way a positronic brain is marked.
            var swapped = Consenting(HostProto);
            var brains = body.GetBodyOrganEntityComps<BrainComponent>(swapped);
            Assert.That(brains, Is.Not.Empty, "The human has no brain organ.");
            entMan.AddComponent<WGNeurowareHostComponent>(brains[0].Owner);
            Assert.That(entry.Allows(borer, swapped), Is.False, "A consenting host with a synthetic brain let a borer in.");

            entMan.RemoveComponent<WGNeurowareHostComponent>(brains[0].Owner);
            Assert.That(entry.Allows(borer, swapped), Is.True, "Taking the synthetic brain out still refused the borer.");

            // An IPC's positronic brain carries the marker from its prototype.
            var ipc = Consenting("MobIPC");
            Assert.That(intoxication.IsNeurowareHost(ipc), Is.True, "An IPC's positronic brain isn't a neuroware host.");
            Assert.That(entry.Allows(borer, ipc), Is.False, "A consenting IPC let a borer in.");

            entMan.DeleteEntity(borer);
            entMan.DeleteEntity(organic);
            entMan.DeleteEntity(swapped);
            entMan.DeleteEntity(ipc);
        });

        await pair.CleanReturnAsync();
    }
}
