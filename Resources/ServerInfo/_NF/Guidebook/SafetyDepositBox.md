  # Safety Deposit Box System

The [color=#44cc00]Safety Deposit Box System[/color] allows you to securely store items across shifts in a persistent database. Your stored items will remain available even after the round ends or the server restarts.

## Safety Deposit Console
  <Box>
    <GuideEntityEmbed Entity="SafetyDepositConsole"/>
  </Box>
  The [color=#44cc00]Safety Deposit Console[/color] is your interface for managing your deposit boxes. Located at Camelot, Zvezda, and Caelestinius Central's shipyards, it allows you to:
  - **Purchase** new safety deposit boxes
  - **Deposit** boxes to store items in the database
  - **Withdraw** stored boxes to retrieve your items
  - **Reclaim** lost boxes that were never returned

## Box Sizes and Pricing
  <Box>
    <GuideEntityEmbed Entity="SafetyDepositBoxSmall"/>
    <GuideEntityEmbed Entity="SafetyDepositBoxMedium"/>
    <GuideEntityEmbed Entity="SafetyDepositBoxLarge"/>
  </Box>
  Three box sizes are available, each with different storage capacity:
  - **Small (4x3)** - Þ2,000,000
  - **Medium (6x4)** - Þ3,500,000
  - **Large (9x4)** - Þ5,000,000

The cost is deducted from your [color=#44cc00]bank account[/color] when you purchase a box.

## How to Use

### Purchasing a Box
1. Access a [color=#44cc00]Safety Deposit Console[/color]
2. Select the size you want (Small, Medium, or Large)
3. The cost will be deducted from your bank account
4. A physical box will spawn for you to use

### Storing Items
1. Place items inside your safety deposit box
2. Insert the box into the console's [color=#33bbff]box slot[/color]
3. Click the **Deposit Box** button
4. Your items are now safely stored in the database!

The physical box will be consumed when deposited, but your items are now protected across shifts.

### Retrieving Items
1. Access a [color=#44cc00]Safety Deposit Console[/color]
2. Find your box in the list (boxes show as [color=#00ff00]"Stored"[/color] when they have items)
3. Click the **Withdraw** button
4. A physical box containing your items will spawn

[color=#ff6600]Important:[/color] Once withdrawn, the box and items exist in the world. If you lose the box or it's destroyed before re-depositing, your items are gone!

## Box Status Indicators

Your boxes can have several status indicators:
  - [color=#00ff00]**Stored**[/color] - Box has items safely stored in the database
  - [color=#ffff00]**In World**[/color] - Box was withdrawn recently (less than 7 days ago)
  - [color=#ff0000]**Lost (Empty)**[/color] - Box was withdrawn over 7 days ago and never returned

## Reclaiming Lost Boxes

If you lost a box after withdrawing it (disconnected, round ended, etc.), and it shows as [color=#ff0000]"Lost (Empty)"[/color]:
1. Access a [color=#44cc00]Safety Deposit Console[/color]
2. Find the lost box in your list
3. Click the **Reclaim** button
4. A new empty box with the same ID will be issued to you

[color=#ff6600]Note:[/color] Reclaiming removes the old database record. Any items that were in the box when it was lost are gone permanently.

## Tips

<!-- WOLFGATE(SafetyDepositBox): how to name a box -->  - **Name your boxes** - Press the pen beside a stored box in the console's list, type the name and press Enter. Clicking away drops what you typed. A box you have out takes a hand labeler instead
  - **Deposit before leaving** - Always re-deposit your boxes before ending your shift
  - **Keep valuables safe** - Store important documents, rare items, or valuable equipment
  - **Multiple boxes** - You can own multiple boxes to organize different types of items
  - **ID cards can't be stored** - The system won't allow ID cards to be deposited for security reasons

## Item Preservation

The safety deposit system preserves:
  - **Paper content** - Written documents, stamps, and signatures
  - **Labels** - Custom names you've applied to items
  - **Stack counts** - The exact number of items in stacks
  - **Box nicknames** - Custom labels on the boxes themselves

## What Can Be Stored

<!-- WOLFGATE(SafetyDepositBox): which bags fit which box -->A box takes ordinary items that fit its grid and its size limit: Small boxes hold up to Normal items, while Medium and Large boxes hold up to Huge items, such as armour vests and hardsuits. Tools, weapons, clothing, ammunition, paperwork, food, drinks and most other gear are fine, and so are boxes and smaller bags to keep it tidy, though not bags of holding. Most backpacks, satchels and messenger bags only fit the Large box, and most duffel bags fit no box. Faction weapons are fine up to tier 3, faction armour and stock parts up to tier 2, with a limit on tier 2 parts and on medicine across the whole box; rocket and grenade launchers, other machine parts and anything built into a body or a machine are not.

Civilian cyborg modules are fine too; weapon, munitions, military and faction ones are not. A module is stored whole, so its hands have to be empty or hold what they came with. Put down everything else first, such as a used ID card or a cell you picked up. Whatever a module has used up stays used up.

A cyborg handles its own boxes with the two loose hands of its gripper module. A box it buys or withdraws goes in one of them, or on the floor if neither is free. Hold the box in one hand and use the other to put things in and take them out. The gripper can also pick up a hand labeler to name the box.

[color=#ff6600]The box refuses these:[/color]
  <SafetyDepositRefusedEmbed/>

[color=#44cc00]It still takes these, though some fall under the list above:[/color]
  <SafetyDepositRefusedEmbed List="Allowed"/>

Whatever is inside a stored item, such as a bag's contents or a gun's magazine, is held to the same rules. An item doesn't go in while something the box refuses is inside it. Anything refused that gets into an item later is handed back when you deposit the box; the rest stays where it was. The hidden pocket in a plushie or a cake has to be empty, so whatever is in one is handed back too.

Anything holding reagents may carry food, drink and welding fuel freely, and medicine beyond what it came with up to a limit across the whole box, but any other reagent only as much as it came with. A beaker holding any other lab-mixed chemical is refused; a refuelled welder or a pack of cigarettes is not.
  - **Monolithic Crystals**
