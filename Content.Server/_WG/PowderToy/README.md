# PowderToy

The Powder Toy, a falling-sand physics game, running on the player's own client. It is in the Gamehub, on every PDA and
from the lobby's Games button, with nothing to download. The `powdertoy` console command opens it too, for
admins only. Creations are kept by sharing them to the gallery.

**Playing.** Pick a section on the right, or search, then left click a tile under the picture and paint with left
click. Right click erases until a tile is right clicked, which puts that tile on the right button; right clicking it
again goes back to erasing. The mouse wheel sizes the brush and the space bar pauses. The arrow keys steer the first
stickman and WASD the second. A fan wall blows the way it is dragged. The line under the picture shows the element,
temperature and pressure under the mouse.

**Gallery.** Share puts a copy of the screen in the server's gallery, with a name, a description and the player's
username. Anyone connected can search the gallery by those, sort it by likes or date, open a creation in their own game
and give it a +1. A player has one +1 for each creation, can take it back, and can't give one to their own; there is no
negative rating. Authors can delete their own creations. Moderators can remove any: a removed creation stays in the
database, hidden, so that it can't be shared again. `powdergallery <remove|restore> <id>` does the same from the
console, with ids from the `WGPowderToy` admin logs. The limits are in `PowderGalleryCVars` (`wg.powdertoy.*`).

The gallery is in the `wolfgate_powder_creation` and `wolfgate_powder_like` tables. The server's `PowderGallerySystem`
keeps the list in memory and loads saves and thumbnails when asked. It can't run the game, so it checks only a save's
size and header. `PowderSave` on the client treats every save as hostile: it reads a whole file and checks it before
anything on the screen changes. Its format is this port's own, not the original's.

**Code.** `PowderToySession` runs the simulation on one worker thread and draws on another, from a copy, so a heavy
scene slows the game down without holding up the client. On a PC with fewer than four processor threads one worker does
both, because the engine's own jobs need the rest. The session also keeps the small pictures in the View menu up to date
while that menu is open. Nothing is drawn while the game is paused, or on an empty screen once the air is still. Some
creations take half a minute a tick, so Clear, opening a creation and closing the window end the running tick
(`PowderToySession.Replace`, `PowderSimulation.Stop`). `PowderToyScreen` shows the picture and takes the mouse and keyboard. `PowderToyWindow` has
the toolbar, with its menus in `PowderToyWindow.Menus.cs` and the sections, tiles and search in
`PowderToyWindow.Palette.cs`; `PowderGalleryWindow` and `PowderShareWindow` open from it. `PowderToyUIController` keeps to one
window for the whole session. `PowderToyCatalog` lists everything there is to paint with. `powdertoy_bench` plays fixed
scenes and logs how long ticks and client frames take; `powdertoy_bench quit` closes the client afterwards.

**Engine.** `Content.Client/_WG/PowderToy/Engine` is a C# port of the simulation and renderer, with all 194 elements (a file
each in `Elements`). It draws the same random numbers and does the same sums in the same order as the original, so both
reach the same state from the same start. `PowderSimulationTest` holds checksums taken from the original; keep them
passing when changing the engine.

The port takes shortcuts that the original doesn't have and that don't change the results. `PowderShortcutTest` compares
them with checksums from before most of them. Two need care when changing the engine:

- `PowderSimulation.Pools.cs` remembers which liquids are connected and which rows hold a single element. During a tick,
  write to the map only through `SetMap`, or what it remembers goes wrong without an error.
- Fire and plasma skip neighbours they do nothing to. An element that fire should affect without being flammable has to
  be added to `PowderSimulation.Burns`.

The others: neighbours are counted without branches, water surrounded by water skips its search for something to react
with, still air isn't worked out again, and Game of Life keeps the first kind of neighbour apart from the rest.

It differs from the original in these places:

- A new game has solid edges, so nothing falls out of the picture. The original starts with open ones.
- Newtonian gravity uses a Fourier transform of its own in place of FFTW, so its forces differ in the last digits.
- Fire is drawn with one rounding instead of nine, so a pixel can be a few shades brighter.
- A stickman's leg that a glitch throws over 10,000 pixels in one tick hits nothing. The original steps all the way,
  which can take minutes.
- With Level Water on, searches for a lower gap stop counting the gaps inside walls once they have looked at a million
  pixels in vain in one tick. Liquid can't enter those and levels as fast as before, but different random numbers are
  drawn. A large pool with walls in it took seconds a tick.
- A wall just outside the map, odds of one in nothing and a fighter number that is no fighter's do nothing. The
  original reads other memory or crashes. A save from another player can cause each of them.
- C++ leaves the order in which function arguments are worked out to the compiler. The port goes left to right, so
  where two arguments are random it can pick different numbers from a given build of the original.

The original's save files, stamps, signs, undo, custom Game of Life rules, Lua and website are not ported.

## Credits

`Content.Client/_WG/PowderToy/Engine` is ported from [The Powder Toy](https://github.com/The-Powder-Toy/The-Powder-Toy) at commit
`b3e723a7ad4d21e89c3632305d8d16bc5f3512d5` and is under the GPL-3.0 (its
`LICENSE.txt`), not the AGPL-3.0 like the
rest of `_WG`. The element descriptions in `Resources/Locale/en-US/_WG/PowderToy/elements.ftl` come from it too, under
the same license.

The original game was designed by Stanislaw K Skowronek. The Powder Toy credits, in its own order: Stanislaw K
Skowronek, Simon Robertshaw, Skresanov Savely, Pilihp64, Catelite, Victoria Hoyle, Nathan Cousins, jacksonmj, Felix
Wallin, Lieuwe Mosch, Anthony Boot, Me4502, MaksProg, jacob1, mniip, LBPHacker.

Its contributors on GitHub: simtr, jacob1, LBPHacker, jacksonmj, Pilihp64, savask, mniip, NoH, triclops200,
SuperDoxin, zc00gii, krawthekrow, wolfy1339, QuanTech0, catsoften, Catelite, antb, moonheart08, cracker1000,
jm211-tpt, Huulivoide, ntoskrnl11, me4502, Triheron, mmbob, suve, C7C8, boxmein, ief015, jbot-42, tridiaq,
SebastianMestre, nixls, iczero, yareky, CapacitorSet, ssccsscc, BlueSyncLine, Mailaender, kroq-gar78, nunom27,
nucular, jombo23, Trizlet, gamax92, Rebmiami, Ristovski, Novocain1, VelocityRa, Mdkar, orbitcowboy, Lanseum, JasonS05,
TropicalBastos, Bowserinator, T307-coder, trofi, ageofadz, RobertBScott, SilentSpud, RCAProduction, ProjectHSI,
graham-4096, Onestay42, Not-Super-Nova, Spuriosity1, The4codeblocks, Vgr255, jebbyk, avevad, cppxor2arr, dxgldotorg,
grufkork, thatsprettygood, rfht, china-richway2, yangbowen, dreness, andrewrk, super7ramp, Caeleron, CanGonenc,
ChromicQuanta, ClayStan404, connor-create, Departing, AMDmi3, EchoHowardLam, BigWolfy1339, jj-marr, Jakav-N, meyer9,
um3k, Ksawi999, Maticzpl, Mrprocom, handicraftsman, n1kolasM, NoComplaintsEver.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/PowderToy/PowderGalleryCommand.cs`](PowderGalleryCommand.cs)
- [`Content.Server/_WG/PowderToy/PowderGallerySystem.cs`](PowderGallerySystem.cs)
- [`Content.Server/_WG/PowderToy/ServerDbManager.PowderToy.cs`](ServerDbManager.PowderToy.cs)

### Shared

- [`Content.Shared/_WG/PowderToy/PowderGalleryCVars.cs`](../../../Content.Shared/_WG/PowderToy/PowderGalleryCVars.cs)
- [`Content.Shared/_WG/PowderToy/PowderGalleryMessages.cs`](../../../Content.Shared/_WG/PowderToy/PowderGalleryMessages.cs)
- [`Content.Shared/_WG/PowderToy/PowderGalleryRules.cs`](../../../Content.Shared/_WG/PowderToy/PowderGalleryRules.cs)

### Client

- [`Content.Client/_WG/PowderToy/Engine/Elements/Acel.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Acel.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Acid.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Acid.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Amtr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Amtr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Anar.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Anar.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Aray.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Aray.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bang.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bang.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Base.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Base.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bcln.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bcln.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bcol.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bcol.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bgla.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bgla.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bhol.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bhol.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bizr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bizr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bizrg.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bizrg.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bizrs.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bizrs.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bmtl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bmtl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bomb.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bomb.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Boyl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Boyl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bray.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bray.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Brck.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Brck.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Brec.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Brec.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Brmt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Brmt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Btry.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Btry.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Bvbr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Bvbr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/C5.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/C5.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Caus.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Caus.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Cbnw.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Cbnw.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Cflm.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Cflm.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Clne.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Clne.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Clst.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Clst.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Cnct.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Cnct.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Co2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Co2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Coal.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Coal.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Conv.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Conv.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Cray.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Cray.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Crmc.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Crmc.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dcel.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dcel.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Desl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Desl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dest.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dest.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Deut.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Deut.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dlay.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dlay.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dmg.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dmg.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dmnd.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dmnd.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dray.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dray.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dric.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dric.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dstw.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dstw.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dtec.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dtec.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dust.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dust.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Dyst.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Dyst.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/E116.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/E116.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Elec.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Elec.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Embr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Embr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Emp.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Emp.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Etrd.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Etrd.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Exot.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Exot.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Figh.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Figh.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Filt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Filt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Fire.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Fire.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Firw.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Firw.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Fog.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Fog.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Fray.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Fray.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Frme.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Frme.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Frzw.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Frzw.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Frzz.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Frzz.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Fsep.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Fsep.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Fuse.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Fuse.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Fwrk.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Fwrk.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Gas.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Gas.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Gbmb.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Gbmb.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Gel.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Gel.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Glas.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Glas.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Glow.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Glow.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Gold.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Gold.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Goo.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Goo.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Gpmp.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Gpmp.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Grav.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Grav.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Grvt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Grvt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Gunp.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Gunp.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/H2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/H2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Heac.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Heac.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Hswc.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Hswc.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Icei.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Icei.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ignt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ignt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Insl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Insl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Inst.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Inst.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Invis.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Invis.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Inwr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Inwr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Iron.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Iron.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Isoz.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Isoz.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Iszs.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Iszs.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lava.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lava.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lcry.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lcry.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ldtc.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ldtc.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Life.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Life.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ligh.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ligh.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lith.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lith.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lntg.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lntg.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lo2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lo2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lolz.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lolz.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Love.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Love.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lrbd.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lrbd.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Lsns.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Lsns.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Merc.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Merc.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Metl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Metl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Mort.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Mort.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Mwax.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Mwax.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Nbhl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Nbhl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Nble.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Nble.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Neut.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Neut.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Nice.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Nice.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Nitr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Nitr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/None.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/None.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Nscn.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Nscn.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ntct.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ntct.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Nwhl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Nwhl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/O2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/O2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Oil.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Oil.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pbcn.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pbcn.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pcln.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pcln.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Phot.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Phot.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pipe.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pipe.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Plex.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Plex.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Plnt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Plnt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Plsm.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Plsm.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Plut.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Plut.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Polo.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Polo.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ppip.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ppip.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pqrt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pqrt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Prot.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Prot.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Prti.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Prti.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Prto.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Prto.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pscn.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pscn.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Psns.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Psns.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pste.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pste.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pstn.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pstn.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Psts.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Psts.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ptct.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ptct.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ptnm.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ptnm.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pump.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pump.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Pvod.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Pvod.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Qrtz.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Qrtz.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rbdm.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rbdm.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rfgl.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rfgl.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rfrg.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rfrg.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rime.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rime.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rock.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rock.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rpel.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rpel.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rsss.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rsss.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Rsst.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Rsst.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Salt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Salt.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Sand.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Sand.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Sawd.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Sawd.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Seed.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Seed.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Shld1.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Shld1.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Shld2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Shld2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Shld3.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Shld3.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Shld4.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Shld4.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Sing.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Sing.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Slcn.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Slcn.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Sltw.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Sltw.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Smke.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Smke.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Snow.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Snow.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Soap.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Soap.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Spawn.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Spawn.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Spawn2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Spawn2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Spng.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Spng.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Sprk.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Sprk.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Stkm.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Stkm.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Stkm2.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Stkm2.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Stne.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Stne.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Stor.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Stor.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Swch.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Swch.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Tesc.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Tesc.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Thdr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Thdr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Thrm.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Thrm.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Tron.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Tron.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Tsns.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Tsns.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Ttan.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Ttan.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Tung.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Tung.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Uran.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Uran.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Vibr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Vibr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Vine.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Vine.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Virs.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Virs.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Void.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Void.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/VoidElement.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/VoidElement.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Vrsg.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Vrsg.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Vrss.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Vrss.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Vsns.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Vsns.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Warp.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Warp.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Watr.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Watr.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Wax.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Wax.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Whol.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Whol.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Wifi.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Wifi.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Wire.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Wire.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Wood.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Wood.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Wtrv.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Wtrv.cs)
- [`Content.Client/_WG/PowderToy/Engine/Elements/Yest.cs`](../../../Content.Client/_WG/PowderToy/Engine/Elements/Yest.cs)
- [`Content.Client/_WG/PowderToy/Engine/LICENSE.txt`](../../../Content.Client/_WG/PowderToy/Engine/LICENSE.txt)
- [`Content.Client/_WG/PowderToy/Engine/PowderAir.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderAir.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderConfig.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderConfig.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderElement.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderElement.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderElements.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderElements.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderElements.Legacy.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderElements.Legacy.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderElements.Table.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderElements.Table.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderGravity.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderGravity.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderLines.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderLines.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderMath.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderMath.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderRandom.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderRandom.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderRenderer.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderRenderer.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderRenderer.Effects.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderRenderer.Effects.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSave.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSave.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderScenes.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderScenes.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.Copy.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.Copy.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.Core.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.Core.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.Editing.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.Editing.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.Pools.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.Pools.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.Reflection.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.Reflection.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderSimulation.Update.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderSimulation.Update.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderTables.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderTables.cs)
- [`Content.Client/_WG/PowderToy/Engine/PowderTypes.cs`](../../../Content.Client/_WG/PowderToy/Engine/PowderTypes.cs)
- [`Content.Client/_WG/PowderToy/Engine/Pt.cs`](../../../Content.Client/_WG/PowderToy/Engine/Pt.cs)
- [`Content.Client/_WG/PowderToy/PowderGallerySystem.cs`](../../../Content.Client/_WG/PowderToy/PowderGallerySystem.cs)
- [`Content.Client/_WG/PowderToy/PowderGalleryWindow.cs`](../../../Content.Client/_WG/PowderToy/PowderGalleryWindow.cs)
- [`Content.Client/_WG/PowderToy/PowderShareWindow.cs`](../../../Content.Client/_WG/PowderToy/PowderShareWindow.cs)
- [`Content.Client/_WG/PowderToy/PowderToyBrush.cs`](../../../Content.Client/_WG/PowderToy/PowderToyBrush.cs)
- [`Content.Client/_WG/PowderToy/PowderToyCatalog.cs`](../../../Content.Client/_WG/PowderToy/PowderToyCatalog.cs)
- [`Content.Client/_WG/PowderToy/PowderToyCommands.cs`](../../../Content.Client/_WG/PowderToy/PowderToyCommands.cs)
- [`Content.Client/_WG/PowderToy/PowderToyControls.cs`](../../../Content.Client/_WG/PowderToy/PowderToyControls.cs)
- [`Content.Client/_WG/PowderToy/PowderToyScreen.cs`](../../../Content.Client/_WG/PowderToy/PowderToyScreen.cs)
- [`Content.Client/_WG/PowderToy/PowderToySession.cs`](../../../Content.Client/_WG/PowderToy/PowderToySession.cs)
- [`Content.Client/_WG/PowderToy/PowderToySession.Saves.cs`](../../../Content.Client/_WG/PowderToy/PowderToySession.Saves.cs)
- [`Content.Client/_WG/PowderToy/PowderToySession.Thumbnails.cs`](../../../Content.Client/_WG/PowderToy/PowderToySession.Thumbnails.cs)
- [`Content.Client/_WG/PowderToy/PowderToyUIController.cs`](../../../Content.Client/_WG/PowderToy/PowderToyUIController.cs)
- [`Content.Client/_WG/PowderToy/PowderToyWindow.cs`](../../../Content.Client/_WG/PowderToy/PowderToyWindow.cs)
- [`Content.Client/_WG/PowderToy/PowderToyWindow.Menus.cs`](../../../Content.Client/_WG/PowderToy/PowderToyWindow.Menus.cs)
- [`Content.Client/_WG/PowderToy/PowderToyWindow.Palette.cs`](../../../Content.Client/_WG/PowderToy/PowderToyWindow.Palette.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/PowderToy/PowderGalleryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PowderToy/PowderGalleryTest.cs)

### Unit tests

- [`Content.Tests/_WG/PowderToy/PowderShortcutTest.cs`](../../../Content.Tests/_WG/PowderToy/PowderShortcutTest.cs)
- [`Content.Tests/_WG/PowderToy/PowderSimulationTest.cs`](../../../Content.Tests/_WG/PowderToy/PowderSimulationTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/PowderToy/game.yml`](../../../Resources/Prototypes/_WG/PowderToy/game.yml)

### Localization

- [`Resources/Locale/en-US/_WG/PowderToy/elements.ftl`](../../../Resources/Locale/en-US/_WG/PowderToy/elements.ftl)
- [`Resources/Locale/en-US/_WG/PowderToy/gallery.ftl`](../../../Resources/Locale/en-US/_WG/PowderToy/gallery.ftl)
- [`Resources/Locale/en-US/_WG/PowderToy/powder-toy.ftl`](../../../Resources/Locale/en-US/_WG/PowderToy/powder-toy.ftl)

## Non-modular edits

- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - creations in the shared gallery
  - each player's +1s
  - each creation once, and one +1 from a player, which goes with the creation
  - the shared gallery
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): creations shared to and removed from the gallery
- [`LEGAL.md`](../../../LEGAL.md): credit The Powder Toy's licence
- [`Resources/clientCommandPerms.yml`](../../../Resources/clientCommandPerms.yml): players open the game from the Gamehub, so its commands are for admins

<!-- WOLFGATE-GENERATED END -->
