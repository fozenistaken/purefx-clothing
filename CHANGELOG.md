# Changelog

The form follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [0.3.3] - 2026-12-31

### Fixed

- The stores no longer sell the game's checkered placeholder colours. 98 pieces of the game's own clothing mix them in, some
  in 15 of 16 colours; the real colours stay, a piece starts on its first real one, and a piece with nothing else is left
  out. An admin can still show one. To get pictures without the checks, delete `pictures\m\base` and `pictures\f\base`
  and run Item pictures again.
- The skin in a top's opening meets the cloth. Along necklines and lapels it was pressed in by up to 3 cm, which left a dark
  gap or a ragged edge, most of all seen from above. All arms are made again on the next Fit; numbers stay the same.
- Skin no longer comes through the shoulders and shoulder blades of closed tops when the hands are up. The fit looked at
  standing, walking and running only; it now looks at hands up too, for men and women.
- Off-the-shoulder dresses keep smooth shoulders. Where bare skin crosses from the back to the upper arm, some corners were
  pressed in and left dents.
- Mesh, lace and sheer tops show skin behind the cloth. The fit took see-through cloth for solid, so a mesh top could get an
  arm without a chest. It now reads the textures of such tops, the game's own included; the game data is read again once.
- Women's tops no longer get an arm without the chest their neckline shows. Many of the game's tops close the opening with a
  hidden sheet of cloth behind the skin, and that sheet hid the missing chest from the choice of the arm.
- A woman's fitted body no longer sticks out through closed jackets and hoodies where the chest lay more than 2.5 cm outside
  the cloth. A few of the game's tops still show some.
- With no undershirt picked, an open women's top shows the whole body in its opening, as men's tops do since 0.3.2.
- Fitted arms, arms without hands, gloves and repaired pieces carry the right triangle count. It was the count from before
  the cut, so the game was told to draw past the end of the list. Run Fit, Gloves and Export again to replace them.
- Fitting one top again before the first Export no longer swaps the arm numbers of other tops.
- Skin no longer comes through a sleeve when the upper arm twists, in a stumble or a fall. Fitted arms had skin all the way up
  inside the sleeve; they now end 3 cm inside it, as the game's own arms do. The next Fit exports all arms again; numbers
  stay the same.
- The arm fills a loose short sleeve. It was made thin right behind the hem, so from below the sleeve looked empty.
- Skin no longer comes through jackets and shirts at the armpits when the arms go up or forward.

## [0.3.2] - 2026-12-27

### Fixed

- Item pictures also takes pictures of the gloves the Gloves step made, and Export adds them to the menu. Before, every
  glove in the menu had no picture.
- Hair pictures show the hair. Most of the game's hairs, and some masks with hair or fur, had solid slabs over the head
  and face, because a coarse shell around the hair was drawn as if it were hair. The 3D view had the same fault.
- Pictures of tops with the hood up, or with a mask built in, show the mannequin's head instead of an empty hood.
- Pictures of tops narrower than the mannequin no longer show light patches of its chest beside the sleeves.
- With no undershirt picked, an open men's top shows the whole body in its opening. Before, it wore the arms made for a
  T-shirt, with the upper arms torn off and nothing where the chest should be. Open jackets show the belly too.
- The collar of a men's button-up is smooth at the back. It was pressed into the neck and came out crumpled.
- Under vests and other men's tops without sleeves, the shirt's sleeves reach into the armhole whole. They had a torn edge
  at the armpit, and the shirt showed over the vest's back.
- All of a men's project's shirts and arms are made again on the next Fit. Numbers stay the same.

## [0.3.1] - 2026-12-23

### Fixed

- Projects stay apart. A project can't be switched, renamed or given another output folder while a run is going, and a
  check that waits for your yes on the Export page no longer follows you into another project, where Export anyway
  shipped old clothing with the first project's number changes.
- Export along the way goes on after Export anyway. Before, the first export that waited for your yes ended the run, and
  the tops of later batches stayed hidden. After Cancel, Continue checks the export again.
- An export that fails after Export anyway is checked again the next time, instead of shipping the old copy.
- Renaming a project only in upper or lower case no longer deletes its settings.
- Settings and Library changes survive a power cut while they are saved. A file that can't be read is kept as `.bad` and
  PureFX says so, instead of starting over without a word.
- Picking another output folder reads that folder's Library first, so its changes are no longer overwritten.
- When PureFX crashes or is ended in Task Manager, the running step ends too.
- Stopping Item pictures in the women's half keeps the women's pictures and items of the run before.
- Only these tops with men's tops only no longer fits every women's top, and the other way round. A project for women's
  clothing only gets its gloves.
- Analyse says so when it could not list your clothing, and Export when it could not make the menu pictures. Notes about
  gloves that were left out no longer get lost in long runs.
- Packs with the older `__resource.lua` are exported without Optimise too. A folder that is not one resource stops the
  export with its name; it was left out without a word.
- The server folder no longer keeps models, textures and `_part` resources of earlier exports.
- An output folder on a network share works. PureFX dropped one of the two backslashes at its start and wrote to a folder
  on the current drive.
- An update no longer restarts PureFX in the middle of a run that started while it was downloading, two quick clicks on
  Run everything no longer leave a run that never ends, and closing PureFX while paused no longer blocks the pictures the
  Library makes after the next start.
- ESX with ox_inventory: clothes, haircuts and tattoos can't be bought by bank without the money any more. Older ESX
  versions no longer take the money without giving the clothes.
- New characters no longer get stuck in the character creator when the first outfit is turned off or already taken. The
  creator keeps an unfinished face after a reconnect, and the first outfit is offered again when it could not open.
- Logging out or restarting the script with the creator or a menu open no longer leaves players frozen or in a private
  world of their own.
- Opening a job changing room no longer changes the arms, hands or undershirt of the uniform. Saved uniforms and outfits
  no longer show invisible arms after the clothes were fitted again.
- When clothing moves to new numbers, job uniforms, personal outfits and imported old clothes that wait move too. A
  server where such a move already ran gets one line in the console: outfits that look wrong have to be saved again.
- Clothes taken off just before a crash are no longer lost when the pockets are full or the inventory loads slowly.
- Imported old clothes go on at login for women too, wait for the inventory, and survive an interrupted import.
- Stores, changing rooms, the clothing screen and the inventory view no longer open over the creator or a shop, and
  opening and closing the inventory quickly no longer leaves players frozen.
- Every haircut is charged. A cancelled change at the barber, surgeon or tattoo shop no longer comes back on the next
  visit.
- A ped that loads slowly no longer appears after another one was picked, cancelling right after a change of parents
  brings the own face back, and tattoos stay when another script saves and restores the appearance.
- The permission `/pedmenu` gives ends after its minutes and at logout.
- Two pieces moved to the same slot no longer end up on one number when you export again without Optimise, and a number
  players already have is never given to another piece.
- Optimise starts from an empty result, so pieces you took out of a pack no longer stay in it. It refuses an output
  folder that is, holds or links to one of your packs.
- Packs split into `_part2`, `_part3` and so on keep all their files with Combine packs off, and Add packs lists every
  part.
- The same pack added twice no longer shifts the numbers of the packs after it.
- A broken alternates or first-person file in a pack is reported and left out instead of stopping Optimise or Add packs.
- Read-only packs can be optimised and exported more than once.
- Add clothing: a pack made by another PureFX project is really added, and anything left out is listed as skipped. File
  names inside an `.rpf` can no longer write outside the work folder.
- On a Turkish Windows, files with upper-case names are no longer skipped.
- Optimise and Export that were stopped at any moment continue to the same result as a run that was not stopped.
- Torsos shaped in the Library keep their number and shape in every later fit. The next fit could give the number to
  another arm or leave the arms empty. One shaped before the first export gets its number at the next fit.
- Undershirts made by an older PureFX are made again after an update, and tucking a shirt in or out changes shirts
  that were already fitted. The first fit after this update checks every shirt once, so it takes longer than usual.
- A clothing pack updated in place is noticed: its changed tops and torsos are fitted again, the others are not.
- When an arm can't be scored, the top is flagged and its arm is picked again at the next fit, instead of keeping a
  worse one for good. A power cut while arms are scored no longer makes every later fit stop with an error.
- A fit step that crashes starts again once. One crash could leave a top out of the export or end the whole fit.
- Women's bodies are fitted again when another body is chosen for the top.
- Tops removed from your packs, and old warnings, no longer stay in the results when only some tops are fitted again.
- Undershirts under tops with repaired movement are cut for the repaired top.
- A changed `armVChest` takes effect on tops that were already fitted.
- The fit's progress bar and time left are right when some tops need no undershirt.

### Changed

- The `isOpen` export also returns `'creator'` while the character creator or a barber, surgeon or tattoo shop is open.

## [0.3.0] - 2026-12-12

### Added

- Export along the way: with the fit on, Run all fits the game's tops first and exports a working server, then fits,
  pictures and exports every 50 of your own tops (Settings: Export along the way, Tops per export). Tops of later
  batches stay hidden in game until their batch is fitted.
- Demo site: the character creator, barber, plastic surgeon, tattoo parlour, outfits and Hide hair.

### Fixed

- Closed tops (sweaters, jackets, hoodies) no longer show skin specks at the armpits and shoulders. Each top gets an
  arm with only the hands and wrists fitted to it, plus one that keeps the neck and chest for tops open at the front,
  and the fit wears it when it is about as good as the arm with more skin.
- Thin arms stay inside the sleeves with the arms down and while jumping, and sleeve hems show no gap where the arm is
  seen through them. A new full-body thin arm serves closed tops that lift.
- Undershirts stay under jackets made on a slimmer chest instead of coming through their front. Tops open only a
  little way down the front get a T-shirt only.
- Tops open at the armpits but closed at the hips (track jackets) cut the undershirt at their hem, so it no longer
  hangs out under the band.
- Progress bars no longer sit at 99 % while thin arms, arm scoring, torso exports and Export's last steps run.
- Export's check no longer lists arms and undershirts that no top wears any more as pieces players own, and no longer
  waits for a yes for them.
- Men's T-shirts: white again, without the dark band at the neck. They are made from the Valentines tee, the same
  model as base top 0 but without its palette colouring.
- Undershirts keep their shape where the top leaves them room: they no longer sink 1 to 2.5 cm at the chest and
  stomach under open jackets and V tops, where the body showed through.
- Run all leaves nothing half done. It answers what Analyse is sure of (wrong slots, duplicates, empty pieces, shorts
  without legs, job clothing) with its suggestion before the export, and says how many pieces still wait in Problems.
  It is a setting, on by default; Undo in Problems takes an answer back. Before, every finding shipped unanswered.
- Run all runs Gloves in a new project too. It used to leave the step out until the shirts it fits into existed.
- Analyse finds hats made as clothing in a body slot, and vests in the bags slot. Earrings parked there on purpose stay.
- Item pictures: clothing has its real colours again. Since 0.2.0 almost every game piece and some pack pieces were
  drawn in the hair browns, because every ped shader declares the hair palette slot. Hair pictures are unchanged.
- Clothing store: the chosen category keeps its pill after switching between Head, Body, Hands, Legs and Feet; its
  name no longer shows dark on the dark panel.

## [0.2.0] - 2026-12-05

### Added

- App: Pause and Continue for long runs. A stopped, crashed or closed run continues where it stopped, the PC stays
  awake while a step runs, and a run pauses by itself while GTA V, FiveM or another full-screen program is open
  (Settings).
- Engine: optimise, classify, gloves and apply continue after a crash without redoing finished work, and can pause.
- WHIP in the app's framework, inventory and creator choices, and ox_core as a framework.
- PureFX's own character creator: up to three parents, the 20 face features with a face chart, hair with fades,
  the 12 overlays, XML and JSON import and export. A new character's draft is kept, so a drop never loses a face.
  Steps can be turned off; a private routing bucket, invincibility and a hidden radar while it is open are options.
- `/pedmenu`: staff, or the jobs and groups the config allows, can pick a ped model.
- Barbers and plastic surgeons with baskets that are never charged twice, and tattoo parlours from the game's own
  tattoo list, priced per tattoo. Export writes `tattoos.json` from your own game files.
- Personal outfits in illenium's `player_outfits` table, with share codes, an Outfits panel and `/outfits`; job
  bosses keep uniforms for their changing rooms.
- Stores, shops and changing rooms open by ox_target, qb-target or the radial menu.
- `importlooks`: converts qb-clothing and esx_skin looks (with a backup and undo), adds illenium's stores, shops and
  changing rooms as PureFX places, and turns illenium clothes into PureFX items, once per character.
- PureFX answers illenium-appearance, fivem-appearance, qb-clothing and skinchanger calls when those are not running.
- Hide hair button in the inventory and the clothing screen.

### Fixed

- Inventory: clothing keeps its picture after a move and in a glovebox, stash or on the ground; the slot columns
  beside the character are even.
- Inventory on WHIP: the vehicle key shows its picture; clothes go into the pockets after the hotbar; Ignition is
  the first tab and switching tabs moves nothing; no blur or tint behind the inventory.
- Opening the inventory while wearing clothing could crash FiveM.
- Quick clicks in the clothing screen no longer hit the server's rate limit.
- A top without fit data no longer keeps the arms of the top before it.
- Hair pictures show a natural brown instead of green and yellow, for the game's hair and for packs' hair.
- Merged and added packs keep hats' hair cut and heels' lift.
- Re-encoded block textures store the stride GTA V and CodeWalker expect.
- Optimise's percent only goes up.
- The tattoo parlour keeps hair fades and other decorations it does not sell.

### Changed

- Optimise caps textures at 2048 and uses balanced compression by default. DXT5 and DXT3 textures that use no alpha
  become DXT1 without loss.
- Fit runs about twice as fast with the same results.
- The inventory camera costs about a quarter of what it did while still.
- One icon family for every in-game page and the app.
- Creator and barber, Details: every detail is one row with its style, strength and colour, grouped into face and
  body hair, makeup and skin, instead of a tab per detail.

## [0.1.1] - 2026-12-04

### Added

- Problems can repair clothing that does not move with the body.
- Men's tops: custom torsos already in your packs are found and tried, as they are for women's tops.

### Fixed

- In-game script: only clothing that the server made and recorded can be worn. On qb-inventory, players could change
  an item's data themselves.
- Torso editor: hands and other skin far in front of a top are no longer marked yellow.
- Inventory: item pictures stay visible on a selected slot.

### Changed

- The Discord link is https://discord.purefx.dev.
- Updated SkiaSharp to 4.159.0, BCnEncoder.Net to 2.3.0, tao to 0.37.3, wry to 0.57.4 and rfd to 0.18.0.

## [0.1.0] - 2026-12-03

First public version.
