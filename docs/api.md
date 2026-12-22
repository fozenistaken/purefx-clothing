# purefx_wardrobe API, version 1

For other scripts and for the in-game admin panel. The calls are the same on Qbox, QBCore, ESX, ox_core and WHIP, and with every
supported inventory.

```lua
local clothing = exports.purefx_wardrobe
if clothing:apiVersion() ~= 1 then error('this script was written for version 1') end
```

**Version rule:** within version 1 calls, fields and events are only added. If one has to change or go, the number goes up.

## Basics

### A piece

You point at a piece in one of two ways:

| Form | Example |
|---|---|
| by category | `{ g = 'm', cat = 'tops', coll = 'my_pack', li = 5, tex = 0 }` |
| by key | `{ key = 'm:my_pack:11:5', tex = 0 }` |

- `g`: `'m'` or `'f'`, the ped model.
- `cat`: a category from `getCategories()`.
- `coll`: the collection; `''` is the game itself (`base` in a key).
- `li`: the number in the collection, from 0. `tex`: the colour, from 0.
- `shirt` (`'auto'`, `'tee'`, `'bu'`, `'crop'`, `'none'`) and `shirtTex` (0 or 1) may be added for tops. `'crop'` (crop top) is for
  women; a top that does not have the asked undershirt shows none.
- The number in a key is the component, or `p0` to `p7` for props. The key of undershirts and arms is not a piece.

An **item** a player owns is a piece with a `uid`. Two items never have the same `uid`.

The script keeps a record of every item it makes (table `purefx_made`). An item can be worn only if its `uid` and its `stamp` are
on record, and the record says what is worn: what another script or a client writes into the item does not count. The `uid`
stays; the `stamp` is new each time the piece comes off, so a copy of it is worthless.

### Answers

A call that changes something answers `true` (or the thing it made), or `false` and a reason:

| Reason | Meaning |
|---|---|
| `not_now` | the script is not open yet (saved clothes are being moved to new numbers), or the player who asked is down |
| `not_allowed` | `by` is a player who is not an admin |
| `player` | no such player, or no character is loaded |
| `piece` | no such piece, it is hidden, or the player does not have it |
| `value`, `id`, `category` | a value is not valid |
| `full` | no room in the pockets |
| `cancelled` | a handler stopped it (see Events) |
| `busy` | the player is in the middle of another change |
| `model` | the piece is for the other ped model |
| `fake` | the item is not on record, or a newer one with this `uid` exists |
| `copy` | the piece with this `uid` is worn by someone; this copy was removed |
| `unsupported` | this inventory has no such call |
| `failed` | anything else |

A call that reads answers the data, or `nil`. What it answers is a copy; changing it changes nothing.

### Permissions

- Every check runs on the server.
- A **server script** is trusted. If it acts for a player, it adds `{ by = source }` as the last parameter. The call then
  works only if that player is an admin: they have the permission `Config.AdminAce` (`purefx.admin`). Give it with
  `add_ace group.admin purefx.admin allow` in `server.cfg`; on WHIP it is the WHIP permission `purefx_wardrobe_admin`, given in
  `/whip`, and full admins have it.
- Calls about a player (`src`) may add `char` to the last parameter: `{ by = source, char = 'ABC123' }`. Then nothing
  happens if that server id now belongs to another character.
  The admin panel always sends it. A script that calls with a server id alone must make sure itself that the id still
  belongs to the player it means.
- A **client** can only ask. Nothing it sends is taken as true.
- Calls marked **logged** are written to the log with who, what and when: `Name (character)` or `script <resource>`. Every
  call in which an admin (`by`) changes another player is logged too, and so is the free menu command. The log line has
  `target = { name, char }` and for `give` and `take` `note = { key, tex, label }`.

## Server: read

| Call | Answer |
|---|---|
| `apiVersion()` | `1` |
| `getPlayers()` | characters online: list of `{ src, name, char, g }` |
| `getWorn(src)` | what the player wears: `{ top = item, shoes = item, ... }` |
| `getClothes(src)` | clothing in the pockets: list of `{ slot, piece = item }` |
| `getPiece(piece)` | `key, g, cat, slot, coll, li, tex, label, pack, picture, job, hidden, notForSale, removed, price, colours, changes` |
| `getPrice(piece)` | price of that colour, with sales |
| `getPrices()` | the prices set in game, `{ [price key] = price }`, without sales |
| `getSlots()`, `getCategories()` | the worn slots and the categories |
| `getStores(all)`, `getRooms(all)`, `getBarbers(all)`, `getSurgeons(all)`, `getTattoos(all)` | lists with `id, coords, radius, label` (rooms also `job, minGrade, onDutyOnly`; barbers, surgeons and tattoo parlours also their own `prices`); `changed` on places changed or made in game. With `all = true` also the removed ones from `config.lua`, with `removed` |
| `getChanges()` | all live changes of pieces, by key |
| `getSales()` | `{ [category or 'all'] = { percent, ends } }`; `ends` is a Unix time, or missing |
| `getSettings()` | the settings below with their values |
| `getLog(before, most)` | the newest changes first: `id, at, who, what, detail`; at most 200, `before` = an `id` for the next page |
| `getShopServices()` | `{ barber = { services = { { key, price } }, blip }, surgeon = ... }`: the services in order with the prices of `config.lua` |
| `getStatus()` | `version`, `bridges`, `open`, `why` (only while closed, see below), `moves = { files, done, id, detail }` (the moves to new numbers after an export) |

| `why` | The script is closed because |
|---|---|
| `starting` | it is still starting |
| `move_players` | clothes must move to new numbers and players have been on: restart the whole server |
| `move_again` | the clothes moved; the inventory must read them: restart the whole server once more |
| `move_list` | `data\migrations\index.json` cannot be read |
| `move_file` | one move could not be done: `moves.id` is its file, `moves.detail` the reason in English. Nothing of it was changed |
| `move_failed` | something else went wrong; `moves.detail` has it |

`colours` holds only colours with something set: `{ ['2'] = { price, hidden } }`. How many colours a piece has is known
only in the game: ask the client's `getPiece`.

## Server: players and their clothes

| Call | What |
|---|---|
| `wear(src, slot, opts)` | puts on the item in this pocket slot (the `slot` of `getClothes`) |
| `takeOff(src, slot, opts)` | takes off one worn slot (`'top'`, or its number) |
| `takeOffAll(src, opts)` | takes everything off; what a handler keeps on stays on |
| `give(src, piece, wear, opts)` | makes a new item; `wear = true` puts it on. Answers its `uid`. Job pieces are allowed. **Logged** |
| `take(src, uid, opts)` | removes this item, worn or in the pockets, for good. Answers the item. **Logged** |

## Server: open a screen for a player

| Call | What |
|---|---|
| `openStore(src, minutes, opts)` | the store, anywhere; buying works for `minutes` (1 to 240, 15 if left out) |
| `openRoom(src, minutes, opts)` | the changing room of the player's job, anywhere, for `minutes` |
| `openScreen(src, opts)` | the player's own clothes |
| `openInventory(src, opts)` | the inventory (not on WHIP, and not without an inventory) |

`true` means the player was asked to open it. A player who is busy, in a car or has no freemode ped may not see it.

## Server: prices and pieces, live

These work at once, for everyone, and stay after a restart. They win over the data from the PureFX app. After a new
export they follow a piece to its new number.

| Call | What |
|---|---|
| `setPrice(piece, price, opts)` | with `tex`: that colour; without: the whole piece; `{ g, category = 'tops' }`: a category. `nil` takes the price back. **Logged** |
| `setPrices(keys, price, opts)` | many at once, up to 10000. A key is `m\|collection\|jbib\|5`, `m\|collection\|jbib\|5\|2` or `cat\|m\|tops`. **Logged** |
| `setSale(category, percent, hours, opts)` | a discount of 1 to 100 percent on a category or `'all'`, for `hours` (up to 2160) or until it is ended with `nil`. If two fit, the larger counts. **Logged** |
| `setPiece(piece, changes, opts)` | changes only the fields you give. **Logged** |
| `resetPiece(piece, opts)` | back to what the app says. **Logged** |
| `setPieces(list, changes, opts)`, `resetPieces(list, opts)` | the same for up to 500 pieces, all or none. One save, one message to the players, one log line. Use it instead of many single calls. **Logged** |

Fields of `setPiece`:

| Field | Value |
|---|---|
| `hidden` | `true`: gone everywhere: stores, first outfit, changing rooms, the admins' free menu. `false`: shown, also when the app hid it. Clothes players own stay theirs. |
| `notForSale` | `true`: out of the stores and the first outfit only. It stays in changing rooms and the admins' free menu. |
| `job` | a job group (`Config.JobGroups`), or `false`: no job piece |
| `label` | up to 60 characters, or `false`: the normal name |
| `description` | up to 200 characters, or `false` |
| `weight` | grams, 0 to 50000, or `false` |
| `colours` | `{ ['2'] = { hidden = true } }` |

`label`, `description` and `weight` count for items made from then on. A piece that an export removed cannot be shown.

**New clothing models are not a live change.** They need an export from the app and a server restart, because the game
loads models only then.

## Server: stores, changing rooms, settings

| Call | What |
|---|---|
| `setStore(id, data, opts)` | `id = nil` makes a new one and answers its `id`; with an `id` it changes that one. **Logged** |
| `removeStore(id, opts)` | also for stores from `config.lua`. **Logged** |
| `resetStore(id, opts)` | a store from `config.lua` as the file has it. **Logged** |
| `setRoom`, `removeRoom`, `resetRoom` | the same for changing rooms. **Logged** |
| `setBarber`, `removeBarber`, `resetBarber`, `setSurgeon`, `removeSurgeon`, `resetSurgeon`, `setTattoo`, `removeTattoo`, `resetTattoo` | the same for barbers, surgeons and tattoo parlours (prices `percent`, the share of the game price, and `remove`). `data.prices` = `{ [service] = price }` (0 to 10000000) for this place; a service left out costs what `config.lua` says. **Logged** |
| `registerStore(name, data)`, `unregisterStore(name)` | a store of your script. It is not saved and goes when your script stops. Start it again when `purefx_wardrobe` restarts. |
| `registerRoom(name, data)`, `unregisterRoom(name)` | the same for changing rooms |
| `registerBarber`, `unregisterBarber`, `registerSurgeon`, `unregisterSurgeon`, `registerTattoo`, `unregisterTattoo` | the same for barbers, surgeons and tattoo parlours |
| `registerKnown(viewer, target)`, `unregisterKnown(viewer, target)` | `viewer` sees the name of `target` in the give list, also when the list shows only server ids. See below |
| `setSetting(name, value, opts)`, `resetSetting(name, opts)` | see below. **Logged** |

`data`: `coords` (a vector3 or `{ x, y, z }`), `radius` (1 to 10, 3 if left out), `label` (up to 40 characters). A store
may have `blip`: `false` for no map marker, or an own look. A room needs `job`, and may have `minGrade`, `onDutyOnly` and
`blip`; without `blip` it is not on the map, and with it only players with that job see it.

A look is `{ sprite = 73, colour = 47, scale = 0.7 }`: sprite 1 to 1000, colour 0 to 85, scale 0.3 to 2. Numbers:
https://docs.fivem.net/docs/game-references/blips/

**Who knows whom.** `viewer` and `target` are a server id of someone who is on, or a character id (the `char` of
`getPlayers`). It counts for one direction: call it twice if both know each other. It belongs to the characters, so it stays
when they log out and in again. It is not saved and goes when your script stops; call it again when your script or
`purefx_wardrobe` starts. Only server scripts can call it, and no client ever decides which names it gets.

```lua
local clothing = exports.purefx_wardrobe
for _, a in ipairs(familyMembers) do
    for _, b in ipairs(familyMembers) do
        if a ~= b then clothing:registerKnown(a, b) end
    end
end
```

| Setting | Value |
|---|---|
| `starterEnabled` | `true` or `false`: the free first outfit |
| `starterRequired` | list of worn slots, like `{ 'top', 'pants', 'shoes' }` |
| `defaultPrice` | 0 to 10000000 |
| `itemWeight` | grams, 0 to 5000 |
| `blip` | the look of all stores without an own one, or `false` for none |
| `payWith` | `{ 'cash', 'bank' }`, or one of them; the first is picked first |
| `maxBasket` | 1 to 100 |
| `giveShows` | `'id'`: the give list shows server ids, and the names only of people who know each other (`registerKnown`); `'name'`: the names of all. Not on WHIP, which has its own give |
| `maxOwned` | 1 to 1000: most clothes per character when clothes are not items |
| `roomPresets` | ready uniforms: `{ police = { { name, model = 'm', pieces = { top = { collection, number, colour } } } } }`, all jobs at once, up to 30 per job. `undershirt` and `arms` count as slots |
| `categories` | `{ { key = 'hats', label = 'Headwear', cam = 'face', keep = false, off = false }, ... }` in the order of the menu. Only `key` is needed. Categories left out keep their place at the end. `off = true`: in no menu, cannot be bought, and not needed for the first outfit. New categories are not possible: every part of the character has one |
| `jobGroups` | `{ police = { 'police', 'sheriff' } }`, all groups at once |

## Server: events

Use `AddEventHandler`, **never `RegisterNetEvent`**: with it, clients could send the event to your handler.

**Before** (can be stopped with `CancelEvent()`). Decide at once: after a `Wait` or an `await` it is too late.

| Event | Parameters |
|---|---|
| `purefx_wardrobe:before:wear` | `src, item` |
| `purefx_wardrobe:before:takeOff` | `src, item` (also when another piece would take its place) |
| `purefx_wardrobe:before:buy` | `src, { pieces, total, account, wearNow, gift }` |
| `purefx_wardrobe:before:give` | `src, piece` (the call `give`) |
| `purefx_wardrobe:before:shop` | `src, { kind, services, total, account }`: a barber, surgeon or tattoo visit about to be paid |

**After** (it has happened):

| Event | Parameters |
|---|---|
| `purefx_wardrobe:after:wear` | `src, item` |
| `purefx_wardrobe:after:takeOff` | `src, item` |
| `purefx_wardrobe:after:buy` | `src, { pieces, total, account, wearNow, gift }`; `total` is what was paid |
| `purefx_wardrobe:after:give` | `src, item` |
| `purefx_wardrobe:after:shop` | `src, { kind, services, total, account }`; paid and saved |

```lua
AddEventHandler('purefx_wardrobe:before:takeOff', function(src, item)
    if inPrison[src] and item.slot == 'top' then CancelEvent() end
end)
```

A player whose change was stopped sees "That is not possible right now."

## Client

| Call | What |
|---|---|
| `apiVersion()` | `1` |
| `isOpen()` | `'store'`, `'room'`, `'starter'`, `'gift'`, `'screen'`, `'creator'` (also a barber, surgeon or tattoo shop) or `nil` |
| `openStore()` | only if the server says the player is at a store, or a script opened one for them |
| `openRoom()` | only if the server lets the player in |
| `openScreen()`, `openInventory()` | own clothes, inventory |
| `wear(slot)`, `takeOff(slot)` | like a click in the menu |
| `worn()`, `slots()` | what the player wears, the worn slots |
| `redress()` | puts the worn clothes on again, for example after your script changed the ped |
| `getPiece(piece)` | with `colourCount` when it fits the player's model |
| `getPieces(g, cat, ped)` | every piece of a category, also hidden and job pieces: list of `{ key, coll, li, label, price, colours, job, hidden, notForSale, removed }`. `price` is the app's price or `nil`, `colours` a number. `ped` is needed when the player has the other model: any local ped of model `g` |
| `getOption(name)` | what the server owner picked in the app: `'inventory'`, `'clothing'`, `'store'` or `'admin'` (`'window'` or `'sides'`); `nil` for another name |
| `tryOn(piece, ped)` | see Try-on |
| `tryOnCamera(view)` | see Try-on |
| `admin(name, ...)` | runs a server call from this list as this player. The server refuses players who are not admins. `register...` calls are not possible. After the call's parameters `{ char = '...' }` may follow. `getStatus` answers also while the script is closed. One call every 100 ms; `busy` means nothing was done. |

The event `purefx_wardrobe:changed` (client) has `kind, id` and comes after a live change by anyone: `kind` is `piece`,
`store`, `room`, `setting`, `sale` or `price`. Without `id` it was more than one: read them again.

### Try-on

`tryOn` dresses the player's character, with the matching arms and undershirt. It saves nothing, makes no item and takes
none away. Hidden pieces and job pieces can be tried on too.

| Call | What |
|---|---|
| `tryOn(piece)` | the own clothes plus this piece. The next call replaces it |
| `tryOn({ piece, piece, ... })` | the same with up to 20 pieces of one model at once |
| `tryOn(nil)` | the own clothes again |
| `tryOn(piece, ped)` | on a ped of your script, for the other model: the bare body plus this piece. It must be a freemode ped, local (not networked) and no player |
| `tryOn(nil, ped)` | that ped's bare body |

It answers `true`, or `false` and `piece`, `model`, `ped` or `not_now` (a menu of this script or the inventory is open, or no
character is loaded). If the server changes the player's clothes meanwhile, the tried pieces stay on top.

`tryOnCamera(view)` is the camera of the stores. The first call turns it on and the player stands still.

| Field of `view` | What |
|---|---|
| `stand = { x, y, h, now }` | the whole character: its middle at `x`, `y` of the screen (0 to 1), as tall as `h` of the screen (0.1 to 1.5). `now = true`: without a move |
| `category = 'tops'`, `tx` | closer, to that category; `tx` (0 to 1) is where the character stands from left to right, 0.5 if left out |
| `turn` | degrees; the camera goes round, the character stays as it is, so other players see nothing |
| `zoom` | metres, minus is closer |
| `dx`, `dy` | move around the character, in pixels of a drag |
| `ped` | film your ped instead of the player; send it with every call |

`tryOnCamera(nil)` turns it off. Both end by themselves when another menu of this script opens, the character is unloaded, the
ped model changes, or the script that called them stops.

The event `purefx_wardrobe:wornChanged` (client) comes after the worn clothes changed.

The admin panel uses `admin`:

```lua
local ok, why = exports.purefx_wardrobe:admin('setPiece', { key = 'm:my_pack:11:5' }, { hidden = true })
local stores = exports.purefx_wardrobe:admin('getStores')
```

Scripts inside `purefx_wardrobe` use `Bridge.ui.call('admin', name, ...)` on the client and
`Api.call(name, { by = src }, ...)` on the server.

## Older calls that stay

Server `wornOf(src)`, `pushWorn(src)`, `slotOf(name)`, `priceOf(g, cat, coll, li, tex)`; client `useClothing(data, slot)`.

## Tables

| Table | What |
|---|---|
| `purefx_live` | live changes: `kind` (`piece`, `store`, `room`, `setting`, `sale`), `id`, `data` |
| `purefx_audit` | the log |
| `purefx_prices` | prices set in game |

Change them through the calls only. A change made by hand counts after the next restart.

## Other appearance scripts' calls

With `Config.Creator = 'purefx'` and `Config.Compat = true`, PureFX answers the calls other scripts make to
`illenium-appearance`, `fivem-appearance`, `qb-clothing`, `skinchanger` and `esx_skin`, as long as that resource is not
running. Exports are answered by name (`exports['illenium-appearance']:getPedAppearance(ped)` works), so those scripts
need no edits. A script that lists one of them as a `dependency` still needs it removed from its manifest.

| Calls | What PureFX does |
|---|---|
| illenium / fivem-appearance getters (`getPedModel`, `getPedComponents`, `getPedProps`, `getPedHeadBlend`, `getPedFaceFeatures`, `getPedHeadOverlays`, `getPedHair`, `getPedAppearance`, `getPedTattoos`) | the same shapes as illenium-appearance 5.7.0 |
| setters (`setPedAppearance`, `setPlayerAppearance`, `setPedComponents`, `setPedProps`, `setPedHeadBlend`, ...) | put it on the ped; clothes put on the player count as a uniform (like a changing room) until the player changes clothes again |
| `startPlayerCustomization(cb)`, `qb-clothes:client:CreateFirstCharacter`, `esx_skin:openSaveableMenu` | the PureFX creator |
| `illenium-appearance:client:reloadSkin`, `qb-clothes:loadPlayerSkin`, `qb-clothes:loadSkin` | the saved face and the worn clothes again |
| `openClothingShop`, `openOutfitMenu`, `qb-clothing:client:openMenu`, `openOutfitMenu` | the player's own clothes screen |
| `OpenBarberShop`, `OpenTattooShop`, `OpenSurgeonShop` | that PureFX shop, when the player is at one |
| `loadJobOutfit`, `qb-clothing:client:loadOutfit` | the outfit as a uniform |
| `qb-clothing:client:loadPlayerClothing(skin, ped)`, `skinchanger:loadSkin`, `loadSkin2`, `getSkin`, `exports.skinchanger:GetSkin/LoadSkin/LoadClothes` | the look on that ped / the player's look; an old flat esx_skin table is left alone |

## Moving looks from qb-clothing or esx_skin

PureFX reads and writes illenium-appearance's tables, so an illenium server needs no import. Older looks are converted
with the console or admin command `importlooks`:

| Mode | Does |
|---|---|
| `importlooks check` | counts the looks in `playerskins` (Qbox, QBCore, ox_core) or `users.skin` (ESX): ready, qb-clothing, old esx_skin, empty or unreadable. Changes nothing |
| `importlooks run` | the first time, copies the table to `purefx_backup_playerskins` / `purefx_backup_users` (never overwritten later); then converts the qb-clothing and esx_skin looks in one transaction. Looks already in illenium's shape are left alone |
| `importlooks undo` | puts every look back from that backup |
| `importlooks places` | reads illenium-appearance's `shared/config.lua` (the resource must be in the resources folder, started or not) and counts the stores, barbers, tattoo parlours, surgeons and job changing rooms PureFX would add. Changes nothing |
| `importlooks placesrun` | adds them as PureFX places through the admin calls (logged), with the radius from illenium's `size` and no marker where `showBlip = false`. A place within 1.5 m of one PureFX has is skipped; shops locked to a job or gang and gang rooms are left out, because PureFX shops are open to everyone |
| `importlooks clothes` | counts the illenium looks, the saved outfits not yet converted, the boss outfits in `management_outfits`, and the characters already given their clothes. Changes nothing |
| `importlooks clothesrun` | in game, as an admin only (it needs a game to read the clothing numbers from). The admin's game reads which collection and number every drawable has, for both freemode models. Then each character gets one grant, once ever: what their look wears (put on) and every other piece in their saved outfits (into the pockets), at their next load or at once if online. Pieces locked to a job, hidden pieces and the other model's outfits are left out. The saved outfits get PureFX's piece keys so they can be worn (the first time, `player_outfits` is copied to `purefx_backup_player_outfits`). Job boss outfits become uniforms; gang outfits are skipped. Run `importlooks run` first if looks are still in qb-clothing or esx_skin form, and keep the packs in the order illenium used |

The face, hair, overlays and the clothing numbers are converted the way illenium-appearance's own migrators do. WHIP keeps
looks itself, so there is nothing to import there.
