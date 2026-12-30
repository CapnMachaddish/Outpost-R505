# The wheel of moods.
wg-protogen-visor-calm = Calm
wg-protogen-visor-happy = Happy
wg-protogen-visor-sad = Sad
wg-protogen-visor-worried = Worried
wg-protogen-visor-angry = Angry
wg-protogen-visor-blank = Blank
wg-protogen-visor-own = Your Own Colors
wg-visor-own-face = Your Own Face
wg-visor-none = { $kind ->
    [screen] You have no screen to show a mood on.
    *[visor] You have no visor to show a mood on.
}
wg-protogen-visor-soon = Your { $kind ->
    [screen] screen
    *[visor] visor
} is still changing. Wait a moment.

# Read by whoever examines a visor or a screen up close.
wg-protogen-visor-examine-calm = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} looks [color=#7fcdb8]calm[/color].
wg-protogen-visor-examine-happy = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} looks [color=#e8cd7a]happy[/color].
wg-protogen-visor-examine-sad = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} looks [color=#7da3dc]sad[/color].
wg-protogen-visor-examine-worried = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} looks [color=#b99ad6]worried[/color].
wg-protogen-visor-examine-angry = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} looks [color=#d98080]angry[/color].
wg-protogen-visor-examine-blank = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} is blank. It says nothing about how { SUBJECT($target) } { CONJUGATE-BASIC($target, "feel", "feels") }.
wg-protogen-visor-examine-dark = { CAPITALIZE(POSS-ADJ($target)) } { $kind ->
    [screen] screen
    *[visor] visor
} is dark.
