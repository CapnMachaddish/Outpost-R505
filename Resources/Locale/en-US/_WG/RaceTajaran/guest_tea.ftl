# Guest tea (WGGuestTeaSystem).
reagent-name-wg-tea-caravan-strong = strong herb brew
reagent-desc-wg-tea-caravan-strong = Smoky herbs steeped until the water is almost black. Milk, water and a pinch of salt make caravan tea of it.
reagent-name-wg-tea-caravan-salted = salted herb brew
reagent-desc-wg-tea-caravan-salted = Strong herb brew with a pinch of salt in it. It wants water and milk now.
reagent-name-wg-tea-caravan = caravan tea
reagent-desc-wg-tea-caravan = A salted, milky tea of smoked herbs. No Tajaran lets a guest go without it.

wg-guest-tea-invited = {CAPITALIZE(THE($host))} pours you guest tea. Drink it and you are their guest.
wg-guest-tea-too-soon = { $minutes ->
    [one] You have only just had a guest. You can welcome the next one in a minute.
   *[other] You have only just had a guest. You can welcome the next one in {$minutes} minutes.
}
wg-guest-tea-guest = You are {THE($host)}'s guest now.
wg-guest-tea-host = {CAPITALIZE(THE($guest))} drinks your tea and is your guest now.
wg-guest-tea-examine = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} drunk guest tea with [color=#e8d9a8]{$hosts}[/color].
