# Demo site

The menus in a browser: https://fozenistaken.github.io/purefx-clothing/

`python -I site/build.py <folder>` copies the real pages from `resource/purefx_wardrobe/html` and `app/ui`, adds a script
that answers their requests, and locks every page to its own files with a Content-Security-Policy. Serve the folder with any
static web server, for example `python -m http.server`.

| File | What it is |
|---|---|
| `src/play.js` | the page around a menu: opens it and answers the store and the clothing menus |
| `src/world.js`, `src/pack.js`, `src/admin.js` | the pretend character and server, the pretend ox_inventory, the pretend admin calls |
| `src/ped.js` | the still picture of the character and what it wears |
| `src/head.js` | the pretend head for the creator, the barber, the plastic surgeon and the tattoo parlour: the game's hair colours and counts, make-up colours close to the game's, sample tattoos |
| `src/shim.js` | put into each in-game page; sends its requests to the pretend server |
| `src/app-shim.js` | put into the app; pictures for its sample pieces |
| `clothes.json`, `pics`, `ped.json`, `ped` | the clothing list and its pictures; `pics` also holds the hair pictures for the creator |
| `thumbs` | pictures of each menu, for the first page and for the app's Export page |

The pictures show GTA V's own clothing. PureFX's engine made them with no packs loaded. The designs belong to Rockstar Games
and are not under this project's license. Nothing a visitor does is saved or sent anywhere.
