ent-WGActionMoult = Moult
    .desc = Climb out of your shell. It takes 20 seconds of keeping still and half a full stomach, and mends up to 25 points of bruises and cuts. For 10 minutes the new shell is soft: blows, cuts and stabs hurt more, and needles go in. Once every 45 minutes.
ent-WGEmptyChitinidShell = empty Chitinid shell
    .desc = The old shell of a Chitinid, split down the back. There is nobody in it, and it looks ready to fall apart at a touch.

wg-chitinid-soft-alert-name = Soft shell
wg-chitinid-soft-alert-desc = Your new shell hasn't hardened. Blows, cuts and stabs hurt 15% more than they hurt a Human, and syringes go in.

wg-chitinid-moult-early = Your shell isn't ready to come off. Try again in { $minutes } { $minutes ->
        [one] minute
       *[other] minutes
    }.
wg-chitinid-moult-hurt = You were hurt less than a minute ago. Wait until you have calmed down.
wg-chitinid-moult-room = There is no room to climb out in here.
wg-chitinid-moult-hungry = You are too hungry to grow a new shell. Eat first.

wg-chitinid-moult-start = You sit back and start to work your way out of your shell. Keep still.
wg-chitinid-moult-start-others = { CAPITALIZE(THE($user)) } starts to climb out of { POSS-ADJ($user) } shell.
wg-chitinid-moult-done = You climb out and leave your old shell behind. The new one is soft.
wg-chitinid-moult-hard = Your new shell has hardened.
wg-chitinid-moult-examine = [color=#e8d9b0]{ CAPITALIZE(POSS-ADJ($target)) } shell is new and still soft. A needle would go in.[/color]

wg-chitinid-shell-breaks = The empty shell falls to pieces.
