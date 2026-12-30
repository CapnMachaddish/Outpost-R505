# Being the Ship: a usage guide

A machine person can run a cable from its neck into a ship's helm and work the ship: its doors, bolts, air, lights, holopads and loudspeakers,
through its cameras. The body stays in the chair and can do nothing meanwhile. This page is for players and staff. How it is built is in the
[module README](../../../Content.Server/_WG/HelmLink/README.md).

## What you need

- **The right body.** A Synth, an IPC or a Protogen with either biotype, or a character of any other species with the Synthetic biotype.
- **A ship with a registered owner.** Stations and wrecks take nobody, and neither does a ship with an AI core.
- **A helm that has power**, and a chair right beside it (diagonal is fine).
- **The owner's leave**, unless the ship is yours. It lasts until the end of the round.
- **Your card on the list**, if the ship is locked.
- **A free ship.** Only one person can be plugged into it at a time.

## Plugging in

1. Buckle into the chair beside the helm.
2. Right-click the helm and pick **Plug into the Ship**.

   ![The helm's right-click menu, with Plug into the Ship](plug-in-menu.png)

3. If you don't have leave yet, every owner of the ship who is in the round gets an alert, and a line in chat that says what they would allow. One of them clicks the alert within a minute.

   ![The alert a ship's owner gets](owner-alert.png)

4. Pick **Plug into the Ship** again. It takes 8 seconds, and moving or being hurt stops it. Then you are the ship.

   ![The ship through its cameras, seen by the one plugged in](being-the-ship.png)

## What you can work

You see what the ship's cameras see, and about 7 tiles round the helm. Move your view with the movement keys. Everything below has to
be on the same ship and in sight of a camera or the helm.

| Thing | How | Whose access |
|---|---|---|
| Doors | Click to open or close | The ID card you wear |
| Bolts | Right-click: Drop the Bolts, Raise the Bolts | The ID card you wear. A door set to Sealed stays as it is |
| Air alarms | Click for the window | The ID card you wear |
| APCs | Click for the window | None needed. You can read it and change nothing |
| Holopads | Click for the window. In a call you hear and are heard there, wherever your body sits | None needed to call. A broadcast needs the ID card you wear |
| Lights | Right-click: Switch On, Switch Off | None needed |
| Loudspeakers | Talk aloud. It also comes from the speaker nearest to your view | None needed. Whispers stay at your body |

Your own radio works as usual. The helm, guns, turret controls and every other console and machine don't answer you, so you can't fly, shoot, buy or sell.
A door, a holopad or an air alarm whose AI wire is cut doesn't answer either.

## What it costs

| Body | Cost |
|---|---|
| Synth | Nothing more than its usual draw |
| IPC | 0.35 charge a second on top of its usual draw |
| Any other species with the Synthetic biotype, Protogens included | The same as an IPC |
| Synth, IPC or Protogen with the Organic biotype | However it ends, 10 seconds at 70% speed and 50 stamina damage. That alone never knocks it down |

## How it ends

![The body in its chair, with the cable in](body-in-chair.png)

| What happens | What you get |
|---|---|
| You use **Come Back** | You are back in your body after 3 seconds |
| Someone right-clicks you or the helm and picks **Pull the Cable**, or takes you out of the chair | 5 seconds stunned |
| The helm is damaged, unbolted or without power, or an EMP hits it or you | You are thrown out, and can't plug in again for 10 seconds |
| Your cell runs flat, the ship is locked and your card isn't on its list, the ship changes hands, or an AI core is built aboard | The ship lets go of you |
| You are knocked out, die or disconnect | You lose the ship |

You can't see your body, but you are told when someone hurts it. That alone doesn't bring you back.

## For owners

- **Giving leave:** click the alert. It lets that player plug into this ship for the rest of the round, in any body. To say no, leave it alone.
- **What you allow:** they can work what their own card opens, change the air and the lights, call on the holopads, and speak from the loudspeakers. They can't fly, shoot or sell the ship.
- **Taking it back:** pull the cable yourself. If someone else pulls it, the leave stands. Leave also ends when the ship is sold.
- **Keeping a door out of it:** set it to Sealed on the ship's access tab, or to a rule their card doesn't meet.

## Tips

- Hang more cameras. Without one you see only the rooms near the helm.
- Wear a card that opens the doors you mean to work before you sit down. You can't change it while plugged in.
- Leave someone with your body, or bolt the bridge. Anyone in reach can pull the cable.
- As an IPC, start with a full cell.

## For staff

The admin log has who plugged in and where, how it ended, who pulled the cable, and each bolt and light they worked. The player never
leaves their body, and ghosting ends the link.

## Compared with a Ship AI

| | Plugged into the helm | Ship AI |
|---|---|---|
| Flying | No | Yes, at the helm's own window |
| Guns | No | Yes, at the gunnery console's window |
| Doors | Those your own card opens | All on its own ship. It can also set emergency access |
| Bolts | Where your card opens the door, and never a Sealed one | Every door on its ship with whole wires. It can also electrify doors |
| Air | Air alarms, by your card | Air alarms, and atmospherics machines such as pumps and filters |
| Lights | Any wall light, one by one | Not wall lights. It has spotlights at its cameras, and works wall switches |
| Power | Reads APCs | Works APC breakers, SMES units and substations |
| Speech | From the loudspeaker nearest to your view, holopads, and your own radio | From its core and holopads, on eight radio channels, and in announcements |
| Consoles | None | Any on its ship that has an AI wire, with crew monitoring, records and a radar of its own |
| Buying and selling | No | Shipyards turn it away. An AI that bought its ship can sell it from the helm |
| Driving cyborgs | No | Yes, from its remote devices list |
| Sight | Ship's cameras, and 7 tiles round the helm | Ship's cameras, 7 tiles round its core, and alarms that move its view |
| What it costs | The cost above, and a helpless body to guard | 50 hours of play for the job, and a ship with an AI core. No upkeep |
| Who can stop it | Anyone in reach, by pulling the cable | Whoever destroys or unwrenches the core (2,800 health), or cuts the AI wires one machine at a time |

A Ship AI does far more. Plugging in is for a ship that has none: any crew with a machine person aboard gets someone to watch the doors and
the air. It costs one crew member's hands while it lasts, and it is easy to end.
