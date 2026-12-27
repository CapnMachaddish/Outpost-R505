#nullable enable
using Content.Shared._Goobstation.Autosurgeon;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>An augment's autosurgeon keeps to the creator's host rule: the flesh-only Pain Editor refuses an IPC.</summary>
[TestFixture]
[TestOf(typeof(AutoSurgeonSystem))]
public sealed class AutosurgeonHostTest
{
    [Test]
    public async Task PainEditorRefusesChassis()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var surgeons = server.System<AutoSurgeonSystem>();

        await server.WaitAssertion(() =>
        {
            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ipc = entities.SpawnAttachedTo("MobIPC", map.GridCoords);
            var editor = entities.SpawnAttachedTo("WGAutosurgeonPainEditor", map.GridCoords);
            var surgeon = (editor, entities.GetComponent<AutoSurgeonComponent>(editor));

            Assert.Multiple(() =>
            {
                Assert.That(surgeons.WgRefusesHost(surgeon, human, human), Is.False, "The Pain Editor refused a human.");
                Assert.That(surgeons.WgRefusesHost(surgeon, ipc, ipc), Is.True, "The Pain Editor would go in an IPC.");
            });

            entities.DeleteEntity(human);
            entities.DeleteEntity(ipc);
            entities.DeleteEntity(editor);
        });

        await pair.CleanReturnAsync();
    }
}
