# GTA V Enhanced

> **Not tested.** No one has run a PureFX export on a GTA V Enhanced server yet. The steps below follow Cfx.re's
> documentation and what Cfx.re staff have said. FiveM for GTA V Enhanced is in early access and changes often. Try it
> on a test server first, never on a live one. If you try it, please tell us what happened on
> [Discord](https://discord.gg/XGfdb8KCKU).

PureFX reads and fixes clothing in the GTA V Legacy format. On export it can also make a copy for GTA V Enhanced.

## What you need

- **GTA V Legacy on the PC that runs PureFX.** PureFX cannot read an Enhanced game install yet.
- **A server running Cfx Server** (`cfx-server`), the server program for Enhanced, on its newest build
  ([server download](https://docs.fivem.net/docs/server-download/)).
- **A license key with a subscription.** Cfx.re staff said in November 2026 that clothing on Enhanced needs one for now,
  and that fewer player slots do not help ([citizenfx/rfc#627](https://github.com/citizenfx/rfc/discussions/627)).
- **GTA V Enhanced and the FiveM for GTA V Enhanced client**, to look at the result.

## Steps

1. On the **Project** page, set the game build to **3889, The Kortz Center Heist**. Enhanced servers run only the newest
   game build. With another build, piece numbers can differ on Enhanced.
2. On the **Export** page, set **GTA V version of the server** to **Enhanced** or **Both**, then press
   **Build server folder**.
3. PureFX first builds the Legacy server folder (`server`), then the Enhanced copy (`server-enhanced`).
4. Look at the Export page. It lists every file that was left out of the Enhanced copy, and why. A file left out shows
   nothing in game.
5. Follow `server-enhanced\README.txt`. Its `server.cfg.txt` has an extra first line:

   ```
   increase_pool_size "MetaDataStore" 2
   ```

   Cfx.re staff ask for one more slot per clothing `.ymt` file
   ([citizenfx/rfc#331](https://github.com/citizenfx/rfc/discussions/331)). PureFX counts them for you.

6. Never put the Legacy and the Enhanced copy on one server: their resources have the same names.

## What the Enhanced copy changes

- In every resource, the `stream` folder becomes `stream_enhanced`. Models and textures in it are converted to the
  Enhanced format with [CodeWalker](https://github.com/dexyfex/CodeWalker). Every other file is copied as it is.
- These files are left out, because they would break the game:
  - a model whose shader has no Enhanced version in CodeWalker's list;
  - a model with more than 127 parts;
  - files locked by FiveM escrow, and broken files.
- Textures named `script_rt_...` are saved as plain RGBA8 without mipmaps. Enhanced needs that for them.
- Each converted file is read back and checked against the original.
- `enhanced_report.json` lists everything that was converted, changed or left out.

## Known problems

- **The game crashes at about three quarters of the loading screen:** check the `MetaDataStore` line and update
  `cfx-server`. An earlier Cfx.re reply named `MapDataStore` instead, so you can add the same line for it too.
- **qb-inventory with the PureFX wardrobe:** the inventory screen may not update after you move clothing. Enhanced
  blocks that call by default. Not fixed yet.
- **Moving a server that players use from Legacy to Enhanced:** players' saved clothing may point at other pieces. Back
  up the database first.

## Another way: Alchemist

Cfx.re's own converter, [Alchemist](https://docs.fivem.net/docs/alchemist/), converts a Legacy export too. Export for
Legacy, then convert the `server\resources` folder with it. Its license does not allow other programs to include it,
so PureFX does not run it for you.
