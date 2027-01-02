# NPC traders (Docs/Wolfgate/Traders/plan.md)

## Conversation
trader-busy = One moment, please.
trader-put-on-table = Put it on the table, please.
trader-not-your-id = This isn't your ID.
trader-short = You're { $amount } short.
trader-request-item = I'll need your { $thing }, please.
trader-thing-payment = ID or cash
trader-thing-id = ID
trader-thing-id-voucher = ID or ship voucher
trader-thing-deed-id = ship's ID
trader-cannot-help = I can't help you with that.
trader-wont-trade = The trader wants nothing to do with you.
trader-verb-talk = Talk
trader-confirm-yes = Yes, go ahead.
trader-confirm-no = Never mind.

## Clearing the counter
trader-litter-card-warning = If nobody wants that ID, I'm throwing it out.
trader-litter-clear-emote = clears the leftovers off the counter.

## Windows
trader-dialogue-window-title = Conversation
trader-shop-window-title = For Sale
trader-shop-zone-cash = Cash on counter: { $amount }
trader-shop-zone-id = ID on counter: { $name }
trader-shop-zone-none = The counter is empty.
trader-shop-balance = Bank balance: { $amount }
trader-shop-basket-title = Your order
trader-shop-basket-empty = Your order is empty.
trader-shop-total = Total: { $amount }
trader-shop-purchase = Purchase
trader-shop-clear = Clear
trader-shop-search = Search...
trader-shop-search-empty = No matching items.
trader-shop-stock-left = { $name } ({ $count } left)

trader-wanderer-greeting = Got a minute before I pack up?
trader-wanderer-farewell = See you next time I'm in port.
trader-wanderer-prompt-shop = What have you got?
trader-wanderer-response-shop = Depends how far down the crate you're willing to dig.
trader-wanderer-prompt-who = Where do you get all this?
trader-wanderer-response-who = Estate sales, mostly. Won a whole cargo hold at cards once.
trader-shop-empty = Nothing in stock right now.
trader-shop-thanks = Pleasure doing business.

## Parcels
trader-parcel-open-verb = Open
trader-parcel-examine = There { $count ->
    [one] is one item
   *[other] are { $count } items
} inside.

## Shop receipt
trader-shop-receipt-name = Sales Receipt
trader-shop-receipt-header = [head=2]{ $trader }[/head]
    Sold to: { $customer }
    { $time }
trader-shop-receipt-line = { $count }x { $item } - { $price }
trader-shop-receipt-total =
    Total: { $total }
    Paid: { $paid }
    Change: { $change }

## Refuelling
trader-refuel-not-docked = Your ship isn't docked here.
trader-refuel-no-ship = I don't see your ship.
trader-refuel-full = Your tanks are already full.
trader-refuel-quote = { $count } generators, { $cost }.
trader-refuel-done = All done.
trader-refuel-receipt-name = Refuelling Receipt
trader-refuel-receipt-header = [head=2]{ $trader }[/head]
    Serviced for: { $customer }
    Ship: { $ship }
    { $time }
trader-refuel-receipt-line = { $generator }: { $amount } units { $fuel } - { $price }
trader-refuel-receipt-total =
    Total: { $total }
    Paid: { $paid }
    Change: { $change }

## Shipyard dealer
trader-shipyard-no-selling = I only sell new ships. Benny handles trade-ins.
trader-shipyard-prompt-unassign = I'd like to give up ownership of my ship.
trader-shipyard-response-unassign = Let me see the card.
trader-shipyard-unassign-confirm = Give up ownership of the { $ship }? The ship stays where it is, but your ID will no longer open its doors.
trader-shipyard-unassigned = I've taken the { $ship } off your ID. You can buy another ship now.
trader-shipyard-prompt-rename = I'd like to rename my ship.
trader-shipyard-response-rename = Sure. Can I see your ID?
trader-shipyard-rename-ask = What would you like to call the { $ship }?
trader-shipyard-rename-placeholder = New ship name
trader-shipyard-rename-cancelled = Keeping the old name, then.
trader-shipyard-renamed = Done. She's the { $ship } now.
trader-shipyard-papers-refused = I can't change those papers right now.
trader-shipyard-papers-refused-reason = I can't change those papers right now. { $reason }
trader-text-submit = Confirm
trader-shipyard-sold = She's all yours. Fly her carefully.
trader-shipyard-cash-only = I can't charge your account. Put the full amount on the counter and I'll give you your change.
trader-shipyard-counter-cash-label = On the counter:{" "}
trader-shipyard-unknown-design = Unknown design
trader-shipyard-receipt-name = Vessel Purchase Receipt
trader-shipyard-receipt-header = [head=2]{ $trader }[/head]
    Sold to: { $customer }
    { $time }
trader-shipyard-receipt-line = { $ship } ({ $design }) - { $price }

## Used ships
trader-used-window-title = Used ships
trader-used-empty = Nothing on the lot right now. Come back when somebody trades one in.
trader-used-buy = Buy
trader-used-row-detail = { $design } (seller: { $seller })
trader-used-no-ship = I don't see a ship on that ID.
trader-used-quote = I can give you { $amount } for the { $ship }.
trader-used-sale-refused = Can't take her like that, I'm afraid.
trader-used-sale-refused-reason = Can't take her like that, I'm afraid. { $reason }
trader-used-sale-done = I've paid { $amount } into your account.
trader-used-sale-done-cash = There's { $amount } on the counter for you.
trader-used-quote-voucher = You used a voucher for the { $ship }. I can take her back, but you won't get paid. Still want to sell?
trader-used-sale-done-voucher = All done. She's off your voucher.
trader-used-gone = Somebody beat you to that one.
trader-used-load-failed = She won't come out of the yard. Your money's back on the table.
trader-used-sold = Sold! The { $ship } is yours.
trader-used-no-session = I need a real buyer to put on the paperwork.
trader-used-deed-failed = Couldn't transfer the deed. I've refunded your account and kept the ship on the lot.
trader-used-deed-failed-cash = Couldn't transfer the deed. Your cash is back on the counter and the ship's still on the lot.
trader-used-new-stock = Fresh on the lot: the { $ship }, a { $design } - { $price }.
trader-used-sale-receipt-name = Vessel Trade-In Receipt
trader-used-sale-receipt-header = [head=2]{ $trader }[/head]
    Bought from: { $seller }
    { $time }
trader-used-sale-receipt-line = { $ship } - { $amount }
trader-used-buy-receipt-name = Used Vessel Receipt
trader-used-buy-receipt-header = [head=2]{ $trader }[/head]
    Sold to: { $customer }
    { $time }
trader-used-buy-receipt-line = { $ship } ({ $design }), formerly of { $seller } - { $price }

## Corwin Ashgrove - shipyard dealer (shipyard_dealer.yml)
trader-shipyard-greeting = Buying a ship today?
trader-shipyard-farewell = Safe flight.
trader-shipyard-prompt-civilian = What ships have you got for sale?
trader-shipyard-response-civilian = Here's the civilian catalogue.
trader-shipyard-prompt-expedition = Anything outfitted for expeditions?
trader-shipyard-response-expedition = These are our expedition ships.
trader-shipyard-prompt-sr = Can I see the Colonial staff list?
trader-shipyard-response-sr = Here you go. These are for Colonial staff.
trader-shipyard-prompt-who = What do you do?
trader-shipyard-response-who = Corwin Ashgrove. I sell new ships and handle the deeds. If you're trading one in, you want Benny down the concourse.

## Benny Sokolov - used ship salesman (used_ship_salesman.yml)
trader-used-greeting = Buying or selling?
trader-used-farewell = You know where to find me.
trader-used-prompt-lot = What have you got on the lot?
trader-used-response-lot = Have a look. Every one of them flew in here under her own power.
trader-used-prompt-sell = I'd like to sell my ship.
trader-used-response-sell = Let's see what she's worth.
trader-used-prompt-who = What do you do?
trader-used-response-who = Benny Sokolov. Dock here and I'll give you a price. Take your things off first, though. Whoever buys her gets everything on board. I sell as is, no refunds.

## Dara Voss - fuel dock trader (fuel_technician.yml)
trader-fuel-tech-greeting = What can I get you?
trader-fuel-tech-farewell = Mind the fumes on your way out.
trader-fuel-tech-prompt-shop = What have you got for sale?
trader-fuel-tech-response-shop = I've got generator fuel, IRE jars and welding fuel.
trader-fuel-tech-prompt-refuel = Can you refuel my ship?
trader-fuel-tech-response-refuel = Let me take a look at her.
trader-fuel-tech-prompt-who = Who are you?
trader-fuel-tech-response-who = Dara Voss. I run the fuel dock here at Central. If you're docked, show me your ship's ID and I'll quote you for a full top-up.
trader-surplus-greeting = Looking for surplus?
trader-surplus-farewell = Don't point it at me on your way out.
trader-surplus-response-shop = Mind the old inventory tags. I've marked the prices on the list.
trader-surplus-response-who = Depot auctions. They sell by the pallet, so I get whatever's in the bottom too.
trader-curios-greeting = Come in, have a look around.
trader-curios-farewell = Do stop by again.
trader-curios-response-shop = Which one caught your eye?
trader-curios-response-who = Estates, mostly. People die out here and leave the loveliest things.
trader-medic-greeting = Are you stocking a medbay?
trader-medic-farewell = Take care of yourself.
trader-medic-response-shop = Everything's still sealed. You can check the dates.
trader-medic-response-who = A few clinics sell me their overstock.
trader-shipwright-greeting = Watch your step. Cables everywhere today.
trader-shipwright-farewell = Good luck with the refit.
trader-shipwright-response-shop = Drives, thrusters, gyros. I've got the boards here too.
trader-shipwright-response-who = I fit out ships. Some crews can't spare the time to come back to the yard, so I bring the parts to them.
trader-fence-greeting = Keep your voice down. What do you need?
trader-fence-farewell = Give it a minute before you head out.
trader-fence-response-shop = Have a look. Leave the tags off, would you?
trader-fence-response-who = You ask a lot of questions for someone shopping here.
trader-armourer-greeting = Leave those in the crates, please.
trader-armourer-farewell = Thanks for stopping by.
trader-armourer-response-shop = Here's the list. I've only got one of each gun this trip.
trader-armourer-response-who = I buy up old navy stock when a ship gets scrapped.
trader-systems-greeting = What are you missing for the refit?
trader-systems-farewell = Let me know how the refit goes.
trader-systems-response-shop = Shield generators, drives, thrusters and boards. Just one of each this trip.
trader-systems-response-who = A couple of yards will sell to me if I pay up front.

trader-repair-no-vehicle = I don't see your vehicle. Park it out front.
trader-repair-fine = Nothing wrong with { THE($vehicle) } that I can fix.
trader-repair-quote = { CAPITALIZE(THE($vehicle)) }, full repair: { $cost }.
trader-repair-done = { CAPITALIZE(THE($vehicle)) } is good to go.
trader-devour-start = { CAPITALIZE(THE($trader)) } kneels over { THE($target) } and starts to eat.

# Traders who buy
trader-buyer-nothing = Put something on the counter that I can use. I'm after { $wants }.
trader-buyer-enough = I have all I need for now.
trader-buyer-offer = { $count ->
    [one] { $money } for it. Deal?
   *[other] { $money } for the { $count } of them. Deal?
}
trader-buyer-changed = That's not what I made you an offer for. Ask me again.
trader-buyer-thanks = Thanks. Here's your money.
