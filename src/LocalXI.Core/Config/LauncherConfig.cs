namespace LocalXI.Core.Config;

public enum PlayMode
{
    /// <summary>Server and game on this PC, reachable only from this PC.</summary>
    Solo,

    /// <summary>Server on this PC, reachable by friends over LAN or a VPN such as Radmin.</summary>
    Host,

    /// <summary>No local server; connect to a friend who is hosting.</summary>
    Join,
}

public enum GameEra
{
    /// <summary>The level-75 era up to Wings of the Goddess, like classic-era community servers.</summary>
    Classic75,

    /// <summary>Current retail rules: level 99 and every expansion.</summary>
    Modern,
}

/// <summary>Values match the game's own registry setting 0034 (see Ashita docs for [ffxi.registry]).</summary>
/// <summary>
/// The game's window modes, as the value of ffxi.registry 0034. Its documented names for 2 and 3 are swapped in the
/// official client (Ashita's configuration docs): 2 gives a borderless window of the chosen size, 3 a borderless
/// window covering the screen. These names describe what the game actually does.
/// </summary>
public enum WindowMode
{
    Fullscreen = 0,
    Windowed = 1,
    BorderlessWindowed = 2,
    BorderlessFullscreen = 3,
}

public sealed class LauncherConfig
{
    public int SchemaVersion { get; set; } = 1;
    public bool SetupComplete { get; set; }
    public PlayMode Mode { get; set; } = PlayMode.Solo;
    public string? FfxiPath { get; set; }
    public DatabaseSettings Database { get; set; } = new();
    public AccountSettings Account { get; set; } = new();
    public HostSettings Host { get; set; } = new();
    public JoinSettings Join { get; set; } = new();
    public GameWindowSettings Window { get; set; } = new();
    public GamepadSettings Gamepad { get; set; } = new();
    public AddonSettings Addons { get; set; } = new();

    /// <summary>
    /// Start the game through Ashita (addons, window settings). Off means xiloader starts it alone, for when a
    /// Square Enix update has broken Ashita until a newer version is pinned.
    /// </summary>
    public bool UseAshita { get; set; } = true;
    public ServerOptions Server { get; set; } = new();
    public BackupSettings Backups { get; set; } = new();
    public UpdateSettings Updates { get; set; } = new();

    /// <summary>Discord Rich Presence: "Playing LocalXI" on the user's Discord profile while Discord is open.</summary>
    public bool ShowOnDiscord { get; set; } = true;

    /// <summary>How the launcher looks (the Themes page).</summary>
    public AppearanceSettings Appearance { get; set; } = new();

    /// <summary>The optional ReShade add-on (Settings, Display box).</summary>
    public ReShadeSettings ReShade { get; set; } = new();

    public bool RunsLocalServer => Mode != PlayMode.Join;
}

public enum LauncherTheme
{
    Default,
    Christmas,
    Halloween,
    PlayOnline,
}

public sealed class AppearanceSettings
{
    public LauncherTheme Theme { get; set; } = LauncherTheme.Default;

    /// <summary>Snow falling over the launcher window.</summary>
    public bool Snow { get; set; }

    /// <summary>
    /// The PlayOnline Viewer's sound effects on the launcher's menus, checkboxes and Play button, read from the player's
    /// own PlayOnline install. Silent when the Viewer isn't found.
    /// </summary>
    public bool PlayOnlineSounds { get; set; } = true;

    /// <summary>
    /// The PlayOnline Viewer's background music, shuffled, from the player's own PlayOnline install. It fades out while the
    /// game server runs.
    /// </summary>
    public bool PlayOnlineMusic { get; set; } = true;

    /// <summary>The music's volume, 0 to 100.</summary>
    public int MusicVolume { get; set; } = 50;

    /// <summary>
    /// The user has picked a theme or turned the snow on or off on the Themes page. Until then the launcher dresses
    /// for the season: Christmas with snow in December.
    /// </summary>
    public bool Chosen { get; set; }

    /// <summary>The theme and snow to show on the given day.</summary>
    public (LauncherTheme Theme, bool Snow) Effective(DateTime today) =>
        !Chosen && today.Month == 12 ? (LauncherTheme.Christmas, true) : (Theme, Snow);
}

public sealed class DatabaseSettings
{
    public const int DefaultPort = 3307;

    public int Port { get; set; } = DefaultPort;
    public string RootPassword { get; set; } = "";
    public string Name { get; set; } = "xidb";
}

/// <summary>The game account the launcher logs in with (an account on the LandSandBoat server, not Square Enix).</summary>
public sealed class AccountSettings
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public sealed class HostSettings
{
    /// <summary>The address friends connect to, e.g. a Radmin VPN 26.x.x.x address or a LAN 192.168.x.x address.</summary>
    public string AdvertisedIp { get; set; } = "";
}

public sealed class JoinSettings
{
    public string ServerAddress { get; set; } = "";
}

public sealed class GameWindowSettings
{
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public WindowMode Mode { get; set; } = WindowMode.Windowed;

    /// <summary>How big the game's menus and text are drawn, in percent (100 = the window's own resolution).</summary>
    public int UiScale { get; set; } = 100;

    /// <summary>
    /// Let the Windows key work while the game has focus (Start menu, Win+Shift+arrows to move the window to another
    /// monitor). The game blocks it; Ashita's keyboard.windowskeyenabled lets it through.
    /// </summary>
    public bool WindowsKey { get; set; } = true;
}

/// <summary>A texture pack folder for XIPivot, in load order, with whether it's switched on.</summary>
public sealed record TexturePack(string Name, bool Enabled);

/// <summary>The Addons page: which addons and plugins load with the game, and XIPivot's texture packs.</summary>
public sealed class AddonSettings
{
    /// <summary>Addon ids (see <c>AddonManager.Catalog</c>) to load at start-up.</summary>
    public List<string> Enabled { get; set; } = [.. Game.AddonManager.Defaults];

    public bool PivotEnabled { get; set; }

    /// <summary>Texture packs in load order; the first one wins when two replace the same file.</summary>
    public List<TexturePack> TexturePacks { get; set; } = [];

    /// <summary>Downloaded addons kept at the version on this PC: Check for updates leaves them alone.</summary>
    public List<string> Held { get; set; } = [];

    /// <summary>
    /// DrawDistance's world and character distance (1-20), or 0 to leave the game's own. Chosen on the Settings page;
    /// any distance loads the DrawDistance addon.
    /// </summary>
    public int DrawDistance { get; set; }

    /// <summary>Always run at 60 frames a second: loads the FPS addon and sets its divisor to 1 (Settings page).</summary>
    public bool Fps60 { get; set; }

    /// <summary>The player's own addons that are ticked, by <c>CustomAddonEntry.Key</c> (Custom Addons folder).</summary>
    public List<string> Custom { get; set; } = [];

    /// <summary>
    /// Which version of LocalXI's addon list these settings were saved with (see <c>AddonManager.Upgrade</c>). Settings
    /// from before it existed read as 0.
    /// </summary>
    public int CatalogVersion { get; set; }
}

public enum ControllerType
{
    Xbox,
    PlayStation4,
    PlayStation5,
    SwitchPro,
    Switch2Pro,
}

/// <summary>Controller settings LocalXI writes for the game through Ashita (see <c>Gamepad</c>).</summary>
public sealed class GamepadSettings
{
    /// <summary>
    /// Off leaves the controller to FINAL FANTASY XI's own Gamepad Config tool, as before LocalXI had these settings.
    /// </summary>
    public bool Managed { get; set; }

    public bool Enabled { get; set; } = true;
    public ControllerType Type { get; set; } = ControllerType.Xbox;

    /// <summary>
    /// A PlayStation controller run through Steam Input or DS4Windows, which present it as an Xbox controller.
    /// Nintendo controllers always go that way (Steam Input or BetterJoy): Windows has no usable driver of its own.
    /// </summary>
    public bool ThroughSteamInput { get; set; }

    /// <summary>Confirm with the right face button (Nintendo's A, the Japanese PlayStation layout) instead of the bottom one.</summary>
    public bool ConfirmOnRight { get; set; }

    public bool Vibration { get; set; } = true;
    public bool WorksInBackground { get; set; }
    public bool InvertCamera { get; set; }

    /// <summary>Buttons the player changed, by padsin000 slot; anything not listed uses the controller's layout.</summary>
    public Dictionary<int, int> Buttons { get; set; } = [];
}

public sealed class ServerOptions
{
    public GameEra Era { get; set; } = GameEra.Classic75;

    /// <summary>Combat EXP multiplier for the whole world (LandSandBoat has no per-character rate).</summary>
    public double ExpRate { get; set; } = 1.0;

    /// <summary>
    /// Load zones on demand in a modern world: much faster start-up and less memory. Off by default: the
    /// server sets boats up only for zones loaded at start-up, so with this on no ferry ever runs. (It replaces
    /// "lazyZones", which was on by default, so every world starts with it off again.)
    /// </summary>
    public bool LoadZonesOnDemand { get; set; }

    /// <summary>Let clients older than the server's expected version log in (they may see glitches).</summary>
    public bool AllowOlderClients { get; set; }

    public bool StopWhenGameCloses { get; set; } = true;

    /// <summary>Developer option: run a LandSandBoat build from this folder instead of the downloaded package.</summary>
    public string? OverrideDirectory { get; set; }

    public SeasonalEventSettings Events { get; set; } = new();

    /// <summary>The name shown for the server in the game (15 characters at most), or null for LandSandBoat's own.</summary>
    public string? ServerName { get; set; }

    /// <summary>The message players see in chat after logging in, or null for LandSandBoat's own.</summary>
    public string? WelcomeMessage { get; set; }

    /// <summary>Player movement speed in percent of the game's normal speed.</summary>
    public int SpeedPercent { get; set; } = 100;

    /// <summary>Sub job level against the main job's: 1 half (retail), 2 two thirds, 3 the same level.</summary>
    public int SubJobRatio { get; set; } = 1;

    /// <summary>Weapon skill damage multiplier for the whole world.</summary>
    public double WeaponSkillPower { get; set; } = 1.0;

    /// <summary>
    /// Load zones on demand in the classic era too, for PCs with little memory. Classic rules that live in zone
    /// scripts then don't apply (see EraPresets.AllowsLazyZones).
    /// </summary>
    public bool LowMemory { get; set; }

    /// <summary>The world rules on the Settings page (monsters, treasure, skills, shops).</summary>
    public WorldRules Rules { get; set; } = new();

    /// <summary>LocalXI's auction house bot (its own page).</summary>
    public AuctionBotSettings AuctionBot { get; set; } = new();
}

public sealed class AuctionBotSettings
{
    public bool Enabled { get; set; }

    /// <summary>Keep items for sale on the auction house.</summary>
    public bool SellItems { get; set; } = true;

    /// <summary>Which categories the bot keeps stocked.</summary>
    public Server.AuctionBotCategories Categories { get; set; } = Server.AuctionBotCategories.All;

    /// <summary>How many of each item (singles, and stacks too where the item stacks) the bot keeps listed.</summary>
    public int StockPerItem { get; set; } = 2;

    /// <summary>The bot's prices, in percent of its usual (four times what an NPC pays).</summary>
    public int PricePercent { get; set; } = 100;

    /// <summary>Buy what players list, at up to the bot's own price.</summary>
    public bool BuyFromPlayers { get; set; } = true;

    /// <summary>Minutes a player's listing waits before the bot buys it.</summary>
    public int BuyAfterMinutes { get; set; } = 15;

    /// <summary>Minutes between the bot's rounds while the server runs.</summary>
    public int IntervalMinutes { get; set; } = 5;
}

public enum GuildRestock
{
    /// <summary>LandSandBoat's own: a few items back each game day, and what other players sell.</summary>
    Normal,

    /// <summary>Every item the guild normally keeps is back to full each game day.</summary>
    FullEachDay,

    /// <summary>Every item the guild sells is always on the shelf and never runs out.</summary>
    NeverRunOut,
}

/// <summary>
/// Server-wide rules for players on their own or in small groups. Each one's default is LandSandBoat's own, and
/// LocalXI only touches a setting that's been changed.
/// </summary>
public sealed class WorldRules
{
    /// <summary>Multiplier on the chance a "lottery" notorious monster pops instead of its placeholder; -1 always pops it.</summary>
    public double NmSpawnChance { get; set; } = 1.0;

    /// <summary>Multiplier on the time before a lottery notorious monster can pop again (0 = no wait).</summary>
    public double NmCooldown { get; set; } = 1.0;

    /// <summary>Respawn time of every ordinary monster, in percent of its own.</summary>
    public int RespawnPercent { get; set; } = 100;

    /// <summary>Chance a defeated monster leaves a treasure casket (0.1 on retail).</summary>
    public double CasketRate { get; set; } = 0.1;

    /// <summary>The wait after a coffer or chest is opened before others in the area hold loot, in percent of retail's.</summary>
    public int CofferWaitPercent { get; set; } = 100;

    /// <summary>Multiplier on the chance of a combat or magic skill-up.</summary>
    public double SkillUpRate { get; set; } = 1.0;

    /// <summary>Multiplier on the chance of a crafting skill-up.</summary>
    public double CraftSkillUpRate { get; set; } = 1.0;

    /// <summary>Multiplier on item drop rates.</summary>
    public double DropRate { get; set; } = 1.0;

    /// <summary>Treasure Hunter levels every character gets on top of their own.</summary>
    public int TreasureHunterBonus { get; set; }

    /// <summary>Multiplier on gil from quests.</summary>
    public double QuestGilRate { get; set; } = 1.0;

    /// <summary>Multiplier on gil dropped by monsters.</summary>
    public double MonsterGilRate { get; set; } = 1.0;

    public GuildRestock GuildRestock { get; set; } = GuildRestock.Normal;

    /// <summary>Regional vendors sell whatever nation holds their region in Conquest.</summary>
    public bool RegionalVendorsAlwaysOpen { get; set; }

    /// <summary>Full Speed Ahead! (the raptor ride for the chocobo mount): more time and a slower-tiring raptor.</summary>
    public bool EasyFullSpeedAhead { get; set; }

    // Strength, in percent of normal. HP and MP for monsters, notorious monsters and trusts, and TP gain for all but
    // notorious monsters, are LandSandBoat settings (map.lua); player HP and MP are LocalXI's world rules module.
    public int MonsterHpPercent { get; set; } = 100;
    public int MonsterMpPercent { get; set; } = 100;
    public int MonsterTpPercent { get; set; } = 100;
    public int NmHpPercent { get; set; } = 100;
    public int NmMpPercent { get; set; } = 100;
    public int TrustHpPercent { get; set; } = 100;
    public int TrustMpPercent { get; set; } = 100;
    public int TrustTpPercent { get; set; } = 100;
    public int PlayerHpPercent { get; set; } = 100;
    public int PlayerMpPercent { get; set; } = 100;
    public int PlayerTpPercent { get; set; } = 100;
}

/// <summary>Updates LocalXI makes when a newer LocalXI release pins newer versions of what it downloads.</summary>
public sealed class UpdateSettings
{
    /// <summary>Keep the installed LandSandBoat server (and its game data) instead of updating it.</summary>
    public bool HoldServer { get; set; }

    /// <summary>Keep the installed Ashita and xiloader instead of updating them.</summary>
    public bool HoldClient { get; set; }
}

public enum EventMode
{
    /// <summary>The event runs on its real-world dates, as on retail.</summary>
    UsualDates,
    AlwaysOn,
    Off,
}

public sealed class SeasonalEventSettings
{
    public EventMode HarvestFestival { get; set; } = EventMode.UsualDates;
    public EventMode StarlightCelebration { get; set; } = EventMode.UsualDates;
    public EventMode EggHunt { get; set; } = EventMode.UsualDates;
}

public sealed class BackupSettings
{
    public bool OnGameExit { get; set; } = true;
    public int Keep { get; set; } = 10;
}
