## The board's Stories tab and story chapters.

wg-contract-category-errand = Odd jobs
wg-contract-category-story = Stories
wg-contract-story-line = {$story}, chapter {$chapter} of {$count}
wg-contract-stories-help = Stories are chains of short contracts. Your progress is saved with your character between shifts, and the next chapter is held on the board for you.
wg-contract-stories-finished = Finished
wg-contract-stories-open = Open chapter {$chapter}
wg-contract-stories-progress = {$done} of {$count} done
wg-contract-option-newcomer-stories = Offer me the contract stories for new players
wg-contract-story-debrief = {$story}, "{$title}": {$debrief}
wg-contract-story-next = Chapter {$chapter} of {$story}, "{$title}", is waiting for you on the board.
wg-contract-story-finished = You have finished {$story}.{$reward ->
    [0] {""}
   *[other] {" "}{$reward} thalers have been paid to your account as well.
}
wg-contract-story-finished-owed = You have finished {$story}. The {$reward} thalers it pays are owed to you and will be paid when you next open a board or the Contracts app.
wg-contract-story-reward-thalers = {$story}: {$pay} thalers have been paid to your account.
wg-contract-story-reward-items = {$story}: your reward is in your hands, or at your feet if your hands were full.
wg-contract-reason-story-moved = your place in its story was changed.
wg-contract-stories-sector-by = Sector event, for {$contractor}
wg-contract-stories-sector-help = A sector event is open to the whole sector. Each chapter's jobs go up on every board for anyone to sign, and the event moves on once enough of them are done. Everyone who took part shares the reward at the end.

## Sector events, said on the cargo channel.

wg-contract-sector-story-chapter = {$story}, chapter {$chapter}: "{$title}". The work is on every contract board, open to anyone.
wg-contract-sector-story-chapter-done = {$story}: "{$title}" is done.
wg-contract-sector-story-finished = {$story} is over. {$count ->
    [0] Nobody took part.
    [one] One contractor took part and has been paid.
   *[other] {$count} contractors took part and have been paid.
}
wg-contract-sector-story-progress = This chapter: {$done} of {$needed} done across the sector.
wg-contract-sector-story-cut-short-paid = The shift is ending before {$story} is over. You've been paid {$pay} thalers for your part in it.
wg-contract-sector-story-round-end = Sector event: {$story} stood at {$done} of {$count} chapters when the shift ended, with {$people ->
    [one] one contractor
   *[other] {$people} contractors
} taking part.

## Errands on foot, a first flight and a first landing.

wg-contract-errand-package-name = {$name} for the {$place} pad
wg-contract-location-errand = {$known ->
    [true] On foot at {$station}: the {$place} contract pad.
   *[other] On foot at {$station}: another of its contract pads, named once you sign.
}
wg-contract-objective-errand = {$known ->
    [true] Set the cargo down on the {$place} contract pad ({$done}/{$count})
   *[other] Set the cargo down on another contract pad ({$done}/{$count})
}
wg-contract-reason-pad-gone = the contract pad it was bound for is gone.
wg-contract-pad-name = {$place} contract pad
wg-contract-pad-inner = inner {$place}
wg-contract-pad-outer = outer {$place}
wg-contract-pad-numbered = {$place} {$number}
wg-contract-pad-examine = This is the {$place} contract pad on {$station}. Cargo for contracts signed at the boards is left on these pads, and errands on foot are set down on them.
wg-contract-pad-examine-yours = [color=#7fd18b]The cargo for "{$title}" goes here. Set it down on this pad.[/color]
wg-contract-pad-set-down = This is the right pad. Put the cargo down on it. Cargo in your hands or a bag doesn't count.
wg-contract-bearing = about {$metres} m {$direction} of {$from ->
    [board] the board
   *[other] you
}
wg-contract-bearing-here = right beside {$from ->
    [board] the board
   *[other] you
}
wg-contract-bearing-pad = The pad is {$bearing}.
wg-contract-bearing-pest = The nearest one is {$bearing}.
wg-contract-errand-started = The cargo is on the contract pad beside the board. Set it down on the {$place} contract pad, {$bearing}. Examine the cargo or open the contract in your PDA to see which way the pad is from where you are.
wg-contract-item-examine-errand = [color=#9fd3e0]Contract #{$id}, "{$title}", held by {$holder}. Set it down on the {$place} contract pad.[/color]
wg-contract-direction-n = north
wg-contract-direction-ne = north-east
wg-contract-direction-e = east
wg-contract-direction-se = south-east
wg-contract-direction-s = south
wg-contract-direction-sw = south-west
wg-contract-direction-w = west
wg-contract-direction-nw = north-west
wg-contract-direction-middle = central
wg-contract-direction-unknown = other
wg-contract-location-launch = Aboard a ship you can fly, at least {$metres} m out from {$station}.
wg-contract-objective-launch = Take a ship at least {$metres} m out from {$station}
wg-contract-location-landing = The surface of any world in the sector except Carcinoma, which is quarantined.
wg-contract-objective-landing = Set foot on one of the sector's worlds

## Odd jobs on foot at Central.

wg-contract-cael-errand-parcels = {$count ->
    [one] A parcel for another pad
   *[other] Parcels for another pad
}
wg-contract-cael-errand-parcels-brief = {$count ->
    [one] A parcel needs to go across Central on foot, to another of its contract pads. The label names the pad once you sign. The Port Authority adds a chit for Central's shops.
   *[other] {$count} parcels need to go across Central on foot, to another of its contract pads. The labels name the pad once you sign. The Port Authority adds a chit for Central's shops.
}
wg-contract-cael-errand-spares = Spare parts across the station
wg-contract-cael-errand-spares-brief = A crate of spare parts is waiting at the board for one of the other contract pads. It's too heavy to carry, so drag it there. No ship needed.

## Admin command.

cmd-contractstory-desc = Sets how many chapters of a contract story a character has finished, and posts the next. 0 grants an admin's story.
cmd-contractstory-help = Usage: contractstory <wgContractStory id> <chapters finished> [<player> <character|->]. Without a player, it uses your own character.
cmd-contractstory-invalid = Give a story id and a number of chapters from 0 to the story's length.
cmd-contractstory-no-character = You need to be playing a character to hold a story.
cmd-contractstory-done = {$story}: {$chapters} of {$count} chapters finished.
cmd-contractstory-hint-story = <story>
cmd-contractstory-hint-chapters = <chapters finished>

## Restored with the stories: First steps and Dead letters.

wg-contract-stories-none = No stories are open to you yet.
wg-story-first-steps = First steps
wg-story-first-steps-desc = The Port Authority starts every new arrival the same way. First comes a job on the plaza, then tools, a ship, a delivery run, a salvage job and a landing. If you don't need it, turn it off in the Interface tab of the Wolfgate options.
wg-story-first-steps-ending = 30,000 thalers from the Port Authority towards a hull of your own, and a favour owed.
wg-story-first-steps-1 = A parcel across the plaza
wg-story-first-steps-2 = Tools from the vendors
wg-story-first-steps-3 = A ship of your own
wg-story-first-steps-4 = First run
wg-story-first-steps-5 = First salvage
wg-story-first-steps-6 = First landing
wg-story-first-steps-debrief-1 = Caelestinus Central answers to no navy. Since the Caelestinus Accord, the station and the six anchors around it belong to the Bench. Its judges enforce the Common Writ on everyone who docks here, whatever flag they fly.
wg-story-first-steps-debrief-2 = Most people in Colossus fly no flag. They carry the ore that feeds the Halcyon's foundries and the food that feeds Helios. They pull wrecks apart, crew the freighters and staff the clinics. The navies hold the line, and the civilians are most of what stands behind it.
wg-story-first-steps-debrief-3 = Six ancient anchors around Caelestinus Central hold back the Unmooring. Inside their reach, the sector is merely dangerous. Past it, reality comes loose. Ships come back from out there with exotic matter worth a fortune, and some never come back. Your ship's radar draws where each band of their hold ends.
wg-story-first-steps-debrief-4 = Every station that pays for work posts it on Central's boards. Sevastopol keeps the sector's records. Hokkaido buys ore by the crate. The Anomalous Lab pays well for anything strange, as long as it arrives intact.
wg-story-first-steps-debrief-5 = The war between the United Nations and the Vanguard stopped when Kyphrus fell. Its wrecks still drift in rings round the worlds, beside the hulks of the Union's lost Freeports. Insurers pay well for papers like the manifest you found. Anything found beyond the anchors must be handed to the Bench.
wg-story-first-steps-debrief-6 = Kyphrus, the sector's sun, is gone. In its place hangs a black hole ringed by a bright accretion disk. The Collapse changed every world in the system, and opened some of them to landing for the first time. Their ground pays better than open space, and it is harder on the careless.
wg-contract-first-steps-plaza = A parcel across the plaza
wg-contract-first-steps-plaza-brief = The Port Authority wants to see that you can follow a label. A parcel is waiting at the board. Carry it to the contract pad named on it and set it down there. No ship needed.
wg-contract-first-steps-tools = Tools from the vendors
wg-contract-first-steps-tools-brief = Nobody works the docks without tools. Buy a crowbar and a wrench from the YouTool vendor, and pack each one by using it on the manifest parcel. The parcel is taken as soon as it is full. The Port Authority keeps the tools for its dock crews, and pays well over their price.
wg-contract-first-steps-launch = A ship of your own
wg-contract-first-steps-launch-brief = Most work is further out and needs a ship. Buy a small hull at the shipyard, or join a crew that has one. Then take the ship at least half a kilometre out from Central. The Port Authority logs every new pilot's first flight.
wg-contract-first-steps-run = First run to {$destination}
wg-contract-first-steps-run-brief = A sealed parcel is waiting at the board for {$destination}. Fly it there. It counts as delivered as soon as it is aboard the station, and most stations take visiting ships at their docking arms.
wg-contract-first-steps-salvage = First salvage
wg-contract-first-steps-salvage-brief = A small wreck is drifting a few kilometres out with its cargo manifest still aboard. Find it and bring the manifest back aboard Central, and the insurers will pay for the trouble. Your ship's radar marks the wreck once you sign.
wg-contract-first-steps-landing = First landing
wg-contract-first-steps-landing-brief = Much of the best-paid work is down on the sector's worlds. Fly down to any of them except Carcinoma, and step out onto the ground. Your radar marks each world's landing zone from orbit.
wg-contract-goods-crowbar = crowbar
wg-contract-goods-wrench = wrench
wg-story-dead-letters = Dead letters
wg-story-dead-letters-desc = A courier skiff was lost on the Central run with a sack of mail aboard. The Port Authority still wants its letters delivered.
wg-story-dead-letters-ending = 25,000 thalers and a favour owed by the Port Authority.
wg-story-dead-letters-1 = The skiff's mail sack
wg-story-dead-letters-2 = Late deliveries
wg-story-dead-letters-3 = The last letter
wg-story-dead-letters-debrief-1 = The skiff's log stops partway through an entry. Its pilot had logged two stops and was writing up the third. The sack itself was sealed and dry, and the Port Authority logged it as recovered intact.
wg-story-dead-letters-debrief-2 = Most of the letters were signed for. A neighbour took one in and promised to pass it on. Another was opened and read right there on the dock. One came back, because nobody was at its address to take it.
wg-story-dead-letters-debrief-3 = Sevastopol filed the letter under the name on its envelope and marked it as held for collection. Its register has a great many entries like that one.
wg-contract-dead-letters-sack = The skiff's mail sack
wg-contract-dead-letters-sack-brief = The courier skiff on the Central run went missing some time ago. Its wreck has turned up a few kilometres out, and the mail sack should still be aboard. Bring the sack back aboard Central for the Port Authority to sort.
wg-contract-dead-letters-round = Late deliveries
wg-contract-dead-letters-round-brief = Most of the letters can still go where they were addressed. The Port Authority has bundled them into {$count} parcels, one for each station. A parcel only counts at the station it's addressed to. The letters are late, but the clerks want them delivered anyway.
wg-contract-dead-letters-last = The last letter
wg-contract-dead-letters-last-brief = One letter came back. It was addressed to a hab that has since closed, so nobody was there to sign for it. Sevastopol keeps the sector's records, and it keeps letters like this one in case someone comes asking. Take it to {$destination}.
