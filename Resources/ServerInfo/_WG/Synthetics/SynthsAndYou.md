
# Synths and You

A synthetic walks in with a dent in its arm and a battery light blinking. You have never repaired one.

You do not need surgery for most of it. You need a few tools, a free pair of hands and the patience to read what the analyzer says.
  <Box>
    <GuideEntityEmbed Entity="HandheldHealthAnalyzer"/>
    <GuideEntityEmbed Entity="Welder"/>
    <GuideEntityEmbed Entity="Wrench"/>
    <GuideEntityEmbed Entity="CableApcStack"/>
    <GuideEntityEmbed Entity="Multitool"/>
  </Box>

## What a Synthetic Is

A synthetic is anyone with the **Synthetic** biotype, which a player picks in the character creator for any species, plus every IPC and Synth. It looks like whatever species it is. Underneath it is a chassis: hydraulic fluid instead of blood, a power cell, a coolant pump, and a positronic core or CCU where the brain would be. It also has a radio on Trinary ([color=#1fb0ff]:\][/color]), the channel all machine people share.

Medicine does nothing to a chassis, whether it is a topical, a pill or an injection. The Synth species is the one exception: it digests what it swallows, and swallowed **nanites** repair it. More than about 10 units is an overdose. A synth never bleeds out, never suffocates and never gets infected. It leaks, overheats, shorts and runs flat instead.

Painkillers do nothing either. A synth's "pain" is sensor load: damage readings piling up in its diagnostics, which a reboot clears (see the end of this page). It is not a reason to reach for a pen.

Every synthetic speaks the **Encoded Audio Language** as well as the languages of its species, and so do Protogens, cyborgs and AIs. Pick it in the language menu or start a message with ^rob. To anyone else it is a string of scrambled letters, unless they have an encoded audio translator implant.

A player who picks the Synthetic biotype gets more than the chassis. They can give readings, keep a service record, fit limb kits, plug into a ship's helm and move into an AI core: see [Machine Systems](WGMachineSystems). They can also give their face a visor. Open the **Visor** tab in the character creator and tick **Make My Own Visor**. It covers the eyes and mouth, goes over the snout and stays under the hair and ears. **Hold a Mood** changes what it shows.

## Reading One

Use a **diagnostic HUD** to see the chassis bar and a **health analyzer** to read the faults. See [Health Bars and Crew Monitoring](WGWolfmedHealthBars) for the full key.

**Rebooting** shows a blue bolt with pulsing lights. A sensor overload usually clears on its own after at least ten seconds. A damaged frame takes longer, especially after repeated overloads. Listen for a beep as it comes back online.

**Offline** shows a red power symbol. There is no countdown. Scan for faults before trying a manual reboot. A third overload on a damaged frame can force a shutdown until you repair it.

**Dying** shows a purple flatline. Check the pump, fluid level and core temperature immediately. A badly damaged chassis can shut down after the impact as hydraulic fluid leaks away. Stop the leak, refill the chassis and repair the damaged parts. A grey skull means the core has failed.

The synth sees its own readout: a list of faults on its screen. You can see the same list. Put a **multitool** on the body (two seconds, hold still) and you link into its **chassis panel**, the window it opens for itself, showing every part, every component and every control. It knows you are there.
  <Box>
    <GuideEntityEmbed Entity="HandheldHealthAnalyzer"/>
    <GuideEntityEmbed Entity="Multitool"/>
  </Box>

## Repairs by Hand

None of this needs an incision. Scan, match the finding to the tool, and work.

**Dent:** a welder or a wrench. The wrench needs no fuel.

**Breach:** the leak. Hydraulic fluid is running out of a hole in the casing. If a round or a fragment is lodged in it, pull that out first with a **hemostat**; nothing closes the hole while it is there. Then seal it with a welder.

**Cold and acid damage:** a welder, like a dent.

**Short circuit, electrical damage:** a cable coil.

**Servo damage:** a cut actuator, and a slow or lame limb. Welding does nothing for it. Lay the synth down and run **Replace Damaged Servo** with a cable coil in hand. Nothing is opened, so a synth can do it to itself.

**Overheating:** nothing reaches it but time. A cold room helps, anything cold helps more, and an extinguisher helps most.

**Optics:** bright flashes and welding without eye protection blur the view. A **sheet of glass** used on the chassis replaces the lenses. The Heal Eyes surgery does it too.

**Fluid:** a **hydraulic fluid pack** used on the chassis refills it. So does an IV, and so does the autodoc. Never oil; a chassis refuses it. A standard chassis also regenerates fluid slowly by itself. Below half its fluid a synth is down; below about a third its pump has nothing to move and it shuts down (**hydraulic pressure lost**) until refilled.

A **nanite applicator** does the welder's job on a chassis and runs on its own fuel. The **autodoc** handles all of it, surgery included.
  <Box>
    <GuideEntityEmbed Entity="Welder"/>
    <GuideEntityEmbed Entity="Wrench"/>
    <GuideEntityEmbed Entity="CableApcStack"/>
    <GuideEntityEmbed Entity="Hemostat"/>
    <GuideEntityEmbed Entity="SheetGlass"/>
    <GuideEntityEmbed Entity="FireExtinguisher"/>
    <GuideEntityEmbed Entity="WGWolfmedHydraulicFluidPack"/>
    <GuideEntityEmbed Entity="NaniteApplicator"/>
  </Box>

## The Chassis Bay

The torso plating opens. Alt-click the synth and choose **Open chassis bay**: three seconds, hold still. A synth can open its own from its chassis panel, which takes it six.

While it is open, alt-click the synth again and every component shows up as a **Pull** verb. Use one with an empty hand: two seconds, and the part comes out into your hand. The core, the pump, the optics, the cooling loop, the power cell and the rest all come out this way. To put one back, click it on the body: two seconds, and it seats in its own slot. Working on your own chassis takes twice as long.

Know what you are pulling. Pull the **pump** and the chassis shuts down. Pull the **core** and the mind ends with it; put it back and it returns.

While the bay is open the synth is slower, and every hit on its torso reaches the components inside instead of stopping at the plating. Close it when you are done: alt-click, **Close chassis bay**.
  <Box>
    <GuideEntityEmbed Entity="PowerCellMedium"/>
  </Box>

## Limbs

Chassis limbs come off more readily than flesh does, and they keep: a limb that is off is just a part until somebody puts it back.

Examine a loose limb to see how damaged it is. A **welder**, a **wrench** or a **nanite applicator** repairs it in your other hand, on a table or on the floor, just as it would on the synth.

To reattach one, click it on the body. Four seconds, or eight on yourself. It clicks in **loose**: the limb works, but slowly and clumsily, and the analyzer reads **loose coupling**. Use a **cable coil** on it, aimed at that limb, to recouple it: it takes about fourteen passes of cable, and each pass says how many are left. Then it is as good as new.

A hand comes off with its arm and goes back on the arm separately, so put the arm on first. A missing foot or leg slows the synth just as a disabled one would.
  <Box>
    <GuideEntityEmbed Entity="CableApcStack"/>
  </Box>

## Power

An empty or missing cell is **low power**, not death. The synth stays up and conscious, but it crawls, and only one arm is powered. Its HUD says LOW POWER. The synth chooses which arm stays live from its own right-click menu (a few seconds to settle after each switch).

Seat a charged cell through the bay and it is back to normal.

A missing **pump** shuts the chassis down and puts the core at risk. Restore circulation as soon as possible.
  <Box>
    <GuideEntityEmbed Entity="PowerCellMedium"/>
  </Box>

## Radiation

Radiation does not build up on a chassis. A **radiation collector** in the torso soaks it up instead, and the synth notices nothing until it is full (about 300 rads). Its HUD then says RAD COLLECTOR FULL: more radiation strains the collector and leaks slowly into the positronic core.

To empty it, pull it through the bay; out of the body it vents in about a minute. Examine it to see its charge and integrity. A **welder** on a pulled collector restores its integrity. Run it at full for too long (around a thousand rads more) and it **burns out** and is gone; print a new one at the exosuit fabricator and seat it.

With no working collector every rad goes into the core, and a core corrupted to nothing is death.
  <Box>
    <GuideEntityEmbed Entity="WGOrganRadCollector"/>
    <GuideEntityEmbed Entity="Welder"/>
  </Box>

## Death and Revival

A destroyed core is death, but not the end. A core that is only damaged (by hits, heat or radiation) is fixed the same way, before it gets there. Lay the synth down and run **Repair Positronic Core** on the torso; a Synth's core, the **CCU**, sits in the head, and its surgery is **Repair Synth Core** on the head. Unbolt the housing with a wrench, re-flash the core with a multitool, weld the housing shut. A destroyed core then needs a **Reboot** (alt-click the body).

The Reboot checks what the chassis needs to run and names whatever is still missing: a head, a core, a pump, a charged cell. Fix what it names and press it again.

A repaired core is the same person. A replacement core is a new one. A chassis has no heartbeat to restart, so a defibrillator is not how you bring a dead one back.
  <Box>
    <GuideEntityEmbed Entity="Wrench"/>
    <GuideEntityEmbed Entity="Multitool"/>
    <GuideEntityEmbed Entity="Welder"/>
  </Box>

## What the Synth Does for Itself

So you know what you are looking at. Every synthetic has a **chassis panel** action, and it works even while the synth is downed.

**Isolate a limb.** The synth cuts the servos and sensors to an arm, hand, leg or foot. The limb goes dead and stops hurting; the panel says ISOLATED. The synth can restore the limb from the panel. Isolation silences its sensors, but any actual damage to the limb still counts toward structural failure.

**Detach a limb.** The limb comes off whole, with no stump, and can be put back the same way you would any other.

**Disconnect a component.** Once the bay is open, the synth can pull its own parts from the panel.

**Reboot.** The chassis goes down for four seconds and spends a tenth of its charge. A successful reboot clears sensor load and lockups. If the panel refuses a reboot because of structural damage, repair the frame first. Damage during the restart can also interrupt it. A reboot also kills any **neuroware** running on the core, the synthetic's drugs; the Narcotics and Neuroware page covers them.

**Overclock.** The servos run 25% faster and burn about three times their normal draw on top. They heat up as they go, and as they heat they throw sparks, then short out limbs, then cook the torso. It cuts out on its own at 15% charge or when the torso overheats, and it will not start on low power. Expect a synth that has overclocked for a while to need a welder, a cable coil and a cold room.

**Mute software.** Leaves running neuroware out of your readout, along with its advice to reboot, so a drink or a smoke does not fill the screen with fault lines. Damage always shows, and so do an overdose and the slow-down after a hard program.

**Open its own bay.** See above.

The synth's HUD beeps quietly when its chassis is close to going down.
