wg-ghost-orbit-category-xenonid = Xenonids
wg-ghost-orbit-xenonid-larva = {$count ->
    [one] 1 larva burrowed
   *[other] {$count} larvae burrowed
}

ent-ActionJoinXeno = Join as Xeno
    .desc = Find a burrowed larva to play. Every 10 active minutes as a xenonid earns your selected character 5u of black goo, up to 150u per round.
wg-xeno-goo-paid = Hive reward! { $name } received { $amount }u of black goo. Bank balance is now { $total }/{ $capacity }u.
wg-xeno-goo-full = The black goo bank for { $name } is full. Make room before the round ends to collect the rest of your hive rewards.
