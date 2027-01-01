
# Autodoc

A one-tile surgical pod running S.A.M., the Surgical Automation Module. It performs the same surgeries a doctor performs, with the same steps, tools and consequences, and it will keep going whether or not you gave it anaesthetic.

  <Box>
    <GuideEntityEmbed Entity="WGMachineAutodoc"/>
  </Box>

## What It Can and Cannot Do

S.A.M. only performs surgery and pushes reagents out of its own reservoir. It never bandages a wound, never applies a topical and never heals damage that a surgery would not have healed. If a procedure would have left you open on the table, it leaves you open in the pod.

It is slower than a surgeon: a fresh pod takes about a quarter longer per step, and a fully upgraded one is slightly faster than a human. Every step carries a small chance of a slip, which opens a shallow bleeding cut on the part it is working on and nothing worse. A damaged pod slips far more often.

## Getting In

Climb in from the verb menu, or drag a patient onto it. A crewman who is down but conscious can still crawl in by themselves; somebody who is unconscious has to be put in. The lid locks while a procedure is running and unlocks when the queue finishes, when the procedure is aborted, or when somebody pries it open with a crowbar.

## Running It

  <Box>
    <GuideEntityEmbed Entity="WGAutodocProgramDiskTransplant"/>
    <GuideEntityEmbed Entity="WGAutodocProgramDiskLimb"/>
    <GuideEntityEmbed Entity="WGAutodocProgramDiskNeuro"/>
    <GuideEntityEmbed Entity="WGAutodocProgramDiskCavity"/>
  </Box>

The window shows the patient's body doll and wound findings on the left, exactly as a health analyzer would. Clicking a limb filters the procedure list on the right to that limb. Add procedures to the queue, reorder them, and press Start.

The base library covers tending, bleeding and arterial repair, internal bleeding, fractures, closing an incision, closing an evisceration, welding and rewiring a chassis and repairing its breaches and servos, and amputating a limb that is past saving. Four program disks unlock the rest: **transplant** for organ removal and insertion, **limb** for attaching limbs, **neuro** for brain, eye and head surgery, and **cavity** for cavity implants. Without the disk S.A.M. says so and refuses.

An occupant with nobody at the console gets a cut-down window: one procedure, an anaesthesia toggle, and no queue.

## Triage, and Letting It Decide

**PLAN** fills the queue with what S.A.M. would do, in the order it would do it: a shock first if the heart has stopped and the cardiac module is fitted, then arterial and internal bleeding, then the rest of the bleeding, an open abdomen, organ repair, bones, deep wounds, shallow ones, chassis repair, and finally closing anything somebody else left open. It skips whatever needs a limb or an organ handing to it, unless the right one is already in the tray, and whatever its disks do not unlock. You still press Start. In self-service the two collapse into one **FIX ME** button.

  <Box>
    <GuideEntityEmbed Entity="WGAutodocAutofixModule"/>
  </Box>

The **autofix module** adds an **AUTO** toggle. With it on, the pod plans and starts by itself whenever somebody is lying in it, re-plans when the queue runs out in case something started bleeding on the table, and says so when there is nothing left it can do. It never queues anything you could not have queued yourself; it only saves the scheduling. An emagged pod in AUTO plans amputations.

## The Alarm

The pod beeps over a patient who is losing ground: every four seconds while they are unconscious or their brain is running out of oxygen, every two once the heart has stopped, with a line the first time. When the brain is gone it sounds one long flat tone and then nothing, because there is nothing left to call anybody for.

## The Tray and the Reservoir

When a step needs a limb, an organ or an implant, the pod stops, opens its parts tray (the slot on its side) and asks for exactly that item. Put the wrong thing in and it hands it straight back. The queue shows every requirement and whether it is loaded.

Three beaker slots feed the reservoir. S.A.M. will only draw from a short list of reagents: the Wolfmed painkillers, spaceacillin, phytoncin, ethanol, saline, blood and the dexalin family. Anything else in a beaker is ignored and it will tell you so. A procedure that opens the body takes 15 units of anaesthetic before the first incision and 10 units of antibiotic after it closes, unless the procedure says otherwise. With no anaesthetic loaded it operates anyway, and the patient feels all of it.

## When It Goes Wrong

Losing power mid-step stops the pod where it stands, with the patient still open; restoring power resumes from the same step. If the patient dies the pod holds and calls for an operator on the medical channel. With a defibrillator module in its slot the pod shocks an occupant whose heart has stopped, on the same rule a medic's paddles follow: before the first procedure of a queue and again once the queue is done.

A pod that has been emagged locks its lid and starts amputating. Cut the power or pry it open.
