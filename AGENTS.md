# For AI coding agents

[CONTRIBUTING.md](.github/CONTRIBUTING.md) is the guide. This is the short list.

- Setup: `tools\dev-setup.ps1`. Tests: `tools\test.ps1 -Cloud`; they must pass before a pull request.
- Parts: `app` (Rust window, pages in `app/ui`), `engine` (C#), `resource/purefx_wardrobe` (the in-game Lua script),
  `tools`, `tests`.
- Never add GTA files or clothing that isn't ours. Pictures of the game's own clothing made by PureFX are fine in docs and
  the demo. Never add personal paths, names, e-mail addresses or keys.
  `python tools\leakscan.py .` must print nothing.
- Don't touch `third_party` (downloaded) or `app/ui/vendor` (someone else's code).
- A new file in `app/ui` also needs an `include_bytes!` and a line in `asset()` in `app/src/main.rs`.
- Every file the engine writes goes through `SafeFile`.
- `docs/api.md` is a contract: within version 1, only add.
- Keep each file's line endings, and look at `git diff --stat` before committing.
- Don't invent natives, exports or config keys. Read the source or the docs.
- Say in the pull request that an agent helped, what was run, and what was not.
- Commits: `type: what changed`, signed off (`git commit -s`) by the person who sends them.
