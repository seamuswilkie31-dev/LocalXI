# The ReShade add-on

An optional add-on in **Settings > Display**. FINAL FANTASY XI draws with Direct3D 8; crosire's
[d3d8to9](https://github.com/crosire/d3d8to9) (`d3d8.dll`) turns that into Direct3D 9, where
[ReShade](https://reshade.me) (as `d3d9.dll`) adds its post-processing effects.

## What it downloads

Nothing until the player presses **Download & Install ReShade**. Every file is pinned by SHA-256 in
[`src/LocalXI.Core/Graphics/reshade.json`](../src/LocalXI.Core/Graphics/reshade.json):

| Part | Version | Licence |
| --- | --- | --- |
| d3d8to9 `d3d8.dll` | 1.17.0 | BSD-2-Clause |
| ReShade with Full Add-on Support (`ReShade32.dll`, taken out of `ReShade_Setup_6.9.1_Addon.exe`; both hashes pinned) | 6.9.1 | BSD-3-Clause |
| ReShade's standard shaders (`slim` branch) | `fd00221` | per shader |
| SweetFX shaders (SMAA, LumaSharpen, Vibrance and more) | `93ddf39` | MIT |

atom0s's FFXI-specific dx8to9 isn't downloaded: it is shared only as a file on his own Discord server, so there is no
lasting public link to pin. Players who have it can pick it with **Use my own d3d8.dll...**; a `d3d8.ini` or
`dx8to9.ini` beside it comes along.

The add-on build is used because the standard one switches off depth-buffer access (and add-ons) when it sees
network traffic, which FFXI always has, so depth-based shaders such as MXAO drew nothing.

To update a part, change its URL, version and hashes in `reshade.json` (the ReShade entry has two: the setup program's
`sha256` and the DLL's `entrySha256`).

## Where the files go

- `<data>\graphics\reshade\`: `d3d8.dll`, `ReShade32.dll`, `shaders\reshade-shaders`, `shaders\sweetfx`, `presets\`,
  `custom-shaders\` (the player's own `.fx` files), `own-wrapper\` (a d3d8.dll of the player's own, if picked), and
  `user-ReShade.ini` (the ReShade.ini from their last session) with `user-ReShade.preset` (the Settings preset it began with).
  `<data>` is `%LOCALAPPDATA%\LocalXI`, or `LocalXI-data` beside a portable LocalXI.exe.
- Ashita's `bootloader\` folder, **only while a launch with ReShade on is running**: `d3d8.dll`, `d3d9.dll` and a
  generated `ReShade.ini`. xiloader, the game process, starts from that folder, so Windows loads these first.

Before every launch and after the game closes, LocalXI takes them out again. It removes `d3d8.dll` and `d3d9.dll` only
when their SHA-256 is one it knows, so a DLL someone put there by hand is never touched (and ReShade isn't loaded on
top of it). Before it removes `ReShade.ini` after a launch it set up, it saves it as `user-ReShade.ini`, so what the
player changed in ReShade's menu (depth settings, keys, preprocessor definitions, the preset) is there next time. The next
launch starts from LocalXI's settings, lays the saved ones over them, and puts back the shader, texture, cache and
screenshot folders. A preset picked in ReShade's menu stays until a different one is picked in Settings. Uninstalling
keeps `user-ReShade.ini` along with the custom shaders when the player chooses to keep them.

With the add-on off or not installed, the game runs on plain Direct3D 8 with none of these files present.

## The safety net

If the game closes within 20 seconds of starting while ReShade was on, LocalXI offers to switch ReShade off and start
again. (River's request said 5 seconds; xiloader logs in before the game draws anything, so a crash in the graphics
DLLs comes later than that.) `ReShadePackageManager.CrashWindow` sets it.

## Taking it out of the launcher

Everything lives in its own files. To remove the add-on from the code:

1. Delete `src/LocalXI.Core/Graphics/` (the manager and `reshade.json`), `src/LocalXI.Core/Config/ReShadeSettings.cs`,
   `src/LocalXI.App/ViewModels/ReShadeViewModel.cs`, `src/LocalXI.App/Views/ReShadeSection.xaml(.cs)`,
   `tests/LocalXI.Core.Tests/ReShadeTests.cs` and this file.
2. Remove the lines that use them (each mentions ReShade, so a search finds them all):
   - `LocalXI.Core.csproj`: the `reshade.json` EmbeddedResource line.
   - `LauncherConfig.cs`: the `ReShade` property. (Old config files keep a harmless `reShade` entry, which is ignored.)
   - `LauncherService.cs`: the `ReShade` and `LastLaunchUsedReShade` properties, the `PrepareForLaunch` line and the
     try/catch around `Game.Launch` in `PlayAsync`, and the `Teardown` line in `AfterGameClosedAsync`.
   - `SettingsViewModel.cs`: the `ReShade` property and the `RefreshAsync` line in `OnShown`.
   - `SettingsView.xaml`: the `views:ReShadeSection` line (and the `xmlns:views` line if nothing else uses it).
   - `PlayViewModel.cs`: `startWithoutReShade`, `usedReShade`, the crash-window block and the relaunch after `finally`
     in `WatchGameAsync`.

Before shipping a build without it, have players who used it press **Uninstall ReShade add-on** first, or delete
`d3d8.dll`, `d3d9.dll` and `ReShade.ini` from `runtime\ashita\bootloader` by hand: a build without the add-on no longer
cleans that folder.
