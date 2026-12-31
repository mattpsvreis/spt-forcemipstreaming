## Force Mip Streaming {.tabset}

### Overview

#### Stream raid textures in. Keep a heavily modded (100+ mods) install under the RAM and VRAM ceiling.

**Force Mip Streaming** is a client plugin that turns Unity mipmap streaming back on for raid loads, so map and mod textures come in by mip level instead of landing in memory at full size all at once.

BSG originally disabled Unity's Mip Streaming with EFT 1.0.0 through code, claiming it was causing too many crashes and they simply just lazy'd out. I think that's bullshit and we should be able to have heavy installs and Mip Streaming helps achieve that when VRAM and RAM starts becoming a commodity for your computer.

This mod comes from a personal **130+ mod** install with heavy bundle loads. Shoreline and similar big maps already pull a large texture set, and with that many extra modded clothing, gear, weapon, and world bundles on top, the client filled system RAM and GPU VRAM during the raid load, which resulted in either a Unity out-of-memory hang, a Direct3D device loss, or a GPU driver timeout. Mip streaming is the fix that keeps that load under control, gets the raid started, and stops those out-of-RAM and out-of-VRAM hangs.

---

#### About

A raid load on a heavily modded install asks the client to hold a huge set of full-resolution textures in RAM and VRAM at the same time. Once those pools fill, the load stalls, the GPU driver times out, or Unity hangs. Mip streaming keeps the high mips on disk until they are needed, so the same bundle load can finish and the raid can start.

The plugin holds streaming off in the menus, hideout, and narrate scenes. Opening location select unloads a large set of menu bundles, and on this Unity build that unload can freeze the main thread while streaming is still serving those bundles. Transit does the same kind of unload on the current map. Streaming comes back on when a real raid object exists, including while the map is still loading, and stays off after transit, hideout, raid end, and quit.

#### Features

- Forces Unity mipmap streaming on during raid load and in raid.
- Holds streaming off in the menus, hideout, and narrate scenes, so loading/unloading bundles doesn't cause a Thread hang, which would freeze the game, needing a restart. Its a race condition, so we can't have Mip Streaming on the menu.
- Keeps a streaming memory budget of at least 1024 MB.
- Raises Unity's streaming file-IO request cap when it is below 768.
- Turns streaming back off when transit, hideout, or the raid ends, before the next unload, to avoid the Thread hang freeze.
- Re-applies that state if the game's own graphics code tries to change it.

> **Current release — v1.0.3**
>
> Keeps mip streaming off after a raid until the next real raid starts, including through menu return and quit. Built for heavily modded installs with heavy bundle loads, where raid loads run the client out of RAM and VRAM and hang the Unity engine or the graphics driver.

{.is-info}

---

### Compatibility

Force Mip Streaming changes Unity's texture streaming settings. It leaves items, traders, quests, and other mods' bundles as they are.

It is a client plugin only. Other players in Fika do not need it for your own load to stream.

> Force Mip Streaming does not add a graphics-menu checkbox. The plugin owns the streaming state: off in the menus, hideout, narrate, and during transit or raid unload, on for the raid.

{.is-success}

### Requirements

| Dependency | Version | Purpose |
| --- | --- | --- |
| SPT | ~5.0 | Client runtime |
| BepInEx | SPT 5.0 client | Loads `ForceMipStreaming.dll` |

### Installation

1. Download the provided release `.zip`.
2. Place the files in your root SPT folder, that is where `BepInEx` and `SPT_Runtime` are located.

### Getting started

Install the plugin and start the game as usual. Menus and hideout keep mip streaming off. When you start a raid, the plugin turns streaming on for the load and leaves it on until transit or the raid ends. After extract, death, transit, leaving hideout, or quitting from the menu, streaming stays off.

The BepInEx log shows `ForceMipStreaming 1.0.3 loaded`, then `Mip streaming held off` in the menus and `Mip streaming forced on` once the raid exists.

### FAQ

**Does anything change the moment I install it?**

The next client start loads the plugin. Menus keep streaming off. The next raid load turns streaming on.

**Why is streaming off in the menus?**

The raid location select menu specifically unloads a large set of main menu bundles. Transit unloads the current map the same way. Hideout starts a local game object, and streaming stays off there so location select still works after you leave. On this Unity build, those unloads can freeze the client while mip streaming is still serving the loaded bundles. Holding streaming off until the next raid starts keeps location select, hideout, and transit usable, and the raid load still gets the memory savings.

**Why did a 130+ mod install need this?**

Heavy bundle loads put a large texture set in RAM and VRAM at once. On that install, Shoreline and similar maps ran the client out of memory. Unity hung, Direct3D lost the device, or the AMD driver timed out. Mip streaming keeps that load under control so the raid can start.

**Does this change texture quality?**

The plugin leaves the Texture Quality setting as you set it. Streaming changes when the high mips are loaded, so the raid load no longer has to hold every full-size texture at once.

**Can I remove it mid-profile?**

Stop the game, then delete `BepInEx/plugins/ForceMipStreaming`. The next start uses the game's own streaming setting again.

**Is there a server mod?**

No. Force Mip Streaming is a client plugin only.

### Credits & License

#### Credits

**Dark** — Design and development.

---

#### License

The Force Mip Streaming code is **All Rights Reserved**.

{.endtabset}
