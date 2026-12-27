wg-resomi-fuss-verb = Fuss Over Them
wg-resomi-fuss-verb-message = Brush them clean and pick out a small splinter. Takes 8 seconds. They can step away.
wg-resomi-fuss-start = You start to fuss over { $target }.
wg-resomi-fuss-start-target = { $bird } starts to fuss over you. Step away if you don't want that.
wg-resomi-fuss-stand = You need your own two feet on the floor for that.
wg-resomi-fuss-out = { $target } is in no state to be fussed over.
wg-resomi-fuss-helpless = { $target } couldn't step away if they wanted to. Leave them be.
wg-resomi-fuss-again = You fussed over { $target } just now. Give them a minute.
wg-resomi-fuss-done = { $splinter ->
    [true] You brush { $target } clean and pick out a splinter.
   *[false] You brush { $target } clean. Much better.
}
wg-resomi-fuss-done-target = { $splinter ->
    [true] { $bird } brushes you clean and picks out a splinter. Ow!
   *[false] { $bird } brushes you clean. You are one of the flock now.
}
wg-resomi-fuss-tidy = { $target } looks neatly preened.
