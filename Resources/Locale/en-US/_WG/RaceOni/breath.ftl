# Sitting still, and the breath it gathers.
wg-oni-breath-sit = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "sit", "sits") } down and { CONJUGATE-BASIC($user, "go", "goes") } quiet.
wg-oni-breath-no-sit = You can't sit down here now.
wg-oni-breath-drunk = Your head swims. No breath will come until you're sober.
wg-oni-breath-gathered = { $count ->
    [one] One breath.
   *[other] { $count } breaths.
}
wg-oni-breath-disturbed = So much for quiet.
wg-oni-breath-faded = The quiet has worn off, and your breath with it.
wg-oni-breath-company = It's quiet beside { THE($user) }. Your hands are steady again.
wg-oni-breath-none = You have no breath gathered. Sit still for a while.
wg-oni-breath-not-yet = Not yet.
wg-oni-breath-cannot-rise = It isn't enough to get you up.
wg-oni-breath-risen = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "roll", "rolls") } to { POSS-ADJ($user) } feet in one breath!
wg-oni-breath-steady = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "breathe", "breathes") } out and { CONJUGATE-BASIC($user, "settle", "settles") }. Nothing will break the next blow!
wg-oni-breath-clap = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "clap", "claps") }, and the air jumps!
wg-oni-breath-examine-sitting = [color=#8fc7ff]{ CAPITALIZE(SUBJECT($user)) } { CONJUGATE-BASIC($user, "sit", "sits") } very still.[/color]
wg-oni-breath-examine = [color=#f2a65a]{ $count ->
    [one] One small flame burns
   *[other] { $count } small flames burn
} over { POSS-ADJ($user) } shoulders.[/color]
