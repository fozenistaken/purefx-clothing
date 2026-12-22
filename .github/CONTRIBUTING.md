# Contributing to PureFX

Thank you for helping. PureFX has only had light testing, so a test report or a small fix is worth as much as a new
feature.

## Ways to help

- **Test it** on your framework and inventory, and say what worked and what did not
  ([new issue](https://github.com/fozenistaken/purefx-clothing/issues/new/choose)).
- **Report a piece** that looks wrong. The app's **Report a problem** button makes the zip we need.
- **Add a framework, inventory or character creator.** Each one is one file in `resource/purefx_wardrobe/bridge`.
- **Fix a bug.** For anything big, open an issue first, so nobody does the work twice.

## Never add these

- GTA V files of any kind (models, textures, `.ymt` files, animations). `data\template.ymt` is made by our own code.
- Clothing that is not yours, or pictures of it. Pictures of the game's own clothing made by PureFX are fine in docs and
  the demo.
- Keys, passwords, private paths, or anyone's personal data.

A pull request that has one of these is closed, because it would stay in the history.

## What you need

- Windows 10 or 11, 64-bit, with a DirectX 11 graphics card.
- [Git](https://git-scm.com), the [.NET 10 SDK](https://dotnet.microsoft.com/download),
  [Python 3.12 or newer](https://www.python.org) and [Node.js 22 or newer](https://nodejs.org).
- [Rust](https://rustup.rs) with the Visual Studio C++ build tools. `app/rust-toolchain.toml` names the version, and
  rustup installs it by itself.
- To run the steps in the app: your own GTA V (Legacy).

## Set up and build

```powershell
powershell -ExecutionPolicy Bypass -File tools\dev-setup.ps1
```

It checks the tools above, gets CodeWalker.Core and Lua into `third_party`, and builds the engine, the test pieces and
the app. After that you can build one part at a time:

```powershell
dotnet build -c Release engine
cd app
cargo build --release
```

The engine is then in `engine\bin\Release\net10.0` and the app in `app\target\release`. To run the app, `PureFX.exe` needs
the engine in a folder `engine` and the data files in a folder `data` beside it. `tools\release.ps1 -NoInstaller` makes
that folder.

### Data files

Three files with ped poses (`poses_m.json`, `poses_m_calm.json`, `poses_f.json`) are not in this repository. Copy them from
an installed PureFX into `data`. Building and testing works without them; the app says they are missing.

`data\template.ymt` is ours, not a game or pack file: `purefx-fixtures template data\template.ymt` makes it in code
(`tests\fixtures`).

## Tests

```powershell
powershell -ExecutionPolicy Bypass -File tools\test.ps1
```

| Tests | What they check | Where they run |
|---|---|---|
| `cargo test` in `app` | the app's own code | everywhere |
| `tests\lua` | the in-game script, with fake servers | everywhere |
| `tests\test_*.py` | the engine, on test pieces made in code | everywhere |
| `tests\page` | the pages, run by `test_app_page.py` (the app) and `test_relay.py` (the inventory) | everywhere |
| the parts of those that need game files or a graphics card | fitting, 3D view, pictures, system check | only on a PC with GTA V; GitHub skips them |

`tools\test.ps1 -Cloud` runs what GitHub runs. The game tests read `tests\parity.local.json`, `tests\fit.local.json` and
`tests\owner.local.json`. Without the file a test is skipped, and says which keys it needs.

No test starts FiveM. If you ran your change in game, say so in the pull request, and on which framework.

## Code rules

- One change per pull request.
- No repeated code: look for a function, style or component that exists first.
- In new code, comments only in config files. Clear names do the explaining.
- App and in-game pages: sizes in `rem`, movement with `transform` and `opacity`, and the look that is already there.
- Every file the engine writes goes through `SafeFile`. A test fails otherwise.
- In-game script: the server checks everything a client sends, and framework code stays in `bridge`.
- Keep each file's line endings. Some files are CRLF, some are LF.
- `python tools\leakscan.py .` must print nothing.

## Commits and sign-off

The title says what changed, with a type in front: `feat:`, `fix:`, `docs:`, `test:`, `chore:` or `style:`. Changes to the
in-game script may use `wardrobe:`. Example: `fix: Library tiles show pictures right after Item pictures`.

Every commit needs a sign-off line. It says that you wrote the change, or may pass it on, under the project's license
(the [Developer Certificate of Origin](https://developercertificate.org)). There is no contributor agreement to sign. `git commit -s` adds the line:

```
Signed-off-by: Your Name <your email>
```

GitHub's private `noreply` address is fine. Forgot the line? Use `git commit --amend -s`, or `git rebase --signoff main` for
several commits, then `git push --force-with-lease`.

## Pull requests

1. Fork, make a branch, and keep it up to date with `git rebase main` (no merge commits).
2. Run the tests.
3. Open the pull request and fill in the form: what was wrong, what you changed, how you tested it, and what you did not
   test. Add screenshots for anything on screen.
4. If an AI tool helped, say so. You answer for the change either way.

The maintainer reads it, may ask for changes, and squashes it into one commit.

## Who decides

[fozenistaken](https://github.com/fozenistaken) owns the project, reviews and merges every change, and makes the releases.
Decisions are made in public, in issues and pull requests, with the reason written there. Someone who sends good changes
and helps others over some months may be asked to become a maintainer.
