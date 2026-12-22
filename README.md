# LocalXI

**Your own FINAL FANTASY XI private server, on your own PC, in a few clicks.**

LocalXI is a launcher for Windows that sets up and runs a [LandSandBoat](https://github.com/LandSandBoat/server)
server and starts the game through [Ashita](https://www.ashitaxi.com) for you. No compiling, no database setup,
no config files. Play solo, host a world for friends on your home network or over Radmin VPN, or join a
friend's world. Your characters are saved on your PC and can be carried to another PC as a single file.

> **Status: early development.** Setup, the database, the full LandSandBoat server (from this repo's
> published package), accounts, save files, and logging in and playing are tested on real PCs. **Multiplayer
> works:** two players on two PCs have played together in one world, one hosting and one joining over Radmin VPN.
> See [docs/TESTING.md](docs/TESTING.md).

## What you need

- Windows 10 or 11, 64-bit, or Linux / Steam Deck through Wine or Proton (experimental, see
  [docs/LINUX.md](docs/LINUX.md))
- Your own FINAL FANTASY XI install (see below), updated to at least the version the sidebar names (for this
  build, 30261006_0, from 6 October 2026)
- About 2 GB of disk space for LocalXI, plus the game
- Memory: 8 GB is enough to join a friend; **16 GB recommended to host or play solo** (the server keeps every
  zone loaded, about 3 GB on its own). With 8 GB or less, turn on **Settings → Server → Low memory
  mode**: the server then starts at about 120 MB (boats and ferries don't run then, and some classic rules
  kept in zone scripts don't apply)

## You bring the game

LocalXI contains **no Square Enix files** and never downloads any. You need FINAL FANTASY XI installed
yourself from Square Enix's official installer, and **updated to the current version**. The server follows the
current retail game, so an old install will have problems.

**Updating the game needs one sign-in to Square Enix's official servers.** The official installer stops at
April 2019, and PlayOnline won't offer FINAL FANTASY XI under *Check Files* until the game has connected to the
official servers once. Any of these works:

- an existing or past FFXI account
- a newly bought copy (it includes 30 days of play)
- Square Enix's free trial
- a "Return Home to Vana'diel" campaign, when Square Enix lets former players back in for free

After that one sign-in, **PlayOnline → Check Files → FINAL FANTASY XI** updates the game whenever needed,
even if the subscription has lapsed. This follows LandSandBoat's own
[client setup guide](https://github.com/LandSandBoat/server/wiki/Client-Setup-Windows). LocalXI doesn't support
ways around it.

On Windows 10, also turn on **DirectPlay** (*Turn Windows features on or off → Legacy Components*).

## Getting started

1. Download `LocalXI.exe` from the [latest release](../../releases/latest). It's a single file and needs
   nothing else installed.
2. Run it and follow the four-step setup:
   - **How do you want to play?** Solo, host for friends, or join a friend.
   - **Where is the game installed?** Usually found automatically. If Windows doesn't know where the game is
     (common when it was copied from another PC), press **Fix registry**.
   - **Your login.** A username and password for *your* server. This is not your Square Enix account.
   - **Setup.** Downloads the server, database and loader (a few hundred MB, once), then loads the game data.
3. Press **Play**.

The server starts when you press Play and stops, with an automatic backup, when you close the game.

## Classic or modern

New worlds play like the **classic level-75 era**: the original game plus Rise of the Zilart, Chains of
Promathia, Treasures of Aht Urhgan and Wings of the Goddess (with its add-on scenarios), and the old-style
rules. Later systems such as Abyssea, Adoulin, Records of Eminence and the Mog Garden are switched off. This
uses LandSandBoat's own era support: its content restrictions, the `era/lua` rule modules and the `era/sql` data packs.

Prefer today's game? **Settings → Game era → Modern** (level 99, every expansion). Switching reloads the game
data the next time you press Play. Your characters are kept and backed up first.

## Playing with friends

**Same house:** choose *Host for friends* and pick your home network address. Friends choose *Join a
friend* and type that address.

**Over the internet with [Radmin VPN](https://www.radmin-vpn.com):**

1. Everyone installs Radmin VPN. The host creates a network and friends join it.
2. The host chooses *Host for friends*, picks the **Radmin VPN - 26.x.x.x** address, and presses
   **Allow friends through Windows Firewall** on the Network page.
3. Friends choose *Join a friend* and enter the host's 26.x.x.x address. LocalXI creates their account on the
   host's server automatically.

Hamachi, ZeroTier and Tailscale work the same way. More detail: [docs/LAN-PLAY.md](docs/LAN-PLAY.md).

## Taking your characters to another PC

**Saves → Export save** writes one `.xisave` file containing every character on the PC: levels, jobs, items,
Mog House, quests, missions and story progress. Copy it to the other PC (USB stick, cloud drive, Discord) and
use **Saves → Import save** there. Your current characters are backed up automatically before an import, so it
can always be undone.

Automatic backups are kept in `Documents\LocalXI\Backups`; exports go to `Documents\LocalXI\Saves`.

## Changing characters

The **Modifiers** page edits the characters on your own world, one character at a time:

| Tab | What it does |
|---|---|
| Inventory | Set gil; search every item in the game and add it; remove items (not ones being worn) |
| Jobs | Set job levels and unlock jobs (up to 75 in classic mode) |
| Crafting | Set Fishing and every craft's skill level, with the matching guild rank (up to 100 in classic mode) |
| Abilities | Unlock the sub job, give the character Dual Wield on every job, learn every quest, relic, mythic and empyrean weapon skill, and unlock every map and every mount |
| Fame | Set fame level 1–9 for San d'Oria, Bastok, Windurst and Norg |
| Quests | Set any quest to not started, accepted or completed (the quest log only; no rewards) |
| Home points | Register every home point crystal at once, so you can warp between them straight away |
| Storage | Unlock every storage container at 80 slots: Gobbie bag, Mog Safe and Safe 2, Mog Locker, Satchel, Sack, Case and Wardrobes |
| Magic | Learn every White Magic, Black Magic, Blue Magic, Ninjutsu, song, summon and Geomancy spell (pick which), and every trust |
| GM and icons | Make the character a GM (level 0–5) to use LandSandBoat's `!` chat commands, switch GM mode, the New Adventurer "?" icon or the mentor icon (only a look, which others see too), and add the Judge's outfit |

The same page sets the **EXP rate** (×1 to ×10) and **weapon skill damage** (×1 to ×3). They apply to the whole
world, because LandSandBoat has one setting for everyone.

Changes are saved straight into the database, so the server has to be stopped while you make them (the page
offers to stop it). Everything is backed up automatically before the first change each session.

Step-by-step guide, including how to undo changes and a list of handy GM commands:
[docs/MODIFIERS.md](docs/MODIFIERS.md).

## Addons and texture packs

The **Addons** page picks the Ashita addons and plugins that load with your game. They change how the game looks
and works on your PC only; the server and your friends' games aren't affected.

- **Comes with Ashita:** Aspect, BluCheck, BluMon, BluSets, CFHBlock, Checker, CleanCS, Craftmon, Debuff,
  Distance, Equipmon, FPS, Freemem, InstantChat, Mapdot, Minimap, Minimapmon, NoName (hides your own name),
  Sexchange, Thirdparty, Timestamp and TParty. Draw distance (1 to 20) and **Always run at 60 frames a second**
  are on **Settings → Display**.
- **Downloaded from the author's GitHub page**, at the newest version, when you tick one and press **Save
  addons**: AMANTracker, CrystalBuff, EasyTH, FancyChat, FancyCompass, FancyTrusts, FindAll, MobDB, Nameplate,
  NoLock, Shorthand, Skillchains (Chains), Statustimers, tHotBar, XICamera, XIUI, xiv1ui (a FINAL FANTASY XIV 1.0
  style interface; brings Nameplate along), XIVBar, XivParty and Zonename.
  **Check for updates** fetches newer versions; tick **Keep this version** on any you'd rather leave as they are.
  These are other people's work, run inside your game; each has a **Page** button to its source. Plugins are
  checked when they download, so one built for an older Ashita is refused instead of failing in game.
- **Your own addons:** **Open addons folder** (`%LOCALAPPDATA%\LocalXI\Custom Addons`), drop in an Ashita v4
  addon folder or plugin `.dll`, press **Refresh** and tick it. LocalXI checks each one and says why it can't load
  one made for Windower or Ashita v3.
- Some often-requested addons only exist for Windower or the old Ashita v3 (FFXI Hotbar, EnemyBar2, InfoHUD,
  EquipViewer, FFXIDB's Minimap, WatchExp). The Addons page lists them with what to use instead.

**Texture packs** (such as AshenbubsHD or XI-View) load through [XIPivot](https://github.com/HealsCodes/XIPivot),
which lays them over the game's files without changing them. Tick **Use texture packs**, press **Open texture
packs folder** (`%LOCALAPPDATA%\LocalXI\Texture Packs`), put each pack in its own folder (the one holding its `ROM`
folders), press **Refresh**, tick the packs you want and put them in order: packs higher in the list win.

### ReShade (optional)

Settings → Display can download an optional **ReShade add-on**: post-processing (SMAA anti-aliasing, sharpening and
colour, or shaders of your own such as RTGI) through crosire's d3d8to9, which runs the game on Direct3D 9. Nothing is
downloaded until you press **Download & Install ReShade**, every file is checked against a pinned SHA-256, and with it
switched off the game runs on its own Direct3D 8 with none of ReShade's files in its folder. In game, **Home** opens
ReShade's menu. What you change there (depth settings, keys, the preset) is kept for the next time; it uses
ReShade's full add-on build, so depth-based shaders such as MXAO work in FFXI. If the game closes within seconds of starting with ReShade on, LocalXI offers to start again
without it. Details, and how to take the add-on out of the launcher, are in [docs/RESHADE.md](docs/RESHADE.md).

## Controllers

**Settings → Controller → Set up my controller here** sets the game's controller up from LocalXI instead of
FINAL FANTASY XI's own Gamepad Config tool: pick **Xbox**, **PlayStation 4**, **PlayStation 5**, **Nintendo
Switch Pro** or **Switch 2 Pro**, and the buttons are laid out for it (confirm with the bottom button, or the right
one for Nintendo's A). **Change buttons** moves any action to another button. Vibration, inverted camera and
playing with the window in the background are switches on the same page. PlayStation controllers work directly or
through Steam Input / DS4Windows; Nintendo controllers need Steam Input (or BetterJoy for the Switch 1 Pro
Controller), which makes them act like an Xbox controller.

## Your world's settings

**Settings → Server** also sets, for everyone on your world, the next time the server starts:

- **Server name** (up to 15 letters) and a **welcome message** shown in chat after logging in
- **Movement speed**, from normal up to three times as fast (speed gear and Flee still add to it)
- **Sub job level**: half the main job's level as normal, two thirds, or the same as the main job (75/75, 99/99)
- **Low memory mode**, for PCs with 8 GB or less (see [What you need](#what-you-need))

**World rules**, on the same card, are made for playing alone or with a few friends:

- **Notorious monsters**: how often a placeholder pops its notorious monster (up to always) and the cooldown
  between pops (down to none)
- **Monster respawn time**, from normal down to 10%
- **Treasure**: casket chance, the wait before other coffers and chests hold loot again, and a Treasure Hunter
  bonus for every character
- **Skill-ups**: combat and magic, and crafting, each up to ×5; **item drop rate** up to ×5
- **Gil**: from quests and from monsters, each up to ×5
- **Guild shops** that restock fully every game day, or never run out
- **Regional vendors** that sell whoever holds their region in Conquest
- **Easier Full Speed Ahead!**, the raptor ride for Mapitoto's chocobo license: twice the time, half the tiring
- **HP, MP and TP**: maximum HP and MP for monsters, notorious monsters, trusts and players (10% to 200%), and
  how fast monsters, trusts and players build TP (25% to 300%)

The EXP rate on the Modifiers page now goes up to ×10.

## Auction House Bot

A small world has an empty auction house. The **AH Bot** page turns on LocalXI's own bot, which keeps items for
sale (pick the categories, how many of each and the price level) and buys what players put up, at up to its own
price, paying through the delivery box. It runs while your server does; saving applies straight away, and turning
it off takes its unsold items down.

**Settings → Updates** can keep your current server, or your current Ashita and xiloader, when a newer LocalXI
ships newer ones. LocalXI never updates anything on its own otherwise, and addons only update when you ask.

## Themes and the blog

The **Themes** page switches the launcher between its default colours, **Christmas** (pine green and holly red),
**Halloween** (dark purple and pumpkin orange) and **PlayOnline** (the PlayOnline Viewer's glossy blue gradients, with
chrome-white, shadowed text), and can add falling snow. The choice is saved, so LocalXI opens the
same way next time; the first-time setup always uses the default look. The **Blog** page has the team's notes on the
latest build, and the Play page shows its headline beside art made for LocalXI by our community, a different piece
each time LocalXI opens.

In December, until you pick a theme or change the snow yourself, LocalXI wears the Christmas theme with snow. Once you
choose, it keeps your choice all year.

The PlayOnline theme gives all text a shadow; the other themes keep it flat.

The Themes page also turns the **PlayOnline Viewer sounds** on or off (on by default). LocalXI plays the Viewer's own
sound effects as it opens, on the left menu (hover and click, with a sound of its own for Credits), on the checkboxes of
the Addons, AH Bot, Modifiers and Settings pages, and on Play: the Play sound, then a waiting sound while the server
starts, and a chime once all five server parts are running. Another sound plays once the server has shut down after
the game closes.

The **PlayOnline Viewer music** (also on by default, with its own volume slider) plays Dolphin, Space, Jazz 1, Jungle,
Dance, Filter branch, Technorider, Tsuioku and Payload Pasific in a random order, each fading out over its last two seconds as the next fades in. It fades out once the game server
is running and fades back in, from where it paused, when you close the game. Typing in the server name, welcome
message, friend's address, gil and item search boxes has key sounds of its own too. The sounds
and music are read from the PlayOnline Viewer installed with your game (`PlayOnlineViewer\viewer\data\system\sound`
and `bgm` beside it) and decoded in memory, so nothing is copied or converted; without the Viewer the launcher stays
silent.

## Discord

While the Discord app is open, your Discord profile shows **Playing LocalXI**, with whether you're in the launcher or
in game and how you play (solo, hosting or joining, and the era); never your address or your characters. Turn it off
in **Settings → Display → Show LocalXI on my Discord profile**. ([How the team sets it up](docs/discord/README.md).)

## Seasonal events

**Settings → Server → Seasonal events** runs LandSandBoat's seasonal events on their usual dates, all year, or not
at all: the **Harvest Festival** (October 20 to November 1), the **Starlight Celebration** (December) and the
**Egg Hunt Egg-stravaganza** (April 6 to 17). Changes apply the next time the server starts.

What each looks like in LandSandBoat: the Starlight Celebration decorates the three nations' cities and adds its
event NPCs; the Harvest Festival only dresses some city NPCs in Halloween costumes and turns on trading treats to
them, so it is easy to miss. With zones loaded on demand (low memory mode, or the
modern-era option), a city's Starlight
decorations appear the first time someone enters it.

## Linux and Steam Deck

LocalXI runs in the same Wine or Proton prefix as the game (Lutris, Bottles, Steam). It notices Wine and skips the
Windows-only steps. This is new and **not yet tested on Linux**; see [docs/LINUX.md](docs/LINUX.md) for the steps
and what to report.

## Troubleshooting

| Problem | Try |
|---|---|
| The game doesn't open | Approve the Windows permission prompt when you press Play (Ashita needs administrator rights to start the game). Then check Settings → **Fix registry**. |
| "Your game files are older than this server expects" | Update the game in PlayOnline (*Check Files → FINAL FANTASY XI*). If FINAL FANTASY XI isn't in that list, the game hasn't signed in to Square Enix's servers yet; see [You bring the game](#you-bring-the-game). |
| Friends can't connect | Network → **Allow friends through Windows Firewall**. Check you're both in the same Radmin network and that the host picked the Radmin address. Friends can use **Test connection**. |
| The game closes as soon as it starts (the loader window says "Closing...") | LocalXI shows what it found and copies Ashita's log for that launch to the Logs page, including how far the game's start-up got (window, Direct3D 8, graphics device, input), and leaves the server running for another try. Check, in order: **Turn on DirectPlay** on the Play page if it's shown; Settings → Display → **Windowed**; untick **Start the game through Ashita** to see whether Ashita is the cause; update the graphics driver. If it keeps happening, send the Logs page. |
| The map server stops at "loading items" with "No mapping for the Unicode character exists in the target multi-byte code page" | Fixed in LocalXI 0.3.1: it happened when Windows' *language for non-Unicode programs* is Japanese, Chinese, Korean, Greek and others, as 44 item names have symbols (♂, ♀, ♪). LocalXI now tells the server programs to use UTF-8 for those names. On older versions, Windows' *Beta: Use Unicode UTF-8 for worldwide language support* option (Region → Administrative → Change system locale) also works around it. |
| No boat at Selbina, Mhaura or another port | Settings → Server: untick **Low memory mode** and **Modern era: load zones on demand**. LandSandBoat only sets boats up for zones loaded when the server starts. Newer LocalXI versions start with zone-on-demand off. |
| Merits stop at 3 or 4 upgrades in a modern world, or merit mode can't be switched on | Update LocalXI: older versions gave modern worlds the classic (Treasures of Aht Urhgan) merit limits. Merit mode needs a level-75 job and the Limit Breaker key item, which LocalXI now gives on login to any character whose level cap is 75 or more. |
| Brenton won't talk to you for Life on the Frontier (Adoulin mission 1-6) | Update LocalXI. LandSandBoat doesn't have Adoulin coalition assignments (imprimaturs) yet, so the mission could never start; LocalXI now lets it and the later imprimatur-gated missions through. |
| "Ports are already in use" | Another FFXI server or launcher is running. Close it. |
| The Windows key does nothing in game | Settings → Display → **Let the Windows key work while the game is open** (on by default; needs Ashita). Windows+Shift+Left/Right then moves the game to another monitor. |
| An addon misbehaves or the game crashes after adding one | Untick it on the Addons page. Heavy HD texture packs can run the 32-bit game out of memory; try fewer packs. |
| "Failed to load plugin 'nameplate'. Plugin is missing required exports." | LocalXI 0.2.0 downloaded a Nameplate built for an older Ashita. Update LocalXI: on the next Save or Play it replaces it with the Ashita 4.3 build. |
| The controller does nothing | Settings → Controller: check the controller type, and for PlayStation controllers whether **Steam Input or DS4Windows** is ticked. Untick **Set up my controller here** to go back to the game's own Gamepad Config tool. |
| Anything else | The **Logs** page shows everything the server and database print. |

## How it works

| Piece | What it does | Where it comes from |
|---|---|---|
| [LandSandBoat](https://github.com/LandSandBoat/server) | The game server | Built for Windows by this repo's GitHub Actions |
| [MariaDB](https://mariadb.org) | Stores the world and your characters | Official portable zip, pinned and hash-checked |
| [Ashita v4](https://www.ashitaxi.com) | Starts the game client | Official release, pinned and hash-checked |
| [xiloader](https://github.com/LandSandBoat/xiloader) | Connects the client to the server | Official release, pinned and hash-checked |
| [Python](https://www.python.org) + MariaDB connector | Converts your characters when a LocalXI update brings a newer server (LandSandBoat's own migrations) | Official embeddable Python and PyPI packages, pinned and hash-checked; private to LocalXI |
| Visual C++ runtime | Needed by the above | Microsoft, installed only if missing |

Nothing is installed system-wide apart from the Visual C++ runtime, the PlayOnline registry fix and firewall
rules (each only if needed, each behind a Windows permission prompt). Everything else lives in
`%LOCALAPPDATA%\LocalXI`. Put a file named `portable.txt` next to `LocalXI.exe` to keep everything beside it
instead.

Details: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/SAVE-FORMAT.md](docs/SAVE-FORMAT.md).

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```
dotnet build LocalXI.slnx
dotnet test tests/LocalXI.Core.Tests
dotnet run --project src/LocalXI.App
```

Single-file release build:

```
dotnet publish src/LocalXI.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

| Folder | Contents |
|---|---|
| `src/LocalXI.Core` | Everything that isn't UI: downloads, database, server processes, accounts, saves, networking |
| `src/LocalXI.App` | The WPF launcher (setup wizard, Play, Saves, Modifiers, Addons, Network, Settings, Logs) |
| `tests/LocalXI.Core.Tests` | Unit tests |
| `components.json` | Pinned versions and SHA-256 hashes of everything the launcher downloads |
| `.github/workflows` | Launcher CI/release, and the LandSandBoat Windows build |

Team: Seamus, River, Claude

Publishing releases (including the first server package): [docs/RELEASING.md](docs/RELEASING.md).

## Legal

LocalXI is free software under the [GPL-3.0](LICENSE), like LandSandBoat, Ashita and xiloader. It is a fan
project, not affiliated with or endorsed by Square Enix. FINAL FANTASY is a registered trademark of Square Enix
Holdings Co., Ltd. Running a private server is against Square Enix's terms of service for the official game;
LocalXI is a non-commercial hobby project and must never be sold or used to charge for play.
