# PureFX wardrobe

Clothing for FiveM servers: stores, clothes as items, a screen for what you wear, matching arms and undershirts, a free
first outfit, changing rooms for jobs, and an inventory screen. It works on Qbox, QBCore, ESX, ox_core and WHIP.

## What was tested

| Framework | Checked with | Run in game |
|---|---|---|
| Qbox with ox_inventory | automatic tests | not yet |
| QBCore with qb-inventory | automatic tests | not yet |
| ESX with ox_inventory | automatic tests | not yet |
| ox_core with ox_inventory | automatic tests | not yet |
| WHIP | automatic tests, WHIP's own inventory preview | not yet |

Built for these versions: ox_core 1.5.14, ox_inventory 2.48.1 (`overextended/ox_inventory`), qb-inventory 2.2.3, whip_core 1.6.0,
illenium-appearance 5.7.0, fivem-appearance 1.3.1, qb-clothing 1.2.0, esx_core 1.16.4.

## Install

1. Copy the folder `purefx_wardrobe` into your resources. Keep the name.
2. On Qbox, QBCore, ESX and ox_core you need `ox_lib` and `oxmysql`. On WHIP you need `oxmysql`, and `fxmanifest.whip.lua` in place
   of `fxmanifest.lua` (rename it to `fxmanifest.lua`).
3. Copy what the PureFX app exported into the resource: the data files into `data`, the pictures into `html\pics`.
4. Start it after your framework, your inventory and your character creator. Example for `server.cfg`:

   ```
   ensure ox_lib
   ensure oxmysql
   ensure qbx_core
   ensure ox_inventory
   ensure illenium-appearance
   ensure purefx_wardrobe
   ```

5. Say who is an admin, in `server.cfg`:

   ```
   add_ace group.admin purefx.admin allow
   ```

   On WHIP give the permission `purefx_wardrobe_admin` (the resource name plus `_admin`) in `/whip` instead; full admins
   already have it.
6. Do the steps for your framework below.
7. Look through `config.lua`. Every setting says what it does.
8. Restart the server and read its console. If something is missing, a red line from `purefx_wardrobe` says what.

The database tables are made on the first start.

### Qbox, ox_core, and ESX with ox_inventory

Add this to `ox_inventory/data/items.lua`:

```lua
['clothing'] = {
    label = 'Clothing',
    weight = 300,
    stack = false,
    close = true,
    consume = 0,
    client = { export = 'purefx_wardrobe.useClothing' },
},
```

`stack = false` is needed. If you use another item name, set it in `Config.ItemName` too.

### ox_core

- A job is the character's group of type `job`. On duty means that group is the active group; set
  `onDutyOnly = false` in a changing room if your server does not use active groups.
- Bosses are the grades whose account role is `owner` or `manager`.
- Cash is ox_inventory's `money` item; bank is the character's default account.
- Looks are kept where illenium-appearance keeps them on ox_core: `playerskins`, with the charId as `citizenid`.

### QBCore with qb-inventory

Add this to `qb-core/shared/items.lua`:

```lua
clothing = { name = 'clothing', label = 'Clothing', weight = 300, type = 'item', image = 'clothing.png', unique = true, useable = true, shouldClose = true, description = 'A piece of clothing' },
```

`unique` and `useable` are needed. Every piece weighs what this line says: qb-inventory has one weight per item.

qb-inventory lets a player's game write the data of an item that is given or dropped. So the script wears only pieces that it has on
record. On the first start it puts the clothing that players already have on record, once: in pockets, stashes, trunks and gloveboxes
of qb-inventory. Do this start after a restart of the whole server. Clothing that another script keeps in a storage of its own
is not found; an admin can replace such a piece in `/wardrobeadmin`.

### WHIP

The item is registered by the script. Every piece weighs `Config.ItemWeight`.

### No supported inventory

Clothes are kept in a list of their own. Players open it with `/clothes`.

## The inventory screen

Players see clothes and pockets on one screen, with their character beside it. Pick the look in the PureFX app; it writes
`data/options.json`:

```json
{ "inventory": "belt", "clothing": "mirror", "store": "catalogue" }
```

| Screen | Choices |
|---|---|
| `inventory` | `belt`, `rail`, `stack`, `wings`, `mat`, `screen` |
| `clothing` (your own clothes) | `mirror`, `tags` |
| `store` | `catalogue`, `look`, `boutique`, `body`, `mirror`, `boards`, `prices` |
| `admin` | `window`, `sides` |

The inventory itself stays the original. It only needs to load the screen:

- **ox_inventory:** put this line before `</head>` in `ox_inventory/web/build/index.html`:

  ```html
  <script src="https://cfx-nui-purefx_wardrobe/html/inventory/connect-ox.js"></script>
  ```

- **qb-inventory:** put this line before `</head>` in `qb-inventory/html/index.html`:

  ```html
  <script src="https://cfx-nui-purefx_wardrobe/html/inventory/connect-qb.js"></script>
  ```

- **WHIP:** set `Config.InventoryRenderer = 'purefx_wardrobe'` in `whip_core`.

An update of the inventory removes the line. The console then shows the line to put back. Without it the inventory's own
screen shows, and clothes can still be put on from it.

## Your character creator

Clothes come from this script, so the creator must not offer them.

- **illenium-appearance**, `shared/config.lua`:
  - in `Config.NewCharacterSections`: `Components = false` and `Props = false`
  - in `Config.Stores`: remove the entries with `type = "clothing"`
- **fivem-appearance, qb-clothing, esx_skin:** remove their clothing stores, and turn off the clothing parts if they
  let you.
- **WHIP:** remove or move clothing stores that stand where `Config.Stores` puts ours.

The first outfit starts when the creator is done. The Back button in it works with illenium-appearance and WHIP. With
fivem-appearance, qb-clothing and esx_skin there is no Back, because they cannot be opened again from outside.

## Commands

| Command | Who | What |
|---|---|---|
| `/clothes` | everyone | own clothes (`Config.Screen`) |
| `/wardrobeadmin` | admins (`Config.AdminAce`) | the admin panel: pieces, prices, sales, stores, changing rooms, jobs, rules, players, log |
| `/clothingmenu [id]` | admins (`Config.AdminAce`) | free clothes for a player, for a limited time |
| `/wardrobedebug` | everyone | prints the worn top, arms and undershirt to F8 |

Admins set prices inside any store: the tag button beside the camera buttons.

## Keys in the store

| Key | What |
|---|---|
| Left, Right | one piece back or on |
| Up, Down | colour |
| Q, E (or A, D) | turn |
| C (hold) | your own clothes |
| R | random outfit |
| Z, X | undo, back to your own clothes |
| B, F, Enter | basket, search, add to the basket |
| Esc | close |

## GTA V Enhanced

**Not tested.** No one has run this script on a GTA V Enhanced server yet.

- Use the Enhanced copy the app exports (`server-enhanced`), and add the lines in its `server.cfg.txt`.
- Enhanced runs Lua 5.5, not 5.4. The script's tests run on 5.4 only so far.
- Enhanced blocks a page from calling another resource's callbacks. With qb-inventory, the inventory screen gets your
  items through a small page of this script (`html/inventory/relay.html`) instead, which answers only qb-inventory's
  own page.
- More: `docs/enhanced.md` of PureFX.

## After a new export from the app

Clothes of players that got a new number are moved by themselves at the next start, with nobody online. Until that is
done the clothing stays closed. On WHIP the server has to start once more after that. Make a backup of the database first.

## For other scripts

Reading and changing clothes, prices, pieces, stores and changing rooms, and events you can stop: see `docs/api.md` of
PureFX.

A new framework, inventory or creator is one new file in `bridge`.

## Not possible

- QBCore and WHIP have one weight for all clothes.
- WHIP shows no picture on a clothing item in its own inventory.
- Saved clothes of a women's model cannot be worn by a men's model, and the other way round.
