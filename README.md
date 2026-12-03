<p align="center">
  <a href="https://purefx.dev">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="docs/images/brand/purefx-on-dark.svg">
      <img alt="PureFX" src="docs/images/brand/purefx-on-light.svg" width="300">
    </picture>
  </a>
</p>

<h3 align="center">Clothing System</h3>

<p align="center"><b>Lighter FiveM clothing packs. No skin through clothes. A picture of every piece.</b></p>

<p align="center">
  <a href="https://github.com/fozenistaken/purefx-clothing/releases/latest"><img alt="Download for Windows" src="https://img.shields.io/badge/Download-for_Windows-ff7aa8?style=for-the-badge&labelColor=0a0a0b"></a>
  <a href="https://fozenistaken.github.io/purefx-clothing/"><img alt="Try it in your browser" src="https://img.shields.io/badge/Live_demo-try_it_in_your_browser-ff7aa8?style=for-the-badge&labelColor=0a0a0b"></a>
  <a href="https://discord.purefx.dev"><img alt="Discord: help and updates" src="https://img.shields.io/badge/Discord-help_and_updates-ff7aa8?style=for-the-badge&logo=discord&logoColor=white&labelColor=0a0a0b"></a>
  <a href="https://purefx.dev"><img alt="Website: purefx.dev" src="https://img.shields.io/badge/Website-purefx.dev-ff7aa8?style=for-the-badge&labelColor=0a0a0b"></a>
</p>

<p align="center">
  <a href="https://fozenistaken.github.io/purefx-clothing/"><img alt="The Library in PureFX" src="docs/images/library.webp"></a>
</p>

<p align="center"><a href="https://fozenistaken.github.io/purefx-clothing/"><b>Click around the app and the in-game menus in your browser</b></a>, no install needed.</p>

<table>
  <tr>
    <td width="50%" valign="top"><img alt="A top in the animation test" src="docs/images/animations.gif"><br><b>See every top move.</b> Walk, run, crouch, aim and jump in it.</td>
    <td width="50%" valign="top"><img alt="Shaping a torso" src="docs/images/shaping.gif"><br><b>Fix arms by hand.</b> Yellow is skin poking through the top.</td>
  </tr>
  <tr>
    <td valign="top"><img alt="The colour filter" src="docs/images/colours.gif"><br><b>Find any colour.</b> The tiles switch to the version in the colour you pick.</td>
    <td valign="top"><img alt="Comparing two pieces in 3D" src="docs/images/compare.webp"><br><b>Compare before you merge.</b> A new piece that matches one you have shows beside it.</td>
  </tr>
  <tr>
    <td valign="top"><img alt="The Problems page" src="docs/images/problems.webp"><br><b>Answer what needs you.</b> Wrong slots, shorts without legs, duplicates, job clothing.</td>
    <td valign="top"><img alt="Picking the in-game menus" src="docs/images/menus.webp"><br><b>Pick your in-game menus.</b> Stores, wardrobe and admin panel.</td>
  </tr>
</table>

<p align="center"><sub>The pictures show the game's own clothing and our own test pack.</sub></p>

## What it does

- **Smaller packs.** Textures and models both optimised, fewer collections, missing mip levels added.
- **No skin through clothes.** The best torso is picked for every top, and a new one is made where none fits.
- **Crash checks.** The problems that crashed players before are found before your players find them.
- **Any download in.** Folders, zip, rar, 7z, oiv, `.rpf` and XML, converted and added to your pack.
- **Safe updates.** Clothing your players already own never gets a new number.
- **Ready to run.** Exports the packs, the items, the pictures and the clothing script for your server.

> [!IMPORTANT]
> PureFX is new. The core system has been tested in game with ox_inventory; the rest has only passed automatic tests.
> Back up your packs and your database first. [Read more](#please-read-this-first).

**[Download](https://github.com/fozenistaken/purefx-clothing/releases/latest)** ·
[Install](#install) ·
[Report a bug](https://github.com/fozenistaken/purefx-clothing/issues/new/choose) ·
[Contribute](.github/CONTRIBUTING.md)

## Optimise your FiveM clothing packs

Big add-on clothing packs (`.ydd`, `.ytd`, `.ymt`) make players load slowly, eat video memory, and can crash the game.
PureFX optimises both the textures and the models:

- **Smaller textures.** Cap every texture at 4096, 2048, 1024 or 512 px, and compress them: BC7 with no visible change,
  or DXT5 and DXT1 for the smallest packs.
- **Textures hidden inside models shrunk too.** Many packs store uncompressed textures inside the model files
  themselves; PureFX resizes and compresses those like any other texture.
- **Missing mip levels added.** Textures without them flicker and cost streaming.
- **Fewer collections.** Packs are combined into as few collections as possible, because too many add-on collections
  on one body crash players while they load in. Every piece keeps its number on later exports, so saved outfits stay
  right.
- **Big resources split** into 5, 2 or 1 GB parts, so the server starts faster.
- **Broken models fixed.** Model parts too big to draw in full (over 65,535 indices) are split, and badges, zip pulls
  and hems that spike out when the arm moves get the weights of the cloth around them.
- **Crash checks before your players find them:** too many collections per body, more than 512 alternate variations
  in a pack, files over 16 MiB, files your server's game build can't load, texture names the game would lose, compressed
  textures with sides that aren't a multiple of 4, and missing models or colours.
- **Heavy models flagged.** Models with more detail than their type needs (for example over 40,000 points for a top)
  are listed, so you can replace them. PureFX doesn't reduce model detail yet.

## No more skin through clothes

Custom tops often show bare skin through the cloth, because they're worn over the wrong torso. PureFX fixes that for
every top:

- **The right torso, picked for you.** For each top, PureFX tries the game's own torsos and the custom torsos already
  in your packs, checks each one in many poses, and picks the one where the least skin pokes through. Custom torsos are
  found automatically for women's tops; men's tops get this in the next update.
- **New torsos made where none fits.** If no torso fits a top, PureFX makes one for it.
- **Women's tops fitted on their own body.** Many women's tops are made for a different body than the game's. PureFX
  finds that body and fits the top on it.
- **Undershirts made for each top:** a T-shirt or a button-up that fits under it, and a crop top for women's tops.
  Players choose one in the store.
- **Gloves that don't clip:** each glove keeps its own hand, worn on arms that have no hands.
- **Fix the rest by hand.** The torso editor shows skin poking through in yellow and see-through gaps in red. Push,
  smooth or move the torso until they're gone, then save.
- **Check it moving.** Watch any top while the character walks, runs, crouches, sits, raises their hands, aims and
  jumps.

## Please read this first

PureFX is new. Some parts have been tested much more than others.

- **The app** has been tried on very few PCs and packs.
- **The in-game script:** the core system has been tested in game with ox_inventory. The other frameworks, inventories
  and character creators have only passed automatic tests with fake servers.
- **GTA V Enhanced has not been tested at all.** No one has run a PureFX export on an Enhanced server yet. See
  [GTA V Enhanced](docs/enhanced.md).
- Expect bugs. **Make a backup of your packs and your database first**, and try it on a test server.

Your reports and pull requests are how it gets better. If something works for you, that is worth telling us too.

## And more

- **Adds clothing from any download:** folders, zip, rar, 7z, oiv, `.rpf` files, XML exports, and files made for GTA V
  Enhanced. A new piece that matches one you have is shown next to it before anything merges.
- **Finds problems:** pieces in the wrong slot, shorts without legs, duplicates, empty pieces, and police and fire
  clothing. You decide what happens to each one.
- **Takes a picture of every piece,** and of any colour when you filter by it. Every piece also shows on a character
  in 3D.
- **Safe updates:** running PureFX again never renumbers clothing your players already own.
- **Exports a run-ready setup:** the packs, the items, the pictures and the clothing script. For GTA V Legacy, and a copy
  for GTA V Enhanced ([not tested](docs/enhanced.md)).

## Install

1. Download `PureFX-Setup.exe` from [Releases](https://github.com/fozenistaken/purefx-clothing/releases).
2. Open it. It is not signed yet, so Windows shows "Windows protected your PC". Press **More info**, then **Run anyway**.
3. Start PureFX from the Start menu.

You can compare the file with the SHA-256 sum on the release page. PureFX installs for your user only and needs no admin
rights.

**Updates:** when a new version is out, an **Update** button appears at the top of the app. Press it, and PureFX
downloads the new version and restarts.

You need:

- Windows 10 or 11, 64-bit, and a graphics card with DirectX 11
- your own copy of GTA V (Legacy) on this PC
- free disk space: at least twice the size of your packs

## Quick start

1. **Pick folders:** your GTA V folder, your clothing packs in the order your server starts them, and an empty folder for
   the result.
2. **Run Analyse,** then look through **Problems** and the **Library**.
3. **Run the other steps** you want, then **Export**. Copy the result to your test server and follow the
   [script's install guide](resource/purefx_wardrobe/README.md).

Stuck? Ask on [Discord](https://discord.purefx.dev). News and guides are on [purefx.dev](https://purefx.dev).

## The in-game script

Stores, clothes as items, a screen for what you wear, matching arms and undershirts, a free first outfit, job changing
rooms and an admin panel. You pick the look of each menu when you export. [Try them in your browser](https://fozenistaken.github.io/purefx-clothing/).

| | Works with | Checked by | Run in game |
|---|---|---|---|
| Frameworks | Qbox, QBCore, ESX, WHIP | automatic tests | the core system |
| Inventories | ox_inventory, qb-inventory, WHIP's, or none | automatic tests | ox_inventory |
| Character creators | illenium-appearance, fivem-appearance, qb-clothing, esx_skin, WHIP's, or none | automatic tests | not yet |

The versions it was built for are in the [script's guide](resource/purefx_wardrobe/README.md). For other scripts, see the
[API](docs/api.md).

## Questions

**Does it contain GTA files or clothing?** No. It reads your own game and your own packs.

**May I use it on a server that makes money?** Yes.

**May I process any pack?** Only packs you have the right to use and change.

**Does it send anything over the internet?** Only an update check: it asks GitHub if a newer version is out, and sends nothing about you. You can turn it off in Settings. See [PRIVACY.md](docs/PRIVACY.md).

## Help make it better

- Try it and [tell us](https://github.com/fozenistaken/purefx-clothing/issues/new/choose) what worked and what broke,
  with your framework and inventory.
- Send a [pull request](.github/CONTRIBUTING.md). Small fixes are welcome, and every framework is one file.
- Ask and talk on [Discord](https://discord.purefx.dev).

## License

Copyright (C) 2026 PureFX contributors.

[GPL-3.0](LICENSE), with [added permissions](LICENSE-EXCEPTION.md) for CodeWalker.Core and the RAR support. You may use, change and share
PureFX, and anyone you share it with must get the source under the same license. The PureFX name and logo are
[not included](docs/TRADEMARKS.md).

PureFX reads and writes GTA V files with [CodeWalker](https://github.com/dexyfex/CodeWalker) by dexyfex, included with
the author's permission. Thank you, dexyfex.

PureFX also builds on SharpCompress, SkiaSharp, SharpDX, BCnEncoder.Net, DirectXTex, three.js, tao,
wry and Velopack. The installer holds a full list, `THIRD_PARTY_NOTICES.md`.

---

<p align="center">
  <sub>Free, by <a href="https://purefx.dev">PureFX</a>. Made by fozen. More scripts at <a href="https://purefx.dev">purefx.dev</a> · help at <a href="https://discord.purefx.dev">discord.purefx.dev</a></sub><br>
  <sub>PureFX is not affiliated with, approved, sponsored or endorsed by Rockstar Games, Take-Two Interactive or Cfx.re. Grand Theft Auto, GTA V and FiveM are their trademarks.</sub>
</p>
