ent-WGSkrellChronicle = long chronicle
    .desc = A thick book in a sea-green cover. Its keeper writes one page a shift, and use it on someone to ask for their signature. It smells faintly of salt.

wg-chronicle-title = Long Chronicle
wg-chronicle-page = Shift { $round }
wg-chronicle-signed-by = Signed by { $names }
wg-chronicle-read = Read Aloud
wg-chronicle-no-pages = Nothing is written here yet.
wg-chronicle-blank = Every page is blank. Whoever kept this book has another by now.
wg-chronicle-hint-write = You have one page for this shift. Once it is written it stays as it is.
wg-chronicle-hint-sign = This shift's page is written. Hold the book and use it on someone to ask them to sign.
wg-chronicle-placeholder = What will you want to remember a hundred years from now?
wg-chronicle-count = { $count } of { $max }
wg-chronicle-write = Write It Down
wg-chronicle-write-warning = You get one page a shift, and it can't be changed later. Staff can read it.

wg-chronicle-not-yours = This isn't your chronicle to write in.
wg-chronicle-written = This shift's page is already written.
wg-chronicle-saving = The ink is still wet. Try again in a moment.
wg-chronicle-too-long = That is more than fits on one page.
wg-chronicle-empty = There is nothing to write down.
wg-chronicle-read-wait = Let the last page settle before you read another.

wg-chronicle-load-failed = Your chronicle could not be loaded, so you have no book this round. Nothing in it is lost.
wg-chronicle-save-failed = Your page could not be saved. Keep the book open and try again: what you typed is still there.
wg-chronicle-already-stored = Your page for this shift was stored already, with other words. What you just typed is still in the open book, so copy it if you want to keep it.
wg-chronicle-sign-failed = The signature could not be saved. Ask again in a moment.

wg-chronicle-alert-name = A Page to Sign
wg-chronicle-alert-desc = Click to sign the page with the name others see you by. It stays in the book for good. Leave it to say no.
wg-chronicle-sign-ask = You ask { THE($other) } to sign today's page.
wg-chronicle-sign-request = { CAPITALIZE(THE($other)) } asks you to sign a page in { POSS-ADJ($other) } book. Click the alert to agree.
wg-chronicle-sign-page = { $request } The page reads: { $text }
wg-chronicle-sign-asked = You can't ask { THE($other) } right now.
wg-chronicle-sign-wait = You asked someone only a moment ago. Give them time to answer.
wg-chronicle-sign-nothing = Write this shift's page first.
wg-chronicle-sign-full = There is no room for another name under this page.
wg-chronicle-sign-already = You have signed this page already.
wg-chronicle-sign-far = You need to stand close, with the book held open for you.
wg-chronicle-sign-gone = That page is no longer in the book.
wg-chronicle-signed = { $name } signs the page.
wg-chronicle-signed-self = You sign the page.

cmd-chronicle-desc = Prints every page a player's characters have written in their chronicles.
cmd-chronicle-help = Usage: chronicle <username or user ID>
cmd-chronicle-hint-player = <player>
cmd-chronicle-unknown = There is no player { $player }.
cmd-chronicle-header = Chronicle pages of { $player }: { $count }
cmd-chronicle-page = #{ $id } | { $character } | round { $round } | { $time } | { $text } | signed: { $signatures }
cmd-chronicle-failed = The database could not be reached. See the server log.
cmd-chronicleremove-desc = Deletes one chronicle page, also from the book in the round.
cmd-chronicleremove-help = Usage: chronicleremove <page number>. The chronicle command and the admin log give the number.
cmd-chronicleremove-done = Page { $id } is deleted.
cmd-chronicleremove-unknown = There is no page { $id }.
