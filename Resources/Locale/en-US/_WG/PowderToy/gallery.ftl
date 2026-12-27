wg-powder-toy-share = Share
wg-powder-toy-share-tip = Puts what's on the screen in the gallery.
wg-powder-toy-gallery = Gallery
wg-powder-toy-gallery-tip = See and open what other players have made.

wg-powder-gallery-title = Powder Toy Gallery
wg-powder-gallery-search = Search by name, author or description
wg-powder-gallery-sort-top = Top
wg-powder-gallery-sort-newest = Newest
wg-powder-gallery-sort-yours = Yours
wg-powder-gallery-total = { $count ->
    [one] 1 creation
   *[other] { $count } creations
}
wg-powder-gallery-page = Page { $page } of { $pages }
wg-powder-gallery-back = Previous page.
wg-powder-gallery-next = Next page.

wg-powder-gallery-offline = Join a server to share and see creations.
wg-powder-gallery-unavailable = The gallery isn't available right now.
wg-powder-gallery-none = Nobody has shared anything yet. Be the first!
wg-powder-gallery-none-yours = You haven't shared anything yet.
wg-powder-gallery-none-found = No creations match your search.

wg-powder-gallery-author = by { $author }
wg-powder-gallery-facts = { $particles } particles, shared { $date }
wg-powder-gallery-like = +1
wg-powder-gallery-like-tip = Give this creation a +1.
wg-powder-gallery-like-back = Take your +1 back.
wg-powder-gallery-like-own = You can't give your own creation a +1.
wg-powder-gallery-likes = { $count ->
    [one] 1 like
   *[other] { $count } likes
}

wg-powder-gallery-open = Open
wg-powder-gallery-open-warning = This replaces what's on your screen.
wg-powder-gallery-opening = Opening...
wg-powder-gallery-opened = Opened "{ $title }".
wg-powder-gallery-open-failed = That creation can't be opened right now. Try again in a minute.
wg-powder-gallery-open-damaged = That creation is damaged and can't be opened.
wg-powder-gallery-delete = Delete
wg-powder-gallery-delete-warning = This deletes your creation and its likes for everyone.
wg-powder-gallery-remove = Remove
wg-powder-gallery-remove-warning = This hides it from everyone. "powdergallery restore { $id }" puts it back.
wg-powder-gallery-gone = Removed from the gallery.

wg-powder-share-title = Share a Creation
wg-powder-share-name = Name
wg-powder-share-description = Description (optional)
wg-powder-share-note = Everyone can see and open it. It shows your username, { $name }.
wg-powder-share-send = Share
wg-powder-share-sending = Sharing...
wg-powder-share-empty = There's nothing on the screen to share yet.
wg-powder-share-stopped = The game has stopped. Press Start Again first.
wg-powder-share-too-big = There's too much going on to share this. Let it settle, or clear some of it, and try again.
wg-powder-share-result-notitle = Give it a name first.
wg-powder-share-result-invalid = The server didn't accept this creation.
wg-powder-share-result-known = This creation is already in the gallery.
wg-powder-share-result-removed = A moderator removed this creation, so it can't be shared again.
wg-powder-share-result-dailylimit = You've shared as many creations as you can today. Try again tomorrow.
wg-powder-share-result-toomany = You have as many creations in the gallery as you can. Delete one to share another.
wg-powder-share-result-unavailable = The gallery isn't available right now. Try again in a minute.

cmd-powdergallery-desc = Removes a creation from the Powder Toy gallery, or puts it back.
cmd-powdergallery-help = Usage: powdergallery <remove|restore> <id>
cmd-powdergallery-unknown = There is no creation { $id }.
cmd-powdergallery-removed = Removed creation { $id }.
cmd-powdergallery-restored = Restored creation { $id }.
