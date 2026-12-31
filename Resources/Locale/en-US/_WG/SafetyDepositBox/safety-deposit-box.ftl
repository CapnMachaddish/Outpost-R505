# Safety Deposit Box Console UI
safety-deposit-console-title = Safety Deposit Box Console
safety-deposit-console-header = Safety Deposit Box Management
safety-deposit-console-purchase-section = Purchase New Box
safety-deposit-console-bank-payment-note = Cost will be deducted from your bank and savings accounts.
safety-deposit-console-purchase-small = Small (4x3, no large items) - { wg-currency-sign }{$cost}
safety-deposit-console-purchase-medium = Medium (6x4) - { wg-currency-sign }{$cost}
safety-deposit-console-purchase-large = Large (9x4) - { wg-currency-sign }{$cost}
safety-deposit-console-deposit-section = Deposit Box
safety-deposit-console-box-in-slot = Box {$id} in slot
safety-deposit-console-no-box-in-slot = No box in slot
safety-deposit-console-deposit-button = Deposit Box
safety-deposit-console-withdraw-button = Withdraw
safety-deposit-console-reclaim-button = Reclaim
safety-deposit-console-owned-boxes = Your Safety Deposit Boxes:
safety-deposit-console-no-boxes = You don't own any safety deposit boxes yet.
safety-deposit-console-box-id = Box ID: {$id}... - {$status}
safety-deposit-console-box-id-short = Box ID: {$id}...
safety-deposit-console-box-unnamed = Box {$id}
safety-deposit-console-box-deposited = Stored
safety-deposit-console-box-not-deposited = Not Stored
safety-deposit-console-box-in-world = In World
safety-deposit-console-box-lost = Lost
safety-deposit-console-box-small = small safety deposit box
safety-deposit-console-box-medium = medium safety deposit box
safety-deposit-console-box-large = large safety deposit box
safety-deposit-console-rename = Rename this box.
safety-deposit-console-rename-out = Deposit this box to rename it here, or use a hand labeler on it.
safety-deposit-console-rename-placeholder = Box name

# Purchase confirmation
safety-deposit-console-confirm-title = Confirm Purchase
safety-deposit-console-confirm-text = Buy a [bold]{$box}[/bold] for [color=#ff6600]{ wg-currency-sign }{$cost}[/color]? The cost is taken from your bank and savings straight away.
safety-deposit-console-confirm-buy = Buy
safety-deposit-console-confirm-cancel = Cancel

# Safety Deposit Box Entity
safety-deposit-box-boxSlot = Box Slot
safety-deposit-console-boxSlot = Box Slot

# Console popups
safety-deposit-console-error-invalid-box-size = Error: Invalid box size.
safety-deposit-console-error-no-character-data = Error: Could not load character data.
safety-deposit-console-error-no-bank-account = Error: No bank account found.
safety-deposit-console-error-insufficient-funds = Insufficient funds. You need { wg-currency-sign }{$cost}, but only have { wg-currency-sign }{$bank} in bank and { wg-currency-sign }{$savings} in savings.
safety-deposit-console-error-transaction-failed = Transaction failed.
safety-deposit-console-error-box-busy = That box is still being saved. Try again in a moment.
safety-deposit-console-error-save-item = Couldn't save {THE($item)}. Nothing was deposited. Remove it and try again.
safety-deposit-console-purchase-success = Safety deposit box purchased! Box ID: {$id}...
safety-deposit-console-error-no-box-in-slot = Please insert a safety deposit box.
safety-deposit-console-error-invalid-box = Invalid safety deposit box.
safety-deposit-console-error-not-owner = This box does not belong to you.
safety-deposit-console-error-no-storage = Error: Box has no storage.
safety-deposit-console-deposit-success = Safety deposit box contents saved. The box has been stored.
safety-deposit-console-deposit-nested-refused = The box has been stored. {$count ->
    [one] One item can't be stored or would go over the box's limits, and was handed back: {$items}.
   *[other] {$count} items can't be stored or would go over the box's limits, and were handed back: {$items}.
}
safety-deposit-console-error-box-not-found = Box not found.
safety-deposit-console-error-not-lost = This box is not lost and cannot be reclaimed.
safety-deposit-console-reclaim-success = Lost box reclaimed! A new empty box has been issued.
safety-deposit-console-error-already-withdrawn = Box already withdrawn in world.
safety-deposit-console-withdraw-success = Safety deposit box retrieved.
safety-deposit-console-box-on-floor = No free hand could take the box, so it is at your feet.
safety-deposit-console-withdraw-refused = Safety deposit box retrieved. {$count ->
    [one] One item can no longer be stored in it and was left at your feet: {$items}.
   *[other] {$count} items can no longer be stored in it and were left at your feet: {$items}.
}
safety-deposit-console-withdraw-failed = {$count ->
    [one] One item couldn't be taken out and is still stored. Please tell staff.
   *[other] {$count} items couldn't be taken out and are still stored. Please tell staff.
}

# Putting an item in the box
safety-deposit-box-refuses-contents = You can't put {THE($item)} in that while it holds {THE($inside)}. Take that out first.

# Examine text
safety-deposit-stored-examine = [color=gray]This item has a signature on it that indicates that it was at one point stowed in a deposit box.[/color]
safety-deposit-box-examine-id = [color=cyan]Box ID:[/color] {$id}...
safety-deposit-box-examine-owner = [color=yellow]Owner:[/color] {$owner}

# Guidebook list of refused items; anything missing here is listed under its raw name
safety-deposit-refused-component-idcard = ID cards
safety-deposit-refused-component-currency = Currency (faction scrip, LPCs, telecrystals)
safety-deposit-refused-component-store = Anything with a store
safety-deposit-refused-component-encryptionkey = Encryption keys
safety-deposit-refused-component-headset = Headsets
safety-deposit-refused-component-radiomicrophone = Handheld radios and radio microphones
safety-deposit-refused-component-radiojammer = Radio jammers
safety-deposit-refused-component-subdermalimplant = Implants
safety-deposit-refused-component-implanter = Implanters
safety-deposit-refused-component-safetydepositbox = Safety deposit boxes
safety-deposit-refused-component-shipyardvoucher = Shipyard vouchers
safety-deposit-refused-component-overwatchconsole = Overwatch consoles
safety-deposit-refused-component-ghostrolemobspawner = Ghostrole spawners (such as reinforcement radios)
safety-deposit-refused-component-doorremote = Door remotes
safety-deposit-refused-component-nukedisk = Nuclear authentication disks
safety-deposit-refused-component-contraband = Contraband (items that sell for UNMC or DC), apart from the faction gear below
safety-deposit-refused-component-thiefundeterminedbackpack = Thief kits
safety-deposit-refused-component-accessoverrider = Access overriders
safety-deposit-refused-component-pda = PDAs
safety-deposit-refused-component-machineboard = Machine boards
safety-deposit-refused-component-flatpack = Flatpacks
safety-deposit-refused-component-mobstate = Anything alive (mice, hamsters and other pets)
safety-deposit-refused-component-mindcontainer = Anything that can hold a mind (brains, personal AIs)
safety-deposit-refused-component-plantanalyzer = Plant analyzers, which carry plant genes
safety-deposit-refused-component-seed = Seeds, which carry plant genes
safety-deposit-refused-tag-unstashable = Items marked unstashable (some weapons and loot)
safety-deposit-refused-tag-safetydepositblacklist = Items marked unstashable (some weapons and loot)
safety-deposit-refused-component-machinepart = Machine parts (capacitors, manipulators, matter bins), apart from the stock parts below
safety-deposit-refused-component-computerboard = Computer boards
safety-deposit-refused-component-baseelectronics = Electronics (door, APC, firelock and law boards)
safety-deposit-refused-component-reactorpart = Reactor parts and fuel rods
safety-deposit-refused-component-upgradekit = Lathe upgrade kits
safety-deposit-refused-component-mechequipment = Mech weapons and tools
safety-deposit-refused-component-mechassembly = Mech harnesses
safety-deposit-refused-component-hardpointitem = Vehicle hardpoints
safety-deposit-refused-component-borgmodule = Cyborg modules, apart from the civilian ones below
safety-deposit-refused-component-bodypart = Limbs, augments and cybernetic limbs
safety-deposit-refused-component-organ = Organs and cybernetic implants
safety-deposit-refused-component-emag = Emags and access breakers

# Guidebook names of the allow list's refusal groups and allowances
safety-deposit-refused-materials = Plastitanium and fissile uranium
safety-deposit-refused-launchers = Rocket and grenade launchers
safety-deposit-refused-viper-hardsuits = Viper Group hardsuits above the BROOD mk.I
safety-deposit-refused-elite-hardsuits = Commander, ERT leader, elite and death squad hardsuits
safety-deposit-refused-bluespace-storage = Bags of holding and other bluespace storage
safety-deposit-refused-built-in-weapons = Weapons built into cyborgs, augments, vehicles and modsuits
safety-deposit-refused-borg-modules = Weapon, munitions, military and faction cyborg modules
safety-deposit-refused-nuclear-ordnance = Nuclear delivery beacons, warhead keys and dead-man switches
safety-deposit-refused-war-declarators = War declarators
safety-deposit-refused-command-gear = The Overseer's hardsuit, and the Director of Care's T-53 tacsuit and boots
safety-deposit-refused-drone-loot = Unopened drone blackbox data recorders and rogue unit bundles
safety-deposit-refused-mech-parts = Mech chassis, limbs and harnesses
safety-deposit-refused-magic-and-admin = Magic, cult and admin items
safety-deposit-allowed-faction-weapons = Faction guns, melee weapons, shields and ammunition up to tier 3
safety-deposit-allowed-faction-armour = Faction suits and armour up to tier 2
safety-deposit-allowed-faction-gear = Tier 1 faction gear (magboots, gas masks, visors, holsters)
safety-deposit-allowed-power-cells = Power cells
safety-deposit-allowed-tier1-parts = Tier 1 stock parts
safety-deposit-allowed-tier2-parts = Tier 2 stock parts, up to {$limit} per box
safety-deposit-allowed-borg-modules = Civilian cyborg modules, holding only what they came with
safety-deposit-allowed-reagents-medicine = Medicine beyond what an item comes with, up to {$units}u per box
