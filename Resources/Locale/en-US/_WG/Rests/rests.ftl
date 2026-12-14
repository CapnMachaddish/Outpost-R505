guide-entry-wg-rests = Rests and Rifts
cmd-wgrest-desc = Places the Coda's Rests, says where they are and what each opens on, or chooses what the nearest opens on.
cmd-wgrest-help = Usage: wgrest place | wgrest where | wgrest set <pocket>
cmd-wgrest-placed = Rests placed: {$count}
cmd-wgrest-at = Rest at {$position}, holding {$radius} m, opening on {$pocket} (opened: {$open})
cmd-wgrest-set-unknown = There is no pocket called {$pocket}.
cmd-wgrest-set-none = There is no Rest on the map you are on.
cmd-wgrest-set-open = Someone has already been through that Rest's rift, so its pocket is made.
cmd-wgrest-set-done = The Rest at {$position} now opens on {$pocket}.

ent-WGRift = rift
    .desc = A wound in the dark. Hold a ship inside it and it will take her through.
wg-rift-pocket-name = Pocket
wg-rift-pocket-ftl-dead = No drive answers here. The only way out is the rift.
wg-pocket-vorago-name = Vorago Pocket
wg-pocket-pallor-name = Pallor Pocket
wg-pocket-vestigia-name = Vestigia Pocket
wg-pocket-noctis-name = Noctis Pocket
wg-pocket-fracta-name = Fracta Pocket
wg-pocket-amoena-name = Amoena Pocket
wg-rift-pull = The rift takes hold of the ship.
wg-rift-wants = The rift does not stir. It wants exotic matter.
wg-rift-salvage = The { $ship } came home with you. She is yours by salvage, and her title is in your hand.
ent-WGSalvageTitle = salvage title
    .desc = A card written at the rift for a hull brought home out of it. It holds her deed, as a captain's ID holds a bought ship's.

ent-WGSurveyLogger = survey logger
    .desc = It records a pocket beyond a rift once it has been kept there a few minutes. A recorded pocket is worth a good deal to whoever buys charts.
wg-survey-logger-examine = It holds [color=#9fc4ff]{$surveys}[/color] recorded {$surveys ->
    [one] pocket
   *[other] pockets
}.
wg-survey-logger-working = It is recording this one: {$percent}%.
wg-survey-logger-known = This pocket has been recorded already.
wg-survey-logger-done = The survey logger chimes. This pocket is recorded.
wg-survey-logger-examine-worlds = It holds [color=#9fc4ff]{$worlds}[/color] recorded {$worlds ->
    [one] world
   *[other] worlds
}, taken on the ground.
wg-survey-logger-working-world = It is recording this world: {$percent}%.
wg-survey-logger-known-world = This world has been recorded already.
wg-survey-logger-done-world = The survey logger chimes twice. This world is recorded.

# The worlds found in pockets.
wg-planet-hiems-surface = Hiems
wg-planet-scan-climate-hiems = Tundra, thawed hollows and meltwater lakes
wg-cavern-hiems-name = the Hollow Drifts
wg-cavern-hiems-map = Hiems Hollow Drifts

wg-planet-silva-surface = Silva
wg-planet-scan-climate-silva = Jungle, slow rivers and standing water
wg-cavern-silva-name = the Green Sinks
wg-cavern-silva-map = Silva Green Sinks

wg-planet-vestigia-surface = Vestigia
wg-planet-scan-climate-vestigia = Grassland gone grey, with shadow growth spreading through it
wg-cavern-vestigia-name = the Unlit Cellars
wg-cavern-vestigia-map = Vestigia Unlit Cellars

wg-planet-noctis-surface = Noctis
wg-planet-scan-climate-noctis = Sunless shadow ground and glowing groves
wg-cavern-noctis-name = the Under-Dark
wg-cavern-noctis-map = Noctis Under-Dark

wg-planet-fracta-surface = Fracta
wg-planet-scan-climate-fracta = Broken basalt, open magma and bare ore
wg-cavern-fracta-name = the Open Seams
wg-cavern-fracta-map = Fracta Open Seams

wg-planet-amoena-surface = Amoena
wg-planet-scan-climate-amoena = Meadow, copses and clear lakes
wg-cavern-amoena-name = the Quiet Wells
wg-cavern-amoena-map = Amoena Quiet Wells

# What is left on them.
wg-poi-helios-ruin = Fallen fortress
wg-poi-empty-house = Empty house

# The fallen Helios on Vestigia: what its people left written.
wg-helios-ruin-ledger = [bold]HELIOS II. Quartermaster's ledger.[/bold]

    Ships returned this quarter: none.
    Ships returned last quarter: none.
    Stores in the strongroom: counted twice, the same both times, and of no use to anyone.

    The lanes are empty. No convoy has come out from the core worlds since the sun fell, and no enemy has come either. I have stopped sending the pickets out. They come back with the same report and less fuel.

    Powder for sixty days. Bread for forty. Reaction mass for station-keeping, eleven.
    I gave the Grand Vizier the last figure. I was asked to count again.
wg-helios-ruin-order = [bold]By the hand of the Grand Vizier, to every Denasvar aboard.[/bold]

    The fortress will be held. That was the Sultan's word, and no other word has come since.

    The artificers say she is sinking toward the world below, a little each day. They say that nothing in this sky stays where it is put. Artificers have been wrong before.

    No boat leaves without my seal. Any Rahkshan found provisioning one will answer to me. We are the Dynasty's far wall, and a wall does not go looking for somewhere safer to stand.
wg-helios-ruin-letter = Aram,

    They are letting the families go down in the boats tomorrow. The crews are to stay. The Grand Vizier has relented that far, and no further.

    From the gallery you can see the whole world now. It is green from edge to edge, and there is not a light on it. There are streets down there, and it's as if nobody has ever lived in them. The six pillars hang dark above it all. We have watched them every night, and they have never woken.

    I keep thinking of Helios I, the one in the old stories, with the fleets coming and going, her banner over the docks. I used to think that was the past. Now I think it was somewhere else.

    Find high ground. Keep the little one warm. I will come when she is down, if there is a way.

    I love you.
wg-helios-ruin-last-log = [bold]HELIOS II. Final entry.[/bold]

    Station-keeping failed at the third bell. She is coming down on the grassland, and the artificers give her until evening.

    The boats are away with everyone who would go. Thirty of us are staying with the banner. Nobody ordered it.

    Let whoever reads this know what was here. This was a fortress of the Phaethon Dynasty. It held four hundred souls, a fleet, a chapel, and a wall of names going back to the landing. All of it stood, and none of it was ever taken.

    We were not beaten. We were left where nothing holds.

    She told us to hold. We held.
