# Three moves that end in something else.
wg-oni-kata-put-away = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "put", "puts") } { THE($target) } away!
wg-oni-kata-change-places = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "change", "changes") } places with { THE($target) }!
wg-oni-kata-hang-up = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "hang", "hangs") } { THE($target) } on the wall by the collar!
wg-oni-kata-sweep = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "sweep", "sweeps") } the floor with everyone's feet!
wg-oni-kata-down = { CAPITALIZE(THE($target)) } { CONJUGATE-BASIC($target, "drop", "drops") } off the wall.
wg-oni-kata-examine-hung = [color=#f2c14e]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BASIC($target, "hang", "hangs") } on the wall by { POSS-ADJ($target) } collar.[/color]

# Picked at creation.
wg-trait-category-oni-kata = Oni Kata
trait-wg-kata-put-away-name = Kata: Put Away
trait-wg-kata-put-away-desc = Two light punches, then the heavy attack key with an open locker or crate behind them. In they go. Without a pick, Oni know Put Away, Change Places and Sweep.
trait-wg-kata-change-places-name = Kata: Change Places
trait-wg-kata-change-places-desc = Light punch, dodge, light punch. You and the target swap spots. Without a pick, Oni know Put Away, Change Places and Sweep.
trait-wg-kata-hang-up-name = Kata: Hang Up the Coat
trait-wg-kata-hang-up-desc = Parry, light punch, then the heavy attack key with a wall behind them. They hang by the collar for 3 seconds. Without a pick, Oni know Put Away, Change Places and Sweep.
trait-wg-kata-sweep-name = Kata: Sweep
trait-wg-kata-sweep-desc = A school's heavy blow, light punch, dodge. Everyone close by without a guard up sits down for a second. Without a pick, Oni know Put Away, Change Places and Sweep.
