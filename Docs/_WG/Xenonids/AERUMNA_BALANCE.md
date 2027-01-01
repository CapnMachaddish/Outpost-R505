# Aerumna xenonid balance checklist

Crews can land from the start. Xenos can leave the hive, evolve, board ships and fight anywhere. Protection applies to natural cores alone.

## Implemented

- [x] Protect natural cores for the first hour of the round. A late core shares the deadline. The server setting `wg.xeno_hive_maturation_seconds` controls the window. Show a violet tint and an examine countdown.
- [x] Delay spires, map signals and Aerumna hive hunts. Retry a blocked spire site without removing its hive. Keep player-built cores vulnerable.
- [x] Replace one wild brood loss every 90 seconds up to the usual capacity. Further losses leave the timer running. Restore the eight-minute rule at expiry.
- [x] Limit hearts and blood from early deaths on Aerumna to 10% of the usual goo. Determine yield at death, even for later dissection at CC. Recalculate on a new death after revival. Keep research, sale and butchering values.
- [x] Apply effective caste armor to laser Heat. Give zero-armor castes 20% protection before penetration. Ordinary resin takes normal Heat and retains its 1.5 multiplier when burning. Reflective resin keeps its own modifiers.
- [x] Top up the default hive to two burrowed larvae once per round for the first player Queen on Aerumna during maturation. Keep late-join rates and use round time for the 15-minute threshold.
- [x] Test simultaneous cores, late spawns, successive casualties, the transition by changing the setting, Queen succession, larva use, transported specimens, revival, caste armor and resin.
- [x] Build and run the Xenonids integration fixtures and relevant BioAugments tests. Check server and client logs, Release YAML lint and module documentation.

## Balance assumptions

The default player hive used to start empty. The two potential natural cores each start with two bodies. Those ghost roles are separate from burrowed larvae. The top-up gives a small reserve even with no late joins. A larva still needs a spawn site. Two unused larvae can supply 500 evolution points after minute 15.

A depleted core can replace bodies about 5.3 times as often during maturation. At 10% yield, camping those replacements gives about 53% of the former steady rate for the same caste. This estimate excludes the initial brood, interrupted timers and core drops.

[Later RMC armor changes](https://github.com/RMC-14/RMC-14/pull/10672) cover the Burn group, which here includes Shock, Cold and Caustic. Wolfgate limits the new caste resistance to Heat from energy beams and bolts.

## Remaining playtests

- [ ] Compare a coordinated early raid and a quiet round with no late joins. Time the first playable replacement after a wipe. Check ghost queues, spawn sites, tier availability and Queen sacrifices with zero and two starting larvae.
- [ ] At 59:59 and 1:00:00 check explosions, weed killer, markers, hunts and normal core destruction. Block the spire tile, then clear it. Restart the round on the same server and check both the Queen grant and the 15-minute late-join threshold.
- [ ] Measure the deployed grinder and mixing recipes. Four 40u samples and seven 30u jars would yield 370u. At `250e8458fb`, ordinary blood yields 15u, hive plasma 40u and jelly adds 10u per jar. A level 5 wild core drops three plasma samples and seven jars for 190u before dissections. Record the item types, hive level and beaker volumes before and after mixing.
