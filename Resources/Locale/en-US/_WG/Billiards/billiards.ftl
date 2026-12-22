wg-billiards-window-title = Billiards
wg-billiards-window-power = Power
wg-billiards-window-power-value = { $power }%
wg-billiards-window-wheel = Wheel
wg-billiards-window-wheel-tooltip = Set the power with the mouse wheel while you drag. The drag then only aims.
wg-billiards-window-pocketed = Pocketed
wg-billiards-window-pocketed-count = { $count } / { $total }
wg-billiards-window-join = Join game
wg-billiards-window-leave = Leave
wg-billiards-window-skip = Skip turn
wg-billiards-window-skip-tooltip = Pass a player's turn.
wg-billiards-window-new-game = New game
wg-billiards-window-restart = Restart
wg-billiards-window-help-tooltip =
    Hold a billiards cue to play. Right-click a table to take one from its rack.
    To shoot, press on the felt, drag the way the ball should go, and let go. The further you drag, the harder the shot.
    Mouse wheel while dragging: fine aim, or power if Wheel is checked.
    Right click while dragging: put the shot down.
    Ball in hand: move the cue ball and click to place it. Right click to pick it up again.

wg-billiards-menu-title = Choose a game
wg-billiards-menu-back = Back
wg-billiards-menu-need-cue = Pick up a cue to start a game.

wg-billiards-mode-freeplay = Free play
wg-billiards-mode-freeplay-desc = No turns or score, make your own game.
wg-billiards-mode-casual = Casual
wg-billiards-mode-casual-desc = Every ball you sink is a point, clear the table with the highest score!
wg-billiards-mode-solids-stripes = Solids & Stripes
wg-billiards-mode-solids-stripes-desc = Sink all the solid or striped balls, then sink the black 8 ball to win the game!
wg-billiards-mode-killer = Killer
wg-billiards-mode-killer-desc = Sink a ball each turn or lose a life, last player remaining wins!
wg-billiards-mode-fewest-shots = Fewest shots
wg-billiards-mode-fewest-shots-desc = Challenge yourself to clear the table in as few turns as possible!

wg-billiards-players-anyone = Anyone can play
wg-billiards-players-solo = 1 player
wg-billiards-players-range = 1-{ $max } players

wg-billiards-examine-mode = A game of [color=yellow]{ $mode }[/color] is on the table.
wg-billiards-examine-turn = It's [color=white]{ $player }[/color]'s shot.
wg-billiards-examine-score = { $player }: { $score }
wg-billiards-examine-lives = { $player }: { $score ->
    [one] 1 life
   *[other] { $score } lives
}
wg-billiards-examine-cues = { $count ->
    [0] Its cue rack is empty.
    [one] Its rack holds 1 cue.
   *[other] Its rack holds { $count } cues.
}

wg-billiards-verb-take-cue = Take a cue
wg-billiards-verb-return-cue = Put the cue back
wg-billiards-verb-rack-empty = The rack is empty.
wg-billiards-verb-rack-full = The rack is full.

wg-billiards-callout-your-turn = Your turn!
wg-billiards-callout-ball-in-hand = Ball in hand!

wg-billiards-finish-casual = { $player } wins with { $score } { $score ->
    [one] point
   *[other] points
}!
wg-billiards-finish-tie = It's a tie!
wg-billiards-finish-rack = { $player } wins the rack!
wg-billiards-finish-killer = { $player } is the last one standing!
wg-billiards-finish-cleared = Cleared in { $shots } { $shots ->
    [one] shot
   *[other] shots
}!
wg-billiards-finish-game-over = Game over!
wg-billiards-finish-scratched = Scratched! Game over.

wg-billiards-popup-your-turn = It's your turn at the billiards table.
wg-billiards-popup-scratch = { $player } scratches! Ball in hand.
wg-billiards-popup-scratch-anyone = Scratch! Ball in hand.
wg-billiards-popup-sunk = { $player } sinks { $count } { $count ->
    [one] ball
   *[other] balls
}!
wg-billiards-popup-solids = { $player } takes solids.
wg-billiards-popup-stripes = { $player } takes stripes.
wg-billiards-popup-early-eight = { $player } sank the 8 early!
wg-billiards-popup-eight-spotted = The 8 goes back on the foot spot.
wg-billiards-popup-life-lost = { $player } loses a life.
wg-billiards-popup-out = { $player } is out!
wg-billiards-popup-rerack = Table cleared!
wg-billiards-popup-too-big = This many tables pushed together is too big to play billiards on.
wg-billiards-popup-foul-nohit = { $player } hits nothing. Foul, ball in hand.
wg-billiards-popup-foul-wrongball = { $player } hits the wrong ball first. Foul, ball in hand.
wg-billiards-popup-jolt = The balls go rolling as the deck lurches!
wg-billiards-popup-jolt-sunk = The jolt drops { $count } { $count ->
    [one] ball
   *[other] balls
}!
