#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Station.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.BuiltInRadio;

/// <summary>The keys a synthetic body spawns with are in its radio, and its player's chat box lists their channels.</summary>
[TestFixture]
public sealed class SyntheticLoadoutKeysTest : WolfmedGameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: playTimeTracker
  id: WGPlayTimeRadioTester

- type: loadout
  id: WGRadioTesterGear
  equipment:
    back: ClothingBackpack
    ears: ClothingHeadsetGrey

- type: loadout
  id: WGRadioTesterKey
  storage:
    back:
    - EncryptionKeyMedical

- type: loadoutGroup
  id: WGRadioTesterGearGroup
  name: generic-unknown
  loadouts:
  - WGRadioTesterGear

- type: loadoutGroup
  id: WGRadioTesterKeyGroup
  name: generic-unknown
  loadouts:
  - WGRadioTesterKey

- type: roleLoadout
  id: JobWGRadioTester
  groups:
  - WGRadioTesterGearGroup
  - WGRadioTesterKeyGroup

- type: startingGear
  id: WGRadioTesterStartingGear
  storage:
    back:
    - EncryptionKeyService

- type: job
  id: WGRadioTester
  playTimeTracker: WGPlayTimeRadioTester
  startingGear: WGRadioTesterStartingGear
";

    private static readonly string[] Keys = { "Medical", "Service" };

    [TestCase("WGCanine", WGBiotype.Synthetic)]
    [TestCase("Avali", WGBiotype.Synthetic)]
    [TestCase("IPC", WGBiotype.Default)]
    [TestCase("WGCanine", WGBiotype.Organic)]
    public async Task KeysGiveTheirChannels(string species, WGBiotype biotype)
    {
        var map = await CreateTestMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies(species).WithBiotype(biotype);
            mob = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, "WGRadioTester", profile, station: null);

            if (biotype != WGBiotype.Organic)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(SEntMan.GetComponent<EncryptionKeyHolderComponent>(mob).Channels, Is.SupersetOf(Keys), "The body's key holder.");
                    Assert.That(SEntMan.GetComponent<IntrinsicRadioTransmitterComponent>(mob).Channels.Select(c => c.Id), Is.SupersetOf(Keys), "It can't speak.");
                    Assert.That(SEntMan.GetComponent<ActiveRadioComponent>(mob).Channels.Select(c => c.Id), Is.SupersetOf(Keys), "It can't hear.");
                });
            }

            var minds = SEntMan.System<SharedMindSystem>();
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, mob);
        });
        await Pair.RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            Assert.That(chat.WgRadioChannels().Select(c => c.ID), Is.SupersetOf(Keys), "The chat box doesn't list them.");
        });
    }
}
