# The Visor tab of the character creator, for Protogens, Synths and synthetic bodies. For an IPC it is the Screen tab, and $kind is screen.
wg-visor-tab = { $kind ->
    [screen] Screen
    *[visor] Visor
}
wg-visor-own = { $kind ->
    [screen] Make My Own Screen
    *[visor] Make My Own Visor
}
wg-visor-own-tooltip = { $kind ->
    [screen] It takes the place of your screen marking. Untick it to go back to the marking.
    *[visor] It takes the place of your visor marking. Untick it to go back to the marking.
}
# For a species without a visor marking, whose synthetic bodies can have one.
wg-visor-own-tooltip-bare = It covers your eyes and mouth and lies over your snout. Untick it to have your own face back.
wg-visor-note = { $kind ->
    [screen] Pick a mood below to see its face and change it. The preview of your character shows the same mood. A reboot, low charge or a shutdown shows over any of them. Helmets and cloaks hide the screen.
    *[visor] Pick a mood below to see its face and change it. The preview of your character shows the same mood. Masks, helmets and cloaks hide the visor.
}
wg-visor-note-body = { $kind ->
    [screen] Your custom body has no screen. In Character Studio, pick the part that is its screen and tick Is the Screen. What you change here is saved until then.
    *[visor] Your custom body has no visor. In Character Studio, pick the part that is its screen and tick Is the Visor. What you change here is saved until then.
}
wg-visor-note-head = This head has no screen. Pick a monitor head under Markings, in the chassis category, and your screen shows on it. What you change here is saved until then.
wg-visor-drawn = { $kind ->
    [screen] Drawn in Character Studio. The art of the screen part, seen from each side, is its outline.
    *[visor] Drawn in Character Studio. The art of the visor part, seen from each side, is the outline of the screen.
}
wg-visor-open-studio = Open Character Studio
wg-visor-open-studio-tooltip = { $kind ->
    [screen] Draw, move or resize the part of your custom body that is the screen.
    *[visor] Draw, move or resize the part of your custom body that is the visor.
}
wg-visor-window = { $kind ->
    [screen] Screen
    *[visor] Visor
}

# The visor of a custom body, in Character Studio.
wg-visor-part = { $kind ->
    [screen] Screen
    *[visor] Visor
}
wg-visor-studio = { $kind ->
    [screen] Is the Screen
    *[visor] Is the Visor
}
wg-visor-studio-tooltip = { $kind ->
    [screen] This part's art becomes the outline of your screen. Your faces show inside it and nowhere else. A body has one screen.
    *[visor] This part's art becomes the outline of your visor's screen. Your faces show inside it and nowhere else. A body has one visor.
}
wg-visor-studio-reason-kind = { $kind ->
    [screen] Only a decoration can be the screen.
    *[visor] Only a decoration can be the visor.
}
wg-visor-studio-reason-merge = { $kind ->
    [screen] This part is the screen. Untick Is the Screen to merge it.
    *[visor] This part is the visor. Untick Is the Visor to merge it.
}
wg-visor-studio-edit = Edit Faces and Screen
wg-visor-studio-edit-tooltip = { $kind ->
    [screen] Opens the screen editor beside the studio. The dolls show what you change.
    *[visor] Opens the visor editor beside the studio. The dolls show what you change.
}
wg-visor-studio-chip = { $kind ->
    [screen] Screen
    *[visor] Visor
}
wg-body-rig-error-visors = The body has more than one visor or screen.
wg-body-rig-error-visor-kind = Only a decoration can be a visor or a screen.
wg-visor-reset = Start Over
wg-visor-reset-warning = This clears the shape, the screen and every face you made.
wg-visor-percent = { $value }%
wg-visor-degrees = { $value }°

# Moods that aren't on the wheel.
wg-visor-mood-rest = At Rest
wg-visor-mood-laugh = Laughing
wg-visor-mood-cry = Crying
wg-visor-mood-scream = Screaming
wg-visor-mood-growl = Growling
wg-visor-mood-sleep = Asleep
wg-visor-mood-dark = Shut Down

# The face card.
wg-visor-face = Face: { $mood }
wg-visor-face-own = Your own face.
wg-visor-face-like = Uses your face for { $mood } until you change it.
wg-visor-face-default = The face it comes with.
wg-visor-face-reset = Reset This Face
wg-visor-face-reset-tooltip = Go back to the face this mood comes with.
wg-visor-copy-from = Copy a Face
wg-visor-copy = Copy Here
wg-visor-copy-tooltip = Replace this face with the one picked.
wg-visor-part-0 = Eyes
wg-visor-part-1 = Mouth
wg-visor-part-2 = Extra 1
wg-visor-part-3 = Extra 2
wg-visor-pair = A Pair
wg-visor-even = Both Sides the Same
wg-visor-part-glow = Glows in the Dark
wg-visor-first = Left Shape
wg-visor-second = Right Shape
wg-visor-size = Size
wg-visor-spacing = Spacing
wg-visor-part-side = Left or Right
wg-visor-part-drop = Up or Down
wg-visor-turn = Turn
wg-visor-part-color = Own Color for This Part
wg-visor-face-screen = Own Screen Color in This Mood
wg-visor-face-idle = Own Animation in This Mood
wg-visor-face-idle-tooltip = Without one, the screen moves as it does at rest.

# The shape card.
wg-visor-shape = Shape
wg-visor-shape-reset = Reset Shape
wg-visor-width = Width
wg-visor-height = Height
wg-visor-wrap = Wrap Around
wg-visor-side = Left or Right
wg-visor-drop = Up or Down
wg-visor-tilt = Tilt
wg-visor-curve = Curve

# The screen card.
wg-visor-screen = Screen
wg-visor-screen-reset = Reset Screen
wg-visor-material = Material
wg-visor-material-tooltip = What the screen is made of. Shine sets how much of it shows.
wg-visor-material-glass = Glass
wg-visor-material-nanites = Nanites
wg-visor-material-tube = Old Tube
wg-visor-material-matrix = Lamp Matrix
wg-visor-material-hologram = Hologram
wg-visor-screen-color = Screen Color
wg-visor-face-color = Face Color
wg-visor-mood-colors = Moods Change the Face Color
wg-visor-rim-color = Rim Color
wg-visor-rim = Rim
wg-visor-shine = Shine
wg-visor-scanlines = Scanlines
wg-visor-pixel = Pixel Size
wg-visor-blink = Blinks
wg-visor-glow = The Whole Screen Glows
wg-visor-idle = Animation
wg-visor-idle-tooltip = Nothing moves or blinks for people who use reduced motion.
wg-visor-idle-none = Stays Still
wg-visor-idle-breathe = Dims and Brightens
wg-visor-idle-bob = Bobs Up and Down
wg-visor-idle-sway = Sways Left and Right
wg-visor-idle-scan = Runs a Line Down
wg-visor-speed = Speed
wg-visor-speed-1 = Slow
wg-visor-speed-2 = Normal
wg-visor-speed-3 = Fast
wg-visor-strength = Strength
wg-visor-strength-1 = Slight
wg-visor-strength-2 = Normal
wg-visor-strength-3 = Strong

# Outlines.
wg-visor-outline-classic = Classic
wg-visor-outline-oval = Oval
wg-visor-outline-block = Block
wg-visor-outline-wedge = Wedge
wg-visor-outline-crest = Crest
wg-visor-outline-goggles = Goggles
wg-visor-outline-slit = Slit
wg-visor-outline-hourglass = Hourglass
wg-visor-outline-fork = Fork
wg-visor-outline-brow = Brow
wg-visor-outline-tube = Rounded Tube
wg-visor-outline-letterbox = Letterbox

# Glyphs.
wg-visor-glyph-none = Nothing
wg-visor-glyph-round = Round
wg-visor-glyph-oval = Oval
wg-visor-glyph-tall = Tall
wg-visor-glyph-wide = Wide
wg-visor-glyph-square = Square
wg-visor-glyph-diamond = Diamond
wg-visor-glyph-ring = Ring
wg-visor-glyph-dot = Dot
wg-visor-glyph-line = Line
wg-visor-glyph-upright = Upright Line
wg-visor-glyph-arcup = Arc Up
wg-visor-glyph-arcdown = Arc Down
wg-visor-glyph-angled = Angled
wg-visor-glyph-sleepy = Sleepy
wg-visor-glyph-half = Half Circle
wg-visor-glyph-squint = Squint
wg-visor-glyph-cross = Cross
wg-visor-glyph-plus = Plus
wg-visor-glyph-heart = Heart
wg-visor-glyph-star = Star
wg-visor-glyph-spiral = Spiral
wg-visor-glyph-smile = Smile
wg-visor-glyph-frown = Frown
wg-visor-glyph-flat = Flat Line
wg-visor-glyph-open = Open
wg-visor-glyph-grin = Grin
wg-visor-glyph-fangs = Fangs
wg-visor-glyph-cat = Cat Mouth
wg-visor-glyph-wobble = Wobble
wg-visor-glyph-zigzag = Zigzag
wg-visor-glyph-dots = Dots
wg-visor-glyph-blush = Blush
wg-visor-glyph-drop = Drop
wg-visor-glyph-sparkle = Sparkle
wg-visor-glyph-bolt = Bolt
wg-visor-glyph-exclaim = Exclamation Mark
wg-visor-glyph-question = Question Mark
wg-visor-glyph-note = Note
wg-visor-glyph-brow = Eyebrow
wg-visor-glyph-chevron = Chevron
wg-visor-glyph-bars = Bars
wg-visor-glyph-moon = Moon
wg-visor-glyph-doze = Z
wg-visor-glyph-whiskers = Whiskers
wg-visor-glyph-signal = Signal
wg-visor-glyph-triangle = Triangle
wg-visor-glyph-prompt = Prompt
wg-visor-glyph-cursor = Cursor
wg-visor-glyph-hourglass = Hourglass
wg-visor-glyph-battery = Battery
wg-visor-glyph-power = Power Sign
wg-visor-glyph-trace = Pulse Trace
wg-visor-glyph-static = Static
