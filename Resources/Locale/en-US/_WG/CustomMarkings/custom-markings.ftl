wg-custom-marking-creator-button = { $worn ->
    [0] Open library
    *[other] Open library ({ $worn } worn)
}
wg-custom-marking-creator-hint = Click a marking to put it on or take it off. Right click a marking to change it. To import or export markings, use the library.
wg-custom-marking-tile-tooltip = { $name } ({ $placement })
wg-custom-marking-tile-edit = Right click to change it.
wg-custom-marking-tile-new-tooltip = Draw a new marking.
wg-custom-marking-default-name = Custom marking

wg-custom-marking-library-title = Custom Markings
wg-custom-marking-library-heading = Your marking library
wg-custom-marking-library-hint = Draw your own markings and keep them here. A new marking is for the character that you drew it for. To use it on all your characters, select All characters. The server stores all the markings that you save. Other players can see them, and the server rules apply to them.
wg-custom-marking-library-new = Draw new
wg-custom-marking-library-new-tooltip = Draw a new marking.
wg-custom-marking-library-import = Import PNG
wg-custom-marking-library-import-tooltip = Import a 64x64 image with four facings: front and back at the top, right and left at the bottom. You can also import a 32x32 image of the front, or the exported file of an animated marking. The file does not contain the frame times or the erased pixels.
wg-custom-marking-library-counts = { $saved } of { $limit } saved, { $worn } of { $max } worn{ $elsewhere ->
    [0] {""}
    *[other] , { $elsewhere } kept for other characters
}
wg-custom-marking-library-loading = Loading...
wg-custom-marking-library-empty = Your library is empty. To make a marking, click Draw new.
wg-custom-marking-library-wear = Wear
wg-custom-marking-library-take-off = Take off
wg-custom-marking-library-edit = Change this marking.
wg-custom-marking-library-export = Save this marking as a PNG file in your CustomMarkings folder.
wg-custom-marking-exported = Saved {$file} in your CustomMarkings folder.
wg-custom-marking-library-open-folder = Open folder
wg-custom-marking-library-delete = Delete this marking.
wg-custom-marking-library-delete-confirm = Confirm?
wg-custom-marking-library-keep = Add to library
wg-custom-marking-library-keep-tooltip = This character wears a marking that is not in your library. Add the marking to your library to keep it and change it.
wg-custom-marking-library-stray = Not in your library
wg-custom-marking-library-stray-subtitle = { $placement } · Not in your library
wg-custom-marking-library-subtitle-all = { $placement } · All characters
wg-custom-marking-library-subtitle-character = { $placement } · This character only
wg-custom-marking-library-all-characters = All characters
wg-custom-marking-library-all-characters-tooltip = On: all your characters can wear this marking. Off: only this character can wear it.
wg-custom-marking-scope-all = For all your characters.
wg-custom-marking-scope-character = For this character only.

wg-custom-marking-reason-loading = Loading...
wg-custom-marking-reason-library-full = Your library is full ({ $limit } markings). Delete a marking first.
wg-custom-marking-reason-worn-full = This character wears { $max } markings, which is the maximum. Take one off first. One top, one bottom and one pair of socks don't count towards the limit.
wg-custom-marking-reason-unsaved-character = Save this character first. You can then keep a marking for this character only.

wg-custom-marking-editor-group-draw = Draw
wg-custom-marking-editor-group-facing = Facing
wg-custom-marking-editor-undo = Undo (Ctrl+Z)
wg-custom-marking-editor-redo = Redo (Ctrl+Y)
wg-custom-marking-editor-symmetry = Mirror drawing (M): draw on the two sides of the body at the same time.
wg-custom-marking-editor-side-mirror = Side mirror (S): draw on the two side views at the same time. The other view is a mirror.
wg-custom-marking-editor-nudge = Move the { $layer ->
    [erase] erased body
    *[drawing] drawing
} in this facing one pixel { $direction ->
    [left] left
    [right] right
    [up] up
    *[down] down
}.
wg-custom-marking-editor-flip = Flip the { $layer ->
    [erase] erased body
    *[drawing] drawing
} in this facing left to right.
wg-custom-marking-editor-mirror = Copy the { $layer ->
    [erase] erased body
    *[drawing] drawing
} to the other side view, as a mirror.
wg-custom-marking-editor-clear = { $layer ->
    [erase] Restore the body in this facing.
    [glow] Remove the glow in this facing.
    *[drawing] Clear this facing.
}
wg-custom-marking-editor-glow-moves = The glow moves with its pixels. Move the drawing.
wg-custom-marking-editor-mirror-sides = Available only for the side views.
wg-custom-marking-editor-show-hair-tooltip = Show or hide the hair and the facial hair on the canvas. The character keeps them.
wg-custom-marking-editor-opacity = Opacity
wg-custom-marking-editor-opacity-tooltip = The opacity in percent: 5 to 100.
wg-custom-marking-editor-colour-skin = Your character's skin color
wg-custom-marking-editor-colour-hair = Your character's hair color
wg-custom-marking-editor-colour-facial-hair = Your character's facial hair color
wg-custom-marking-editor-colour-eyes = Your character's eye color
wg-custom-marking-editor-used-colours-none = This shows the colors that you use.
wg-custom-marking-editor-used-colour = { $hex } at { $opacity }% opacity
wg-custom-marking-editor-placement = Placement
wg-custom-marking-editor-frames = Frames
wg-custom-marking-editor-frame-count = { $frame } of { $frames }
wg-custom-marking-editor-frame-strip = Click a frame to draw on it. Drag a frame to move it. Use [ and ] to select the previous or the next frame.
wg-custom-marking-editor-frame-seconds = { $seconds } s
wg-custom-marking-editor-frame-add = Add a frame after this frame, as a copy of it. A marking with two or more frames is animated.
wg-custom-marking-editor-frame-remove = Remove this frame.
wg-custom-marking-editor-frame-play = Play the frames (Space).
wg-custom-marking-editor-frame-reverse = Reverse the order of the frames.
wg-custom-marking-editor-frame-time-all = Set all frames to the time of this frame.
wg-custom-marking-editor-frame-ping-pong = After the last frame, play the frames in reverse order. A minimum of three frames is necessary.
wg-custom-marking-editor-frame-needs-two = A minimum of two frames is necessary.
wg-custom-marking-editor-frame-max = A marking can have a maximum of { $max } frames.
wg-custom-marking-editor-onion-skin = Onion skin
wg-custom-marking-editor-onion-skin-tooltip = Show a faint copy of the previous frame.
wg-custom-marking-editor-frame-time = Seconds
wg-custom-marking-editor-frame-time-tooltip = The time that this frame shows, in seconds: { $min } to { $max }.
wg-custom-marking-editor-erase-too-much = You erased too much. A minimum of { $percent }% of the body must stay, or must have a drawing on it.
wg-custom-marking-editor-reach = You can draw on the body, on its other markings, and a maximum of { $margin } pixels around them. The line shows this limit.
wg-custom-marking-editor-trim = Only what is on the body shows. The line marks its edge.

wg-custom-marking-layer-drawing = Drawing
wg-custom-marking-layer-drawing-tooltip = Draw the marking (1).
wg-custom-marking-layer-erase = Erase body
wg-custom-marking-layer-erase-tooltip = Hide the body below the marking (2). A minimum of { $percent }% of the body must stay, or must have a drawing on it.
wg-custom-marking-layer-glow = Glow
wg-custom-marking-layer-glow-tooltip = Make pixels of the drawing glow (3). These pixels stay bright in the dark, and continue to glow if you change their color.

wg-custom-marking-editor-canvas-large = 64 canvas
wg-custom-marking-editor-canvas-large-tooltip = On: draw on the full 64 pixel canvas of your custom body. Off: draw on the 32 pixel human frame. The art keeps its position on the body. A 64 pixel marking shows only on a 64 pixel custom body.

wg-custom-marking-tool-pencil = { $layer ->
    [erase] Pencil (B): erases the body
    [glow] Pencil (B): makes pixels glow
    *[drawing] Pencil (B): draws
}
wg-custom-marking-tool-eraser = { $layer ->
    [erase] Eraser (E): restores the body
    [glow] Eraser (E): removes the glow
    *[drawing] Eraser (E): clears pixels
}
wg-custom-marking-tool-fill = { $layer ->
    [glow] Fill (F): makes an area of one color glow
    *[other] Fill (F): changes the color of an area of one color
}
wg-custom-marking-tool-fill-erase = You cannot use Fill on this layer.
wg-custom-marking-tool-picker = Color picker (I): copies the color of a pixel of the drawing or of the body

wg-custom-marking-hint-pencil = { $layer ->
    [erase] Left click: erase the body. Right click: restore it.
    [glow] Left click: make pixels glow. Right click: remove the glow.
    *[drawing] Left click: draw. Right click: clear.
}
wg-custom-marking-hint-eraser = { $layer ->
    [erase] Left click: restore the body.
    [glow] Left click: remove the glow.
    *[drawing] Left click: clear pixels.
}
wg-custom-marking-hint-fill = { $layer ->
    [glow] Left click: make an area of one color glow. Right click: remove the glow.
    *[other] Left click: fill an area of one color. Right click: clear it.
}
wg-custom-marking-hint-picker = Click a pixel to copy its color.
wg-custom-marking-hint-keys = Shift+click: draw a line. Alt+click: copy a color. - and =: brush size.

wg-custom-marking-facing-south = Front
wg-custom-marking-facing-north = Back
wg-custom-marking-facing-east = Facing right
wg-custom-marking-facing-west = Facing left

wg-custom-marking-editor-sides = Set Each View
wg-custom-marking-editor-sides-tooltip = Give the front, back, right and left views different placements. Ears can be below the hair from the front and above it from the sides, for example.
wg-custom-marking-editor-sides-short = Different in some views
wg-custom-marking-placement-behind = Behind the body
wg-custom-marking-placement-behind-hint = The drawing is behind the body, and in front of a tail or wings that are there. If clothing hides a tail, it also hides the drawing on the tail.
wg-custom-marking-placement-behind-short = Behind the body
wg-custom-marking-placement-skin = On the skin
wg-custom-marking-placement-skin-hint = The drawing is on the body, below underwear and clothing. The hands and feet cover it. To draw on them, select On the hands and feet.
wg-custom-marking-placement-skin-short = Under clothing
wg-custom-marking-placement-hands = On the hands and feet
wg-custom-marking-placement-hands-hint = The drawing is on the hands and feet, below gloves and shoes. On other parts of the body, it shows on top of the uniform. If the character wears socks, the drawing on the feet and legs is below the socks.
wg-custom-marking-placement-hands-short = On the hands and feet
wg-custom-marking-placement-hair = On the hair
wg-custom-marking-placement-hair-hint = The drawing is on the head, hair and ears, below hats and masks. Headgear that hides the hair also hides the drawing.
wg-custom-marking-placement-hair-short = Hidden by headgear
wg-custom-marking-placement-front = On top of clothing
wg-custom-marking-placement-front-hint = The drawing is in front of the body and all clothing. Use it to draw on a tail in the back view. If clothing hides a tail, it also hides the drawing on the tail.
wg-custom-marking-placement-front-short = On top of everything
wg-custom-marking-placement-undergarmenttop = Underwear (top)
wg-custom-marking-placement-undergarmenttop-hint = The drawing is an undershirt, below clothing.
wg-custom-marking-placement-undergarmenttop-short = Undershirt layer
wg-custom-marking-placement-undergarmentbottom = Underwear (bottom)
wg-custom-marking-placement-undergarmentbottom-hint = The drawing is underwear, below clothing. It can hide anatomy, if the anatomy settings tell the game to do this.
wg-custom-marking-placement-undergarmentbottom-short = Underwear layer

wg-custom-marking-error-disabled = Custom markings are off on this server.
wg-custom-marking-error-cooldown = You did that too quickly. Wait, then try again.
wg-custom-marking-error-invalid = The marking data is not correct.
wg-custom-marking-error-blank = Draw something first.
wg-custom-marking-error-failed = The server did not save the marking. Try again.
wg-custom-marking-error-missing = The marking is not in your library.
wg-custom-marking-error-full = Your library is full. Delete a marking first.
wg-custom-marking-error-blocked = An admin blocked this art.
wg-custom-marking-error-daily = You cannot save more new drawings today. Try again tomorrow.
wg-custom-marking-error-import = The file must be a 64x64 or 32x32 PNG, or an exported file of a marking.
wg-custom-marking-error-import-large = This marking was drawn on a 64x64 body. To import it, select a character that has a 64x64 custom body.
wg-custom-marking-error-export = The game cannot save the file.

wg-custom-marking-admin-remove = Remove custom markings
wg-custom-marking-admin-block = Block custom markings

cmd-custommarkingblock-desc = Blocks the art of a custom marking by its hash and removes it from all characters, or removes the block.
cmd-custommarkingblock-help = Usage: { $command } <hash> [blocked: true/false]
cmd-custommarkingblock-invalid-args = Give an art hash from the admin log. You can also give true or false.
cmd-custommarkingblock-unknown = No art has that hash.
cmd-custommarkingblock-failed = The database did not accept the change. The cause is in the log.
cmd-custommarkingblock-blocked = Art blocked.
cmd-custommarkingblock-unblocked = Art unblocked.

wg-custom-marking-close-title = Unsaved changes
wg-custom-marking-close-text = You have unsaved changes. If you save them, your character wears them.
wg-custom-marking-close-save = Save
wg-custom-marking-close-discard = Close without saving
wg-custom-marking-close-keep = Keep editing

wg-custom-marking-placement-undergarmentsocks = Socks
wg-custom-marking-placement-undergarmentsocks-hint = Draw socks or stockings under shoes. They do not cover anatomy.
wg-custom-marking-placement-undergarmentsocks-short = Socks
