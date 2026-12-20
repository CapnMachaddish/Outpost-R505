wg-hollow-fixer = Ellis Rook
wg-hollow-hull-progress = Rook requires {$rank} · Your standing {$current} / {$needed}
wg-hollow-hull-locked = Locked
wg-hollow-fixer-desc = Sign in person at the Filthy Grail. Your rank with Rook determines which jobs and night window stock you can take.
wg-hollow-employer = the Round Table factors
wg-hollow-last-order = Mara Vale
wg-hollow-last-order-desc = Mara runs the bar at the Filthy Grail in the Outer Cloud.
wg-hollow-bar = the Filthy Grail
wg-hollow-intro = Last Orders
wg-hollow-intro-brief = Could you bring my menus over to the Filthy Grail? I paid the printer at Central a week ago. Once you leave with the parcel, check your PDA for coordinates.
wg-hollow-vagrants = Only Vagrants can take this work.
wg-hollow-in-person = Sign in person at Rook's ledger in the Filthy Grail.
wg-hollow-busy = You already have a job with Rook.
wg-hollow-sign = Join #{ $id } - { $title } (split pay, gain heat)
wg-hollow-signed = You've signed on for "{ $title }". You'll get a share of the pay and take heat when the job is done.
wg-hollow-risk-low = Low heat for each signer.
wg-hollow-risk = Moderate heat for each signer.
wg-hollow-risk-high = High heat. Recent work may put you over the warrant threshold.
wg-hollow-prize = { $amount } TC + { $item } (lead only)
wg-hollow-credits = { $amount } TC (lead only)
wg-hollow-fence = Sell sealed crates from NPC haulers to the fence at the Filthy Grail ({ $done }/{ $count })
wg-hollow-evidence = unmarked credits
wg-hollow-freight = stolen freight
wg-hollow-fence-risk = Each crate puts heat on the seller straight away. It counts toward the heat for this job.
wg-hollow-fenced = { $wanted ->
    [true] Customs put a warrant on you for selling stolen freight.
   *[false] Selling stolen freight raised your heat.
}
wg-hollow-fence-warrant = Fenced stolen freight at { $place }.
wg-hollow-wanted-rate = Sign while your heat is high and you have a Customs warrant to earn an extra 10% on your share of the final payment and { $tc } TC.
wg-hollow-wanted-signed = Rook marked you down for an extra 10% on your share and { $tc } TC when the job pays out.
wg-hollow-heat = { $wanted ->
    [true] Customs has a warrant out for you.
   *[false] Your work for Rook has raised your heat.
}
wg-hollow-warrant = Accepted payment for illegal work at { $place }.
wg-hollow-bounty-location = NPC target last reported about { $km } km from { $home }. { $active ->
    [true] Check this contract for its current coordinates.
   *[false] You'll get coordinates when you sign.
}
wg-hollow-follow-up = Rook has reserved "{ $title }" for you. Sign at his ledger within { $minutes } minutes.
wg-hollow-job-noquestions = No questions asked
wg-hollow-job-noquestions-brief = One parcel for { $destination }. It went on the manifest as laundry.
wg-hollow-job-papertrail = Double claim
wg-hollow-job-papertrail-brief = Two crews collected insurance on the same wreck. I want the original cargo manifest before the surveyor gets there.
wg-hollow-job-doublebook = Two sets of books
wg-hollow-job-doublebook-brief = Send both sets of accounts to { $destination }, including the one we kept from Customs.
wg-hollow-job-latefreight = Duty unpaid
wg-hollow-job-latefreight-brief = Three crates of undeclared luxuries for { $destination } on the next run out.
wg-hollow-job-badchemistry = Private order
wg-hollow-job-badchemistry-brief = Put { $goods } in the manifest parcel for the bar. The public pallets won't take it.
wg-hollow-job-silentpartner = Survey records
wg-hollow-job-silentpartner-brief = A prospector wants the probe readings before the claim goes public. Download a copy at the wreck.
wg-hollow-job-baddebt = Overdue loan
wg-hollow-job-baddebt-brief = I put up the money for that smuggler's refit. Haven't seen a payment since.
wg-hollow-job-manifest = Short shipment
wg-hollow-job-manifest-brief = I need two crates from a freight run. Examine each for a manifest seal. Use trade goods on the fence chute, or pull an unopened storage crate alongside and right-click the chute. Any cash you get there comes off my fee.
ent-WGContractMMCKey = MMC communications key
    .desc = A sealed encryption chip from an MMC communications shuttle. Its contacts fit a relay rack.
wg-hollow-job-insidejob = Spare keys
wg-hollow-job-insidejob-brief = MMC lost a communications shuttle. Pull both encryption keys from the wreck and bring them back to the Grail. My client needs the pair to listen in.
wg-hollow-job-blackbox = Flight inquiry
wg-hollow-job-blackbox-brief = I can sell both flight recorders if you get them off the wreck before tomorrow's inquiry.
wg-hollow-job-copydesk = Unpublished results
wg-hollow-job-copydesk-brief = The lab's gone bust. Their competitors want a copy of the archive on the wreck.
wg-hollow-job-looseends = Leaked routes
wg-hollow-job-looseends-brief = Someone sold our departure times to the captain of a smuggling convoy. Our haulers put up the bounty.
wg-hollow-job-freightring = Bulk freight
wg-hollow-job-freightring-brief = Five crates, still sealed. Count what the fence pays you as an advance.
wg-hollow-job-vault = The vault, part one
wg-hollow-job-vault-brief = The relay kept a log of every case that left the vault. Copy the register, then come back to my desk. I'll have the next job for you.
wg-hollow-job-vaultkeys = The vault, part two
wg-hollow-job-vaultkeys-brief = I traced three of the cases to another wreck. They're encrypted. Bring all three back to the Grail.
wg-hollow-job-kingpin = Protection money
wg-hollow-job-kingpin-brief = A warlord sent Mara a bill for protection. She's offering the same amount as a bounty on his flagship.
wg-hollow-job-highstakes = The hired ace
wg-hollow-job-highstakes-brief = Six crews chipped in for this one after the same pilot hit three of our haulers.
wg-hollow-repeat = You can sign for this job again in { $minutes } min.
wg-hollow-opportunity-gone = The job is no longer available.
wg-hollow-unstaffed = nobody is left at the port to take delivery
wg-hollow-shipment-gone = the last crate from that shipment is gone
wg-hollow-handoff = Hand the parcel to a player at { $destination } who hasn't signed for the job.
wg-hollow-divert = Sell one sealed crate from { $ship } bound for { $port } at the Grail's fence.
wg-hollow-job-counter = Under the counter
wg-hollow-job-counter-brief = A clinic wants { $goods } off the books. Try the medics at Central and bring the order back in the manifest parcel.
wg-hollow-job-secondhand = Second-hand goods
wg-hollow-job-secondhand-brief = A collector's after a TSFMC utility cap. Used is fine, as long as it's genuine. See if a marine will part with one.
wg-hollow-job-transit = Lost in transit
wg-hollow-job-transit-brief = We've got a buyer for a crate off a particular run. Check the ship and destination below before you make a deal. The fence pays part of the fee up front.
wg-hollow-job-courtesy = A professional courtesy
wg-hollow-job-courtesy-brief = Find someone at { $destination } willing to take a parcel with no return address. They have to hold it for a few seconds. Leave my name out of it.
wg-hollow-outsider = Outsider
wg-hollow-associate = Associate
wg-hollow-trusted = Trusted
wg-hollow-operator = Operator
wg-hollow-inner = Inner Circle
wg-hollow-hull = { $ship } ? { $rank } ({ $points } standing)
wg-hollow-lead = Sign as lead
wg-hollow-lead-pay = Pay before others join
wg-hollow-lead-help = Sign first, then have each eligible crewmate open this ledger and review your invitation. Sign-ups close after three minutes, when you leave the Grail or when work starts.
wg-hollow-join = Join contract ({ $time })
wg-hollow-review = Review
wg-hollow-invite = Crew invite from { $lead } - { $title }
wg-hollow-join-rank = You need { $points } standing with Rook. You have { $current }.
wg-hollow-join-blocked = Cannot join { $lead }. { $reason }
wg-hollow-join-closed = This job is no longer open to you.
wg-hollow-estimate = Estimated share before fees and extras is { $share } thalers. Rook standing +{ $points }. Base heat { $heat } per signer.
wg-hollow-roster = Signed by { $names }. { $open ->
    [true] Recruitment closes on departure, first progress or after three minutes.
   *[false] Recruitment closed.
    }
wg-hollow-response-guard = Protect the convoy
wg-hollow-response-guard-brief = Stay within 450 metres of the convoy for three minutes. Keep your distance from its guns.
wg-hollow-response-protect = Keep the target alive
wg-hollow-response-protect-brief = An NPC captain has a price on their head. Shadow the ship within 450 metres for three minutes. Its guns may still fire on you.
wg-hollow-response-intercept = Recover the evidence
wg-hollow-response-intercept-brief = Bring one marked MMC key, flight recorder or data case to Central in hand before the thieves finish the handoff.
wg-hollow-response-freight = Secure the shipment
wg-hollow-response-freight-brief = Guard the original freighter within 450 metres for three minutes or return one of its marked crates to Central.
wg-hollow-response-progress = Guard duty { $seconds }/180 s where applicable. Return recovered cargo to { $home }.
wg-hollow-jurisdiction = This assignment grants no police powers. Judges handle arrests and fines.
wg-hollow-conflict = Your crew cannot work both sides of this job.
wg-hollow-lost = The opposing crew finished first.
wg-hollow-cancel = The opposing job ended. The assignment has been withdrawn.
wg-hollow-disputed = Other players can take a Bench assignment against you. The first side to finish wins. Normal escalation rules apply.
wg-hollow-return = Return marked evidence in hand to { $home }.
wg-hollow-identified = If identified, you lose { $points } standing with { $client }.
wg-hollow-evidence-ledger = Identified on { $job }.
wg-hollow-witness = A witness saw the operation. Customs has new evidence.
wg-hollow-loud = A hit this public can trigger a warrant on its own.
wg-hollow-friendly-fire = Your crew fired on the vessel you were hired to protect.
wg-hollow-inner-only = Rook only trusts the Inner Circle with this commission.
wg-hollow-dead-letter = Dead letter
wg-hollow-dead-letter-brief = MMC left its informant registry on a wreck. Stay by the terminal for six minutes and get me the names before the scavengers get you.
wg-hollow-insider = The { $ship } is bound for { $port }. Last sighting at X { $x }, Y { $y }. Keep that between us.
wg-hollow-partner = Inner Circle partner

wg-hollow-posted = The Bench posted a response. Another player crew can take it and finish first. Normal escalation rules apply.
wg-hollow-contested = Another player crew has taken the opposing assignment. Only the first side to finish gets paid. Normal escalation rules apply.
wg-hollow-response-risk = You are competing against another player crew. The first side to finish wins. Normal escalation rules apply.
wg-hollow-tipped = Customs radioed security. { $tip }
wg-hollow-customs = Heat { $heat } / { $hot }{ $cooling } | Customs warrant { $wanted ->
    [true] active
   *[false] none
    }
wg-hollow-cooling = { " " }| Clear in { $minutes } min without new heat

wg-hollow-drop-point = Alternate drop at { $port } (X { $x }, Y { $y }).
wg-hollow-drop-freight = Sell the marked freight at this cargo chute instead of the Grail fence.
wg-hollow-drop-evidence = Bring the required items within 2.5 metres of this cargo chute instead of returning to the Grail.

wg-hollow-fence-verb = Turn in pulled crate for Short shipment
wg-hollow-seal-intact = Manifest seal intact. Short shipment accepts this crate unopened.
wg-hollow-seal-broken = Manifest seal broken. This crate no longer counts for Short shipment.
