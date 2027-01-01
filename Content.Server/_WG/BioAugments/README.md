# BioAugments

Bioaugments: xenonid and Chimera mutations that organic characters buy with black goo or ichor and thalers, and the
goo, serum and medicine around them.

Xenonids killed on Aerumna during the first hour of the round yield a tenth of the usual black goo from blood
and hearts. Moving the body or waiting to dissect it does not change the yield.

Normally a sealed blood sample grinds into 15u of black goo. Hearts yield 15/35/75/200u
by tier, a Blood Queen heart yields 350u and a hive plasma sample yields 40u. Grinding consumes the specimen.
Attach an empty vial or beaker to a standard reagent grinder and select Grind. The entire yield must fit.
Use a bluespace beaker for royal hearts. Use a powered
personal deposit ATM to bank pure goo from a syringe, vial or beaker. One whole unit buys one dose.
Each character can bank 1000u independently of serum. Excess and fractional units
stay in the container. The ATM holds each deposit until the
profile write succeeds. If the write fails it returns the goo to the vessel, or to beakers at the ATM
if the original vessel is gone, contaminated or lacks room.

Both personal ATM menus let the deployed character withdraw whole units. A large beaker (up to 120u)
or a black metal barrel (121–1000u) appears at their feet after the debit saves. The empty container
has no resale value. The ATM help button opens Medical → Black Goo.
Register new reserves in `WGBankedChemical.All` with their profile accessors. Deposits and withdrawals
share the same per-slot write lock in `ServerPreferencesManager.Goo.cs`. Transfers are refused while a
Viper payment is pending. Reconnects and lobby refreshes wait for the player's chemical writes.

Mix royal jelly into black goo in a vial or beaker. Each unit of jelly becomes one unit of goo, so a 10u
jar added to 15u from a blood sample gives 25u. The reaction requires some goo to start. Wolfmed blocks
it in the stomach and bloodstream so royal jelly still works as medicine for bioaugmented characters.

Each round bioaugmented characters start with 150u of stem cell serum. Only a stem cell serum medipen
refills the reserve. Medical cargo sells three prefilled 50u pens for 3,500 thalers. To make serum,
heat equal parts protein, sugar and iron to at least 350 K. This keeps ordinary blood centrifugation
from producing serum. Wolfmed blocks the reaction inside bodies.
A Medical Assembler combines one blank medipen and 50u of serum into a single-use injector in five seconds.
Use it in hand or apply it to another host. Each unit delivered restores one unit up to the cap.
Drinking serum or injecting it with a syringe or ordinary hypospray does not refuel mutations.
Blood draws, transfusions and chemical purges leave serum alone. Bleeding costs 1u of serum per 10u of
blood lost, even in small increments. Tune `BleedLossPercent` in `WGBioAugmentSystem.Blood.cs` to change this.
Order a mutagen suppressant crate under Medical at a cargo request computer (3,500 thalers for five doses).
Use a dose in hand or apply it to a critical patient to pause powers, upkeep and rejection for 15 minutes.
Bleeding still costs serum and suppression leaves existing injuries in place.
Black goo does not restore serum. Unadapted bodies exposed to goo become light-sensitive and clear up to 5u every ten seconds, taking poison damage per unit.

In the character creator, open Augments and choose Cyberware or Bioaugments. Organic characters can rewrite
their DNA by selecting a mutation card. All body shapes use the same list. Remove the old loadout and save
before switching paths. Cybernetic traits, autosurgeons and grafts carrying cyberware are incompatible even
during suppression. Losing or transplanting tissue never removes or transfers a mutation. As with cyberware,
survive in your own body or enter cryo to keep your mutations. Death, cloning and respawning forfeit them.

[Chimera mutations](../Carcinoma/README.md) use progenitor ichor. Xenonid mutations use black goo. Each character can bank 1,000u of each. The server verifies both balances and settles the whole order on save.

Each xenonid mutation costs 25,000 thalers and 30u of black goo, then 75u and 150u to evolve.
The chemical reserves list shows the saved balance and projected spending. Removal gives no refund.
Banked goo survives loss of mutations. Upkeep consumes 5, 15 or 40u of serum per hour per mutation.
Fourteen fully evolved xenonid mutations exhaust a full reserve in just over 16 minutes before casting or bleeding. Benefits fade on empty. Pain and hunger increase after two minutes,
bleeding and tissue loss begin at five minutes, organ damage at ten and cardiac arrest at fifteen.
Feeding ends rejection but leaves injuries for medics.

At stage III, musculature matches the 15% sprint bonus of S.P.E.E.D legs and improves hauling. Circulatory
redundancy reduces pain gain by 24% (the pain editor gives 25%) and can reverse cardiac arrest. Dermis provides
15% physical resistance and a renewable shell. Spectral perception helps with scouting.

Every 30 seconds, regenerative mycelium reduces wound severity by up to 1.5/3/4.5 per physical damage
type (blunt, slash and piercing), shared across body parts. It also heals 0/1.5/3 damage of each type.
Stage III restores up to 1.5 health to one damaged organ. Critical hosts skip all three effects but
still pay upkeep. Healing resumes on the next regular tick after recovery.

Each successful activation briefly shows its mutation icon above the caster. Adrenal glands grant a
six-second sprint boost (10/20/30%, 45s cooldown). Rising amber chevrons follow the host until the
boost ends or is suppressed. Coagulant glands slow the
worst bleeds first (0.5/1/1.5u per second, 60s cooldown). Pulse sense reports the nearest heartbeat
and marks living creatures through walls once per second for 6/9/12 seconds. Only the user sees the marks.
Pink rings show heartbeats and amber crosses flag critical patients. Range is 6/10/14 meters with a 30s
cooldown. These actions use the same upkeep as passive mutations. They switch off when suppressed or
empty and keep their hotbar slots. The HUD cylinder sits below horizontal actions or beside vertical
actions and shows the internal reserve, hourly consumption and estimated time before depletion.

Close examination describes mutation severity in Remarks. Sum installed stages to determine the description.
A total of 1–3 is slight, 4–8 moderate, 9–17 heavy and 18 or more extreme. The health analyzer and autodoc
list each mutation and its stage under Organs, including suppressed mutations.

## Visible Chimera traits

`WGBioAugmentSystem.RefreshAppearance` counts installed stages from prototypes flagged `chimera`.
At 1, 3 and 6 stages the client adds veins, arm plates and pulsing back limbs respectively. Only the tier
is replicated to observers. Suppression and serum loss leave the anatomy in place. Predatory Metamorphosis replaces
these layers until it ends. Examine the host at close range for a description.

`WGChimeraAppearanceSystem` tints existing CC BY-SA 3.0 markings by gravastardragon
([head](../../../Resources/Textures/_HL/Mobs/Customization/Synth/Orchids/head.rsi/meta.json),
[chest](../../../Resources/Textures/_HL/Mobs/Customization/Synth/Orchids/chest.rsi/meta.json))
and from Meridian Rift ([arms](../../../Resources/Textures/_WG/MeridianMarkings/body_arms.rsi/meta.json),
[back](../../../Resources/Textures/_WG/MeridianMarkings/wings.rsi/meta.json)).

## Predatory Metamorphosis

Each activation costs 10u and needs serum left over. For 12 seconds the host keeps its melee weapon and can
pounce up to five tiles every four seconds. The stronger of adrenaline and the hunt's 25/35/45% sprint bonus applies.
Guns cannot fire during the molt. Losing consciousness, suppression, cryosleep, removal or serum depletion ends
it early. The 90 second cooldown stays on the action. `RefreshMolt` grants and removes the temporary Pounce action.

Arm Blade works during the hunt. Growing the blade costs 1u and keeping it out costs 1u every 15 seconds,
billed once per second in addition to DNA upkeep. The HUD includes the extra 240u/h even in the off hand.
Toggle the action again or press Drop with the blade selected to retract it.

## Targeted powers

These actions also spend serum per cast. Select a hotbar action and click a visible point or a
creature within range. A rejected target or insufficient serum leaves the reserve and cooldown intact.
Stage values below run from I to III.

| Power | Effect | Serum | Cooldown |
| --- | --- | --- | --- |
| Spine glands | Fire two barbs for 20/22.5/25 piercing each over 5/7/9 tiles. Remains selected between shots. | 0.5/1/1.5u | 0.4s |
| Abducting tendril | Pull a mobile creature from up to 4/6/8 tiles away and knock it down for 1/1.5/2s. | 2u | 20s |
| Symbiotic transfusion | Treat another living creature within 3 tiles. Mend wounds, heal up to 12/18/24 each of blunt, slash and piercing damage and restore up to 15/30/45u of lost blood. | 3u | 12s |
| Corrosive secretion | Place acid within 6 tiles. Everyone in its 1.5-tile radius moves at half speed and takes 8/12/16 caustic damage per second for 4s. | 2u | 18s |
| Amber shroud | Cast within 7 tiles. A 3-tile radius protects all occupants from shots for 6/9/12s. | 4u | 40s |
| Blood boil | Cast within 6 tiles. Other blood-bearing creatures in a 2-tile radius take 6/8/10 heat per second for 6s. | 4u | 25s |
| Tendon rupture | Mark an open floor tile within 6 tiles on the same grid. After 1.5s, everyone within 1.5 tiles except the caster takes 20/30/40 piercing damage. Walls block the strike. | 4u | 25s |
| Blinding Bile | Fire a glob up to 6 tiles. Eye protection reduces its 1/1.5/2s of temporary blindness. | 3u | 20s |
| Disorienting Shriek | Give exposed listeners within 4 tiles tunnel vision and a stutter for 2/3/4s. Earmuffs block it. | 5u | 35s |

If both barbs connect every volley, Spine glands deal 100/112.5/125 raw damage per second before
armor. The first and last stages match the Mk58 and AKM with their default ammunition, excluding
reloads. The tendril uses an RMC tether to keep the hook on the victim as they move.

The shroud prevents gunfire and spine volleys from inside. It intercepts incoming projectiles and beams at
creatures, leaving melee and area effects available. Acid checks everyone in the pool four times a second, including
the caster. The slow wears off 0.35 seconds after the last contact and does not stack. Blood boil follows those caught in the initial splash. Another cast of equal or greater strength
refreshes it. Both effects can hurt allies. WGBioAugmentSystem.Casts handles targeting and costs.
WGBioSwarmSystem handles shot prevention and impacts on the server and client.

WGBioOrder quotes stage purchases. WGAugmentSystem.TrySettleBio validates orders against the saved profile
and balances. WGBioAugmentSystem handles absorption, bleeding, upkeep and Wolfmed effects. The augment column holds separate
Bio:DNA and Goo entries for stages and banked black goo. Legacy saves keep their stages and discard old
fuel and timers on deployment. Cryo pauses the same body's live reserve. The active character's HUD and creator read owner-only status. No markings are added.

## Admin commands

These console commands require the Admin flag. Press Tab after the command to select a deployed character.
Only connected players controlling their original living bodies appear. Tab completes the character
name, account and current body together. Keep the entire selection in quotes. A stale selection fails
if the character leaves or changes bodies. Tab also completes mutation IDs and stages. For example,
`wg_bioaugments_add "Alex Morgan (alex #123)" WGAmberShroud 2` grants stage II of Amber Shroud.

A first admin grant starts with 150u. Changes to an existing
loadout preserve its reserve. Grants skip purchase costs and still require an organic body without cyberware.

| Command | Effect |
| --- | --- |
| `wg_bioaugments_add <character> <mutation> <stage> [--persist]` | Install or set stage 1, 2 or 3. |
| `wg_bioaugments_all <character> <stage> [--persist]` | Set every mutation to the same stage. |
| `wg_bioaugments_remove <character> <mutation> [--persist]` | Remove one mutation. |
| `wg_bioaugments_clear <character> [--persist]` | Remove all mutations and the internal reserve. |
| `wg_bioaugments_serum <character> <units>` | Set live serum to 0–150 whole units. |
| `wg_bioaugments_bank <character> <units>` | Set the saved black goo bank to 0–1000 whole units. Always persistent. |
| `wg_bioaugments_status <character>` | Inspect live stages, fuel, upkeep, rejection, bank and temporary overrides. |

Body edits are temporary by default. While an override is active, cryo and round-end saves retain the DNA
from before the event. Append `--persist` to a mutation command to apply that edit to both the body and its
saved state. Other temporary edits stay temporary. Temporarily clearing a saved loadout still blocks cyberware. Saving and banking require a connected player in their
original character body. The usual death and respawn rules still apply. All changes go to the admin log.

## Artwork

The suppressant has left and right hand states and the creator uses fourteen mutation icons.
Run `python Tools/_WG/BioAugments/build_sprites.py` with Pillow to rebuild the six RSI packs from layered
pixel grids. The effects pack includes the barbs, hook, rush and blood splatter. Acid uses a separate 96×96 animation. Blood boil attaches
one splatter to each affected character until the last pulse, including after a refresh. Amber shroud uses a
separate 192×192 animation for its six-tile diameter.
Run `python Tools/_WG/BioAugments/build_sounds.py` with NumPy, SciPy and SoundFile to synthesize the six
mono Vorbis cues. Art and sound direction by Happyowl93. The original art and sounds in this module are CC-BY-SA-3.0.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/BioAugments/ServerPreferencesManager.Goo.cs`](ServerPreferencesManager.Goo.cs)
- [`Content.Server/_WG/BioAugments/WGAugmentSystem.BioAugments.cs`](WGAugmentSystem.BioAugments.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.Abilities.cs`](WGBioAugmentSystem.Abilities.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.Admin.cs`](WGBioAugmentSystem.Admin.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.Blood.cs`](WGBioAugmentSystem.Blood.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.Casts.cs`](WGBioAugmentSystem.Casts.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.cs`](WGBioAugmentSystem.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.Effects.cs`](WGBioAugmentSystem.Effects.cs)
- [`Content.Server/_WG/BioAugments/WGBioAugmentSystem.Withdrawals.cs`](WGBioAugmentSystem.Withdrawals.cs)
- [`Content.Server/_WG/BioAugments/WGBioCommands.cs`](WGBioCommands.cs)

### Shared

- [`Content.Shared/_WG/BioAugments/HumanoidCharacterProfile.BioAugments.cs`](../../../Content.Shared/_WG/BioAugments/HumanoidCharacterProfile.BioAugments.cs)
- [`Content.Shared/_WG/BioAugments/WGBankedChemical.cs`](../../../Content.Shared/_WG/BioAugments/WGBankedChemical.cs)
- [`Content.Shared/_WG/BioAugments/WGBioAugment.cs`](../../../Content.Shared/_WG/BioAugments/WGBioAugment.cs)
- [`Content.Shared/_WG/BioAugments/WGBioMovementSystem.cs`](../../../Content.Shared/_WG/BioAugments/WGBioMovementSystem.cs)
- [`Content.Shared/_WG/BioAugments/WGBioOrder.cs`](../../../Content.Shared/_WG/BioAugments/WGBioOrder.cs)
- [`Content.Shared/_WG/BioAugments/WGBioSwarmSystem.cs`](../../../Content.Shared/_WG/BioAugments/WGBioSwarmSystem.cs)
- [`Content.Shared/_WG/BioAugments/WGChimeraAppearanceComponent.cs`](../../../Content.Shared/_WG/BioAugments/WGChimeraAppearanceComponent.cs)
- [`Content.Shared/_WG/BioAugments/WGChimeraMoltSystem.cs`](../../../Content.Shared/_WG/BioAugments/WGChimeraMoltSystem.cs)

### Client

- [`Content.Client/_WG/BioAugments/WGAugmentEditor.BioAugments.cs`](../../../Content.Client/_WG/BioAugments/WGAugmentEditor.BioAugments.cs)
- [`Content.Client/_WG/BioAugments/WGBioOverlay.cs`](../../../Content.Client/_WG/BioAugments/WGBioOverlay.cs)
- [`Content.Client/_WG/BioAugments/WGBioScanList.cs`](../../../Content.Client/_WG/BioAugments/WGBioScanList.cs)
- [`Content.Client/_WG/BioAugments/WGChemicalWithdrawal.cs`](../../../Content.Client/_WG/BioAugments/WGChemicalWithdrawal.cs)
- [`Content.Client/_WG/BioAugments/WGChimeraAppearanceSystem.cs`](../../../Content.Client/_WG/BioAugments/WGChimeraAppearanceSystem.cs)
- [`Content.Client/_WG/BioAugments/WGChimeraMoltVisualsSystem.cs`](../../../Content.Client/_WG/BioAugments/WGChimeraMoltVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/BioAugments/BioAdminCommandTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BioAugments/BioAdminCommandTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BioAugments/BioAugmentEditorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BioAugments/BioAugmentEditorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BioAugments/BioAugmentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BioAugments/BioAugmentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BioAugments/ChemicalWithdrawalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BioAugments/ChemicalWithdrawalTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/BioAugments/abilities.yml`](../../../Resources/Prototypes/_WG/BioAugments/abilities.yml)
- [`Resources/Prototypes/_WG/BioAugments/bioaugments.yml`](../../../Resources/Prototypes/_WG/BioAugments/bioaugments.yml)
- [`Resources/Prototypes/_WG/BioAugments/guidebook.yml`](../../../Resources/Prototypes/_WG/BioAugments/guidebook.yml)

### Localization

- [`Resources/Locale/en-US/_WG/BioAugments/bioaugments.ftl`](../../../Resources/Locale/en-US/_WG/BioAugments/bioaugments.ftl)
- [`Resources/Locale/en-US/_WG/BioAugments/commands.ftl`](../../../Resources/Locale/en-US/_WG/BioAugments/commands.ftl)

### Textures

- [`Resources/Textures/_WG/BioAugments/acid.rsi/`](../../../Resources/Textures/_WG/BioAugments/acid.rsi/)
- [`Resources/Textures/_WG/BioAugments/effects.rsi/`](../../../Resources/Textures/_WG/BioAugments/effects.rsi/)
- [`Resources/Textures/_WG/BioAugments/gauge.rsi/`](../../../Resources/Textures/_WG/BioAugments/gauge.rsi/)
- [`Resources/Textures/_WG/BioAugments/implants.rsi/`](../../../Resources/Textures/_WG/BioAugments/implants.rsi/)
- [`Resources/Textures/_WG/BioAugments/shroud.rsi/`](../../../Resources/Textures/_WG/BioAugments/shroud.rsi/)
- [`Resources/Textures/_WG/BioAugments/suppressant.rsi/`](../../../Resources/Textures/_WG/BioAugments/suppressant.rsi/)

### Audio

- [`Resources/Audio/_WG/BioAugments/acid.ogg`](../../../Resources/Audio/_WG/BioAugments/acid.ogg)
- [`Resources/Audio/_WG/BioAugments/attributions.yml`](../../../Resources/Audio/_WG/BioAugments/attributions.yml)
- [`Resources/Audio/_WG/BioAugments/boil.ogg`](../../../Resources/Audio/_WG/BioAugments/boil.ogg)
- [`Resources/Audio/_WG/BioAugments/shroud.ogg`](../../../Resources/Audio/_WG/BioAugments/shroud.ogg)
- [`Resources/Audio/_WG/BioAugments/spines.ogg`](../../../Resources/Audio/_WG/BioAugments/spines.ogg)
- [`Resources/Audio/_WG/BioAugments/tendril.ogg`](../../../Resources/Audio/_WG/BioAugments/tendril.ogg)
- [`Resources/Audio/_WG/BioAugments/transfusion.ogg`](../../../Resources/Audio/_WG/BioAugments/transfusion.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/BioAugments/BlackGoo.md`](../../../Resources/ServerInfo/_WG/BioAugments/BlackGoo.md)

### Tools

- [`Tools/_WG/BioAugments/build_sounds.py`](../../../Tools/_WG/BioAugments/build_sounds.py)
- [`Tools/_WG/BioAugments/build_sprites.py`](../../../Tools/_WG/BioAugments/build_sprites.py)

## Non-modular edits

- [`Content.Client/_NF/Bank/BUI/BankATMMenuBoundUserInterface.cs`](../../../Content.Client/_NF/Bank/BUI/BankATMMenuBoundUserInterface.cs): withdraw stored chemicals
- [`Content.Client/_NF/Bank/BUI/BankATMWithdrawOnlyMenuBoundUserInterface.cs`](../../../Content.Client/_NF/Bank/BUI/BankATMWithdrawOnlyMenuBoundUserInterface.cs): withdraw stored chemicals
- [`Content.Client/_NF/Bank/UI/BankATMMenu.xaml`](../../../Content.Client/_NF/Bank/UI/BankATMMenu.xaml): withdraw stored chemicals
- [`Content.Client/_NF/Bank/UI/WithdrawBankATMMenu.xaml`](../../../Content.Client/_NF/Bank/UI/WithdrawBankATMMenu.xaml): withdraw stored chemicals
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs): charge the reserve for actual bleeding
- [`Content.Server/Chemistry/EntitySystems/HypospraySystem.cs`](../../Chemistry/EntitySystems/HypospraySystem.cs): notify the injector only after the actual dose reaches the final target
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - load the character's bank separately from their tissue
  - read the reserved mutation entry
  - keep the reserve in the same transaction as cyberware
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): include mutation stages in the scan
- [`Content.Server/Preferences/Managers/IServerPreferencesManager.cs`](../../Preferences/Managers/IServerPreferencesManager.cs): settle chemical deposits and withdrawals after the character slot is saved
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs)
  - serialize a concurrent save behind the pending chemical transfer
  - load the committed balance on reconnect
  - wait for transfers and discard reads overtaken by a newer profile
  - preserve a balance committed during the read
- [`Content.Shared/_Goobstation/Autosurgeon/AutoSurgeonSystem.cs`](../../../Content.Shared/_Goobstation/Autosurgeon/AutoSurgeonSystem.cs): mutations may have changed during the procedure
- [`Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs`](../../../Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs): mutation stages for the organs tab
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): retain the balance and pending bioaugment choices
- [`Resources/migration.yml`](../../../Resources/migration.yml): rename the bioaugment fuel containers to stem cell serum
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/med_assembler.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/med_assembler.yml): fill a blank medipen with 50u of stem cell serum
- [`Resources/Prototypes/Guidebook/medical.yml`](../../../Resources/Prototypes/Guidebook/medical.yml): collecting, banking and using black goo

<!-- WOLFGATE-GENERATED END -->
