ent-WGActionShipBody = Body Language
    .desc = Speak with the ship's lamps, doors and hull. Point at something first and use the key instead, and the gesture is about that.

wg-ship-body-group-answers = Answers and Feelings
wg-ship-body-group-leading = Pointing and Leading
wg-ship-body-group-care = Care
wg-ship-body-group-ships = To Other Ships
wg-ship-body-again = Do It Again
wg-ship-body-rest = End the Mood
wg-ship-body-reflexes-on = Reflexes: On
wg-ship-body-reflexes-off = Reflexes: Off
wg-ship-body-about = { $gesture }: { $target }
wg-ship-body-needs = { $gesture } (open the wheel with its key, the mouse on someone or something)
wg-ship-body-words = { $ship }: { $words }
wg-ship-body-chat = [italic]{ $line }[/italic]

wg-ship-gesture-nod = Nod
wg-ship-gesture-nod-words = The lamps dip twice. Yes.
wg-ship-gesture-shake = Shake
wg-ship-gesture-shake-words = The light goes from side to side. No.
wg-ship-gesture-shrug = Shrug
wg-ship-gesture-shrug-words = Doors and shutters lift a little and drop. It doesn't know.
wg-ship-gesture-laugh = Laugh
wg-ship-gesture-laugh-words = The doors shake with laughter.
wg-ship-gesture-sulk = Sulk
wg-ship-gesture-sulk-words = The lamps sink, and the vents let out a long breath. It sulks.
wg-ship-gesture-hello = Hello
wg-ship-gesture-hello-words = A door lights up, and the lamps open one after another. Hello.
wg-ship-gesture-look-out = Look Out
wg-ship-gesture-look-out-words = Bright light sweeps the room, with two hard knocks. Look out!
wg-ship-gesture-knock-back = Knock Back
wg-ship-gesture-knock-back-words = The hull knocks back.
wg-ship-gesture-point = Point
wg-ship-gesture-point-words = A light runs along the wall and shows the way to something.
wg-ship-gesture-follow-me = Follow Me
wg-ship-gesture-follow-me-words = One lamp stays bright and waits. Follow it.
wg-ship-gesture-this-one = This One
wg-ship-gesture-this-one-words = The room dims, and one thing in it glows. This one.
wg-ship-gesture-not-that-one = Not That One
wg-ship-gesture-not-that-one-words = Something buzzes and glows amber. Not that one.
wg-ship-gesture-come-here = Come Here
wg-ship-gesture-come-here-words = A light runs away from somebody, twice. Come here.
wg-ship-gesture-stare = Stare
wg-ship-gesture-stare-words = One lamp brightens over somebody and stays with them.
wg-ship-gesture-shoo = Shoo
wg-ship-gesture-shoo-words = The lamps sink, and the nearest door glows green. Out.
wg-ship-gesture-mourning = Mourning
wg-ship-gesture-mourning-words = The ship sinks to half light. One lamp stays lit.
wg-ship-gesture-embrace = Embrace
wg-ship-gesture-embrace-words = The lamps near somebody turn warm, and the hull purrs.
wg-ship-gesture-dip-the-lights = Dip the Lights
wg-ship-gesture-dip-the-lights-words = It dips its lights in salute.
wg-ship-gesture-wag = Wag
wg-ship-gesture-wag-words = Its engines puff left, right, left. It wags.
wg-ship-gesture-bare-teeth = Bare Teeth
wg-ship-gesture-bare-teeth-words = Its locks glow red and its shutters rattle. It bares its teeth.
wg-ship-gesture-dock-kiss = Dock Kiss
wg-ship-gesture-dock-kiss-words = Both locks glow together, and then clunk softly.
wg-ship-gesture-play-dead = Play Dead
wg-ship-gesture-play-dead-words = Its lights go down one by one. It looks like a wreck.
wg-ship-gesture-waking-words = Lamp by lamp and door by door, the ship wakes.
wg-ship-gesture-sleep-words = The ship breathes out and falls asleep.
wg-ship-gesture-last-breath-words = Room by room the lights sink, from the hull inward. The ship draws its last breath.

wg-ship-gesture-fail-disabled = Body language is switched off.
wg-ship-gesture-fail-only-ai = Only an AI has that much body. From the helm you can nod and shake.
wg-ship-gesture-fail-elsewhere = That isn't part of your ship.
wg-ship-gesture-fail-no-target = Put the mouse on a thing first and open the wheel with its key.
wg-ship-gesture-fail-no-person = Put the mouse on a person first and open the wheel with its key.
wg-ship-gesture-fail-unseen = No camera shows that.
wg-ship-gesture-fail-too-soon = Your ship needs a moment.
wg-ship-gesture-fail-shushed = Someone shushed this place.
wg-ship-gesture-fail-leave-them-be = You have singled them out enough. Leave them be for a while.
wg-ship-gesture-fail-no-knock = Nobody has knocked yet.
wg-ship-gesture-fail-not-docked = You aren't docked to anything.

wg-ship-touch-category = Touch the Ship
wg-ship-touch-knock = Knock
wg-ship-touch-pat = Pat
wg-ship-touch-hold = Hold a Hand on It
wg-ship-touch-lean = Lean on It
wg-ship-touch-slap = Slap
wg-ship-touch-shush = Shush This Room
wg-ship-touch-shush-ship = Shush the Ship
wg-ship-touch-speak = Let This Room Speak
wg-ship-touch-speak-ship = Let the Ship Speak
wg-ship-touch-knock-heard = Knock.
wg-ship-touch-too-fast = Your hand needs a rest.
wg-ship-touch-shushed = This room will keep quiet for a while. Warnings still come through.
wg-ship-touch-shushed-ship = The ship will keep quiet for a while. Warnings still come through.
wg-ship-touch-unshushed = The ship may speak here again.

wg-ship-touch-hand = { $size ->
        [small] a small, { $heat ->
            [cold] cold
            [hot] hot
           *[warm] warm
        } hand
        [large] a large, { $heat ->
            [cold] cold
            [hot] hot
           *[warm] warm
        } hand
       *[plain] a { $heat ->
            [cold] cold
            [hot] hot
           *[warm] warm
        } hand
    }
wg-ship-touch-felt = { $touch ->
        [Pat] You feel a pat on your hull: { $hand }.
        [Knock] You feel somebody knock: { $hand }.
        [Hold] You feel { $hand } on your wall. It stays.
        [Lean] You feel somebody lean on you, with { $hand } on your wall.
        [Slap] You feel a slap: { $hand }.
        [Shush] You feel { $hand } on your wall, asking for quiet.
        [Speak] You feel { $hand } on your wall. You may speak there again.
        [HighFive] High five, with { $hand }!
       *[other] The hand on your wall is gone.
    }

ui-options-function-wg-ship-body-wheel = Body Language Wheel (as a Ship)
ui-options-function-wg-ship-body-nod = Nod (as a Ship)
ui-options-function-wg-ship-body-shake = Shake (as a Ship)
ui-options-wg-ship-body = Ships That Speak with Their Lamps
ui-options-wg-ship-gestures = Ship Gestures
ui-options-wg-ship-gestures-full = Full
ui-options-wg-ship-gestures-slow = Slow Fades
ui-options-wg-ship-gestures-words-only = Words Only
ui-options-wg-ship-gestures-off = Off
ui-options-wg-ship-reflexes = Ship Reflexes
ui-options-wg-ship-reflexes-full = Full
ui-options-wg-ship-reflexes-quiet = Quiet
ui-options-wg-ship-reflexes-off = Off
ui-options-wg-ship-words = Write Ship Gestures in Chat
ui-options-wg-ship-words-tooltip = Each gesture a ship makes near you is also written as a line in chat.
ui-options-wg-ship-body-volume = Ship Body Volume
