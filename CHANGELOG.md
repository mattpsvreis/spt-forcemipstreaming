# Changelog

## 1.1.0 - 2026-12-31

- Check raid status and identity together so a transition cannot mix data from two sessions.

## 1.0.3 - 2026-12-30

- Keeps mip streaming off after a raid until the next real raid starts. Returning to the menu, hideout unload, and quit no longer lift that hold, which had left streaming on and hung the client process after a normal menu quit.

## 1.0.2 - 2026-12-30

- Keeps mip streaming off in hideout and after leaving it. Hideout starts a `HideoutGame`, which the plugin had treated as a raid, so location select froze on the menu bundle unload.
- Also keeps streaming off during narrate scenes, and forces it off again when location select opens.

## 1.0.1 - 2026-12-30

- Holds mip streaming off as soon as a transit or raid stop starts, before the map unload. Leaving Streets through transit froze the client while streaming was still serving the raid bundles.
- Turns streaming back on when the next raid object exists, including a transit destination load.

## 1.0.0 - 2026-12-30

First release for SPT 5.0.

### Added

- Forces Unity mipmap streaming on during raid load and in raid, so a heavily modded install can get in-raid without filling RAM and VRAM.
- Built for the 130+ mod case with heavy bundle loads, where Shoreline and similar maps ran the client out of memory and hung the Unity engine or the GPU driver.
- Holds streaming off in the menus, so location select can unload menu bundles without freezing.
- Streaming memory budget of at least 1024 MB, and a streaming file-IO request cap of at least 768.
- Turns streaming back off when the raid ends.

### Notes

- Client plugin only. No server part.
- SPT 5.0 leaves mip streaming off, and this client has no working graphics toggle for it.
