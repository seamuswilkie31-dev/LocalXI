# Testing status

## 0.6.2 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 211 tests) pass.
- **On screen** (playtest copy, PlayOnline theme): Export save, Save addons, Save settings, Apply (Network) and Save
  (AH Bot) in the Play button's chrome white. The other themes keep their colours.
- **Backspace** no longer has a sound; the typing sounds are unchanged. Still to confirm by ear.

## 0.6.1 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 211 tests) pass, 5 of them new: ReShade.ini changes made in game survive the game
  closing and come back at the next launch with LocalXI's folders put back; a preset picked in Settings afterwards still
  replaces the one picked in game; an ini LocalXI didn't stage isn't kept; uninstall keeps the saved settings only with
  the custom files.
- **ReShade full add-on build**: `ReShade_Setup_6.9.1_Addon.exe` and its ReShade32.dll (6.9.1.2250) pinned; downloaded,
  checked and installed through the launcher's own code in a scratch folder; uninstall (keeping custom files) kept
  `user-ReShade.ini`.
- **On screen** (playtest copy, PlayOnline theme): the Play button's text in chrome white with its shadow; the Display
  box names ReShade with Full Add-on Support.
- **Not yet tried in game**: MXAO or another depth-based shader with the add-on build.

## 0.6.0 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 206 tests) pass, 11 of them new for the ReShade add-on.
- **ReShade add-on**, through the launcher's own code in a scratch folder: all four pinned downloads fetched and
  matched their SHA-256; ReShade32.dll taken out of the setup program; 33 shaders installed. A launch with it off left
  the bootloader folder as it was; on, it added only `d3d8.dll`, `d3d9.dll` and `ReShade.ini`; the teardown after the
  game closed took them back out; uninstalling kept a custom shader and removed everything else. On screen (playtest
  copy): the Download button, its progress bar, and the switch, preset and buttons once installed. The first build froze
  the window at 50% (a checksum waited on the UI thread); fixed, with a test for it.
- **Not yet tried in game with ReShade on**: whether FFXI starts through d3d8to9 and ReShade with Ashita, the depth
  settings (for depth-based shaders such as ambient occlusion), and the crash offer.
- **Track fades**: Technorider rendered through the launcher's track player: it rises from silence over its first two
  seconds and falls to silence over its last two.
- **Text shadows** (playtest copy, PlayOnline theme): shown on the Play and Modifiers pages straight after opening,
  without visiting Themes first.
- **Mentor icon**: saved through the launcher's own code on the playtest world: on sets `chars.mentor` and the
  two mentor bits of `chars.settings`, off clears them; the character was put back as it was. Not yet seen in game.
- **Still to check by ear**: the typing and Backspace sounds, and the fades between tracks in the launcher.

## 0.5.0 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 195 tests), adding the PlayOnline music decoder (the BGMStream header, both channels
  of a block, and going back to the loop point).
- **The Viewer's music**: all nine tracks decoded from this PC's Viewer as 44.1 kHz stereo, 0:53 to 2:48 long, with no
  clipping. The launcher's own music player, driven off-screen: it fades in over 2.5 seconds, plays, fades out and
  pauses (silent, holding its place), fades back in, and when turned off fades and leaves the mixer.
- **On screen** (the playtest copy, PlayOnline theme): the blog card the same at the usual window size and the same
  size, art beside the bubble, with the window maximised; the Credits names in plain white; the Themes page's music
  switch and volume slider.
- **Still to check by ear**: the music in the launcher, its fades around Play and closing the game, the volume
  slider, the Credits sound, the checkbox sounds on the AH Bot, Modifiers and Settings pages, and the sound after the
  server stops.

## Update batch 3 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 192 tests), adding the PlayOnline sound file decoder (4-bit ADPCM blocks, its
  prediction filters, loop points and the WAV it can write).
- **The PlayOnline Viewer's sounds**: all eleven requested effects (se000002, 03, 11, 57, 65, 67, 97, 98, 99, 101,
  102) decoded from this PC's Viewer as 48 kHz stereo, 0.3 to 8.8 seconds long, with no clipping; se000067 loops
  from its own loop point. Heard in the launcher, including the Play sequence with a real server start.
- **Play, end to end** (the build on the pull request): all five server parts started (the map server in 57
  seconds, loading every zone), and the December 2026 client got through character select into Windurst Walls,
  with no Lua errors at login. The login server's "incorrect client version" line is only a note: the client is
  newer than the pinned version, which VER_LOCK 2 allows.
- **On screen** (the playtest copy): the PlayOnline theme on the Themes and Play pages (gradients on the window,
  sidebar, cards, menu selection and Play button; shadowed text), and the new sounds checkbox.

## 0.3.0 batch 3 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 178 tests), adding the December default theme (and that a saved choice wins over
  it), the Discord activity command, and that nothing is sent without an Application ID.
- **Discord's local connection**: the `discord-ipc-0` pipe answered a handshake with a placeholder ID with "Invalid
  Client ID" (opcode 2), which LocalXI treats as a refusal and retries later. Still to check once the team's
  Application ID is in: the profile showing "Playing LocalXI" with the icon, in the launcher and in game.

## 0.3.0 Pre-Release Build 2 (December 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 174 tests), adding the blog post format, the shipped post, saving the theme and
  snow, and the minimum game version text.
- **On screen** (the playtest copy, published as a single file): the new logo, the Blog and Themes menu items, the
  minimum version under the play mode, the blog bubble with the mascot and its artist credit, the Blog page, and the
  Christmas theme with text shadows. The theme and snow came back after closing and reopening LocalXI.
- **Snow**: about 3% of one CPU core while showing, and none while LocalXI is minimised.
- **Still to check**: the Halloween theme by eye, running setup again with a theme on (setup should stay in the
  default look), and the new icon in the taskbar and Start menu once installed.

## 0.3.0 Pre-Release Build 1 (December 2026, Windows 10 22H2)

- **Playtest on the current client** (30261204_0, newer than the server's expected 30261006_0, allowed with a
  logged warning): a new character created, logged in to Port Windurst, zoned 240 → 238 → 239 with no map errors,
  Starlight decorations seen, logout and the automatic backup worked, and the server stopped cleanly.
- **Unit tests** (`dotnet test`, 169 tests), adding: xiv1ui bringing Nameplate along, draw distance and 60 fps
  loading from the Settings page, moving the old DrawDistance tick off the addon list, every world rule's module
  override, the coffer wait and the multipliers in `settings/main.lua` and `settings/map.lua`, the auction house
  bot's categories, xiloader's `--lang` and each PlayOnline edition's registry key, and the Starlight decorations
  for zones loaded on demand.
- **In the real server** (the playtest world): with every world rule changed, `localxi_world_rules` loaded with no
  "Override not applied" errors, both settings files were written and the coffer variables applied; set back to
  normal, the module and both files were removed. With low memory mode, the seasonal module loaded cleanly.
- **Auction house bot against the real database**: the first round listed 27,608 singles and stacks across every
  category, a second round listed nothing more, prices came out as planned (a copper ore 12 gil, a stack 130), and
  turning it off removed exactly its listings.
- **Still to check in game**: Dual Wield (tick it on the Modifiers page while offline, equip two one-handed
  weapons), xiv1ui, a custom addon, 60 fps and draw distance from the Settings page, buying from and selling to
  the bot, a guild shop that never runs out, a regional vendor, Treasure Hunter, player HP and MP from the HP, MP and TP
  settings (log in twice and zone, checking the HP stays the same), and an EU or JP PlayOnline install
  (none here to test with).

## Verified (October 2026, Windows 10 22H2)

- **Unit tests** (`dotnet test`, 149 tests): controller button layouts, the seasonal events module, craft ranks,
  the addon start-up script and its DrawDistance commands, download layouts (including source code left out),
  reading a DLL's exports and refusing plugins without Ashita 4.3's, XIPivot's settings, the server name, welcome
  message and weapon skill damage in `settings/main.lua`, movement speed and sub job settings, and the mount key
  items, plus INI editing, password rules, client-version parsing, the
  component manifest, download hash checking, zip install/upgrade with preserved folders, era presets and
  data-pack ordering, the module list, the player-table list, server package detection, login-protocol replies,
  network adapter classification, Windows argument quoting, the character data layouts and server-script
  parsers the Modifiers page uses (including the map list and key item layout, checked against a real character), the game's COM class registrations that **Fix registry** writes (in a
  scratch per-user registry key), the boot config's window modes and interface size, and server programs
  being safe to ask about once stopped, and reading the character-data converter's report.
- **Seasonal events in the real server** (October 2026, a throwaway world): with the Starlight Celebration and the
  Egg Hunt set to **Always on**, the map server logged "Starting Seasonal Event" for both in October, and the
  Harvest Festival's settings (`XI_MAIN_HALLOWEEN_2005`, `XI_MAIN_HALLOWEEN_YEAR_ROUND`) were applied, with no
  module errors.
- **Crafting** against the real database (throwaway world, copy of a real character): levels and guild ranks
  written as the game stores them (Fishing 100 → value 1000, Veteran; Cooking 37 → 370, Novice; 150 capped at 100).
- **Addons**: every downloadable addon (Nameplate, MobDB, NoLock, Statustimers, Skillchains, XICamera, XIVBar,
  XIUI, Zonename) and XIPivot fetched from its GitHub page at the newest version and put where Ashita loads it,
  every bundled one found, LocalXI's start-up script and `pivot.ini` written, and the boot config's script, XIPivot
  and controller lines set. The new Addons page, Settings → Controller and Seasonal events, and the Crafting tab
  were checked on screen.
- **The Nameplate fix**: the abandoned Nameplate build (interface 4.16) lacks `expDestroyPlugin`, which is why
  Ashita 4.3 says "Plugin is missing required exports"; the 4.30 port exports exactly what Ashita's own 4.3 plugins
  do. In a throwaway world holding the old download, LocalXI recognised it as unusable and replaced it with the port.
  Every addon added in this update (AMANTracker, CrystalBuff, EasyTH, FancyChat, FancyCompass, FancyTrusts, FindAll,
  Shorthand, tHotBar, XivParty) downloaded and landed where Ashita loads it, along with every bundled one, and the
  start-up script ends with the DrawDistance commands after Ashita's `/wait`.
- **World settings in the real server** (throwaway world): the speed and sub job variables were applied by every
  server program, `settings/main.lua` held the server name, welcome message and weapon skill damage, the server ran
  without errors, and the file was removed again on going back to defaults.
- **Low memory mode** (classic world): the map server used 120 MB at start-up instead of 2.9 GB.
- **All mounts** against the real database: 39 mount key items and the chocobo license given, other key items
  untouched; unticking removed the mounts and kept the license.
- **Per-character Dual Wield in the real server engine**, with LandSandBoat's own test runner (`xi_test.exe`)
  and LocalXI's module and trait rows: a level-30 warrior has no Dual Wield without the setting and Dual Wield I
  with it, loses it when the setting is cleared, and a ninja keeps its own Dual Wield II either way.
- **Character data conversion**, in a throwaway world with a copy of a real character: a new world is marked
  converted without running; loading a save runs the converter (nothing to do); an older layout (columns from
  migrations 069-071 removed, covering accounts_profile, char_jobs and char_exp) is converted on the next Play
  with the character's levels, account and character intact; a failing migration stops the update with the
  backup message and isn't marked done; the real server then starts cleanly.
- **Slow start-ups**: the launcher now waits for the map server's "ready to work" line for as long as it keeps
  printing progress (up to 20 minutes, giving up after 3 quiet minutes); before, an 8 GB laptop still loading
  after 4 minutes got the game started early. A real start on a fast PC is picked up within a fraction of a second
  of the line.
- **Game diagnostics on a real PC** (read-only): DirectPlay's state read through WMI without admin rights, the
  game crash Windows recorded (xiloader.exe in d3d8.dll after a lost graphics device), and Ashita's log for that
  launch, found and summarised.
- **Server shutdown popups** ("No process is associated with this object", one per server program): reproduced
  by checking server status just after each program stopped, as the Play page does; 4 errors before the fix,
  none after.
- **Registry check** against a real official install: the stricter check (install folders plus COM classes)
  accepts it, so working installs aren't flagged.
- **Multiplayer over Radmin VPN** (October 15, 2026): one PC hosting, a second PC joining from another location.
  The joining player's account was created from Join setup, both characters were in the world at the same time
  (the host's server logged both Radmin addresses), and both saved on logout.
- **In game** with the October 2026 client: Ashita 4.3.2.1 and xiloader start the game, log in to the local
  server, create a character and load into the world; the character is still there after logging out.
- **The real server, end-to-end** (package `server-1f204df5e2`, built by this repo's workflow in 71 minutes),
  in a fresh portable folder:
  - all five components downloaded and hash-checked (about 500 MB in 1.5 minutes), the game data loaded in
    classic mode in 30 seconds
  - all five programs start; every port listens (TCP 54001, 54002, 54003, 54230, 54231, 51220; UDP 54230)
  - start-up waits for the map server's "ready to work" line (5 to 90 seconds depending on zone loading and
    antivirus scanning); no crashes in the following 25 seconds
  - the classic settings reach the server (`XI_MAIN_*` logged as applied) and all 114 `era/lua` zone overrides
    apply with every zone loaded (they were skipped with `--lazy`, hence classic mode no longer uses it)
  - account creation over the login protocol with TLS 1.3, which Windows 10's own TLS can't do (hence BouncyCastle)
  - Ctrl+C shutdown of all five programs in 1-2 seconds, then an automatic backup and a clean database stop
- **Database end-to-end**, using the real portable MariaDB 12.3.3 and LandSandBoat's real SQL
  (commit `f038f1e`):
  - download and hash check, `mariadb-install-db`, start and clean shutdown
  - all 120 SQL files imported, including 9 triggers, in about 30 seconds
  - account creation with a bcrypt hash that verifies
  - the LAN zone-address update (299 of 300 zones; the disabled zone untouched)
  - export → wipe → import of a character with job, level and mission variables, including clearing stray
    rows and switching the login account
- **Game era switching** against real LandSandBoat data (commit `7b39a67`): a classic import applies the
  era data packs; switching to modern reloads clean game data (abilities, spells, recipes and skill ranks
  change); switching back reproduces the classic data checksum-for-checksum; characters survive both switches,
  with a backup before each. Two stale upstream statements in the `abyssea` pack are skipped and logged.
- **Setup wizard** steps 1-3 on a real install: the game folder was found automatically, the registry check
  passed, the out-of-date client was flagged, and the Radmin VPN address was detected and suggested.
- **Single-file publish**: `LocalXI.exe` (about 63 MB) starts on a PC without the .NET runtime installed.
- **Visual C++ runtime** detection, and the pinned Microsoft installers' hashes and signatures.

## Not yet verified

These need the game client:

- [ ] Ctrl+C shutdown saves a logged-in character (shutdown itself is verified, with nobody online)
- [ ] Classic era in-game: level cap 75, later-expansion areas closed
- [ ] Close the game → automatic backup → server stop
- [ ] Modifiers changes as seen in game (gil, items, job levels, fame, quest log, home points, EXP rate,
  storage sizes and the Mog Locker, learned spells and trusts, GM mode and the New Adventurer icon, sub job,
  Dual Wield, weapon skills, maps). The Judge's outfit has been worn in game.
- [ ] Window modes in game: borderless windowed (0034 = 2) is a borderless window of the chosen size, borderless
  fullscreen (0034 = 3) covers the screen (the client's documented names for 2 and 3 are swapped)
- [ ] Interface size in game: a smaller menu resolution (0037/0038) makes the menus bigger
- [ ] Windows key in game with Ashita's keyboard.windowskeyenabled = 1 (Start menu, Windows+Shift+arrows to
  move the window to another monitor)
- [ ] Firewall rules: friends connect after **Allow friends through Windows Firewall**
- [ ] On a PC where the game closes as soon as it starts: the message, the Ashita log on the Logs page, and the
  server left running
- [ ] **Turn on DirectPlay** on a PC where it's off (Windows permission prompt, then DISM)
- [ ] Registry repair on a copied install (install folders and COM classes), then the game starts
- [ ] Visual C++ runtime install on a clean Windows install
- [ ] Each addon on the Addons page loading and working in game (including the Nameplate port), and a real texture
  pack through XIPivot
- [ ] In game: the server name and welcome message, movement speed, sub job levels, weapon skill damage, riding
  mounts in a classic world, and Low memory mode with players moving between zones
- [ ] Controllers in game: Xbox, DualShock 4 and DualSense (direct and through Steam Input), Switch and Switch 2 Pro
  through Steam Input (the button numbers come from Ashita's documentation, not from testing each controller)
- [ ] Seasonal event decorations and NPCs in game
- [ ] **Linux and Steam Deck**: nothing of LocalXI has run under Wine or Proton yet (see [LINUX.md](LINUX.md))

## Manual end-to-end checklist

1. Update FINAL FANTASY XI through PlayOnline. This needs one sign-in to Square Enix's official servers first
   (see the README's "You bring the game").
2. Build or download `LocalXI.exe` (the server package is already published and pinned).
3. Fresh run → Solo → finish setup → **Play** → create a character → walk into another zone → close the game.
   Expect: the Logs page shows all five programs starting, the game reaches the character screen, and on close
   a new `auto-*.xisave` appears in Backups.
4. **Saves → Export**, then on a second PC (or after **Run setup again** in a new portable folder) **Import**.
   Expect the character to be there with the same items and position.
5. **Network → Host for friends** → pick the Radmin address → allow firewall → **Play**. On a second PC:
   **Join a friend** → host's address → Test connection → finish setup → **Play**.

Tip: to test without touching your real data, drop a `portable.txt` next to the exe.
