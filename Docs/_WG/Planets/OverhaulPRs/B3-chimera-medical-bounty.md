# B3: Chimera duplicates medical-bounty patients

**Module:** Chimera (and a marked edit in `_NF/Medical` only if no hook works). **Depends on:** none. Ships alone.
Read `README.md` in this folder first.

## Report #1921 (Minor): "Infinite Chimera Organ harvest with Medical Bounty NPC's"

Infecting a medical-bounty patient (the VIP NPC in a bounty pod) with Chimera turns them into a full Chimera body that
can be harvested for organs, while the original patient pops back out alive. It repeats forever.

## Where to look

- Chimera conversion: `Content.Server/_WG/Chimera`. `DropOriginalBodyOnDeathSystem` (with its component) looks like
  where the original body comes back. Also read the turn logic (`ChimeraTurnReady`, `ChimeraTurnCooldownComponent`).
- Medical bounties: `Content.Server/_NF/Medical/MedicalBountySystem.cs` and `MedicalBountyRedemptionComponent.cs`.
  Find the component that marks a bounty patient.

## Investigate first

Reproduce it in a test and state the cause in the PR: whether the patient is duplicated by the Chimera's
drop-original-body step, by the bounty pod respawning its patient, or by both together.

## Fix

A medical-bounty patient can't be turned into a Chimera: infection or conversion is refused for an entity with the
bounty patient marker. Do it from the Chimera side (a `_WG` check on the marker component) so `_NF` code stays
untouched. If the duplication also happens with other entities that drop their original body, fix that cause too, or
list it in the PR.

## Tests

Integration test: infecting a medical-bounty patient doesn't produce a Chimera and doesn't duplicate the patient.
