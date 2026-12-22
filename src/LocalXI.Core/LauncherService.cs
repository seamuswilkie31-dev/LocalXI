using System.Net.Http.Headers;
using LocalXI.Core.Components;
using LocalXI.Core.Config;
using LocalXI.Core.Database;
using LocalXI.Core.Game;
using LocalXI.Core.Logging;
using LocalXI.Core.Network;
using LocalXI.Core.Saves;
using LocalXI.Core.Server;
using LocalXI.Core.Util;

namespace LocalXI.Core;

/// <summary>Everything the UI can ask the launcher to do, in one place.</summary>
public sealed class LauncherService : IAsyncDisposable
{
    private const string MetaTable = "localxi_meta";

    private LsbServer? _server;
    private ServerPackage? _package;
    private GameCatalog? _catalog;
    private bool _backedUpForEdits;
    private CancellationTokenSource? _auctionBot;

    public LauncherService(AppPaths paths)
    {
        Paths = paths;
        Paths.EnsureCreated();
        Config = ConfigStore.Load(paths.ConfigFile);
        Manifest = ComponentManifest.LoadEmbedded();
        Logs = new LogHub();

        Http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        Http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LocalXI", AppVersion));

        Installer = new ComponentInstaller(paths, Http, Manifest.Repository);
        MariaDb = new MariaDbServer(paths, Logs);
        Game = new GameLauncher(paths);
        Addons = new AddonManager(paths, Http);
        if (AddonManager.Upgrade(Config.Addons) && File.Exists(paths.ConfigFile))
        {
            SaveConfig();
        }
    }

    public static string AppVersion => typeof(LauncherService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public AppPaths Paths { get; }
    public LauncherConfig Config { get; }
    public ComponentManifest Manifest { get; }
    public LogHub Logs { get; }
    public HttpClient Http { get; }
    public ComponentInstaller Installer { get; }
    public MariaDbServer MariaDb { get; }
    public GameLauncher Game { get; }
    public AddonManager Addons { get; }

    public GameDatabase Database => new(Paths, Config.Database);

    public string ServerDirectory =>
        string.IsNullOrWhiteSpace(Config.Server.OverrideDirectory) ? Paths.ServerDir : Config.Server.OverrideDirectory;

    public ServerPackage ServerPackage => _package ??= ServerPackage.Load(ServerDirectory);

    public LsbServer Server => _server ??= CreateServer();

    public SaveManager Saves => new(Paths, Database, MariaDb, ServerPackage);

    /// <summary>Home points, quests and fame thresholds read from the installed server's scripts.</summary>
    public GameCatalog Catalog => _catalog ??= GameCatalog.Load(ServerDirectory);

    public CharacterEditor Characters => new(Database);

    /// <summary>The optional ReShade add-on (Settings, Display box).</summary>
    public LocalXI.Core.Graphics.ReShadePackageManager ReShade => new(Paths, Http);

    /// <summary>Whether the last launch had ReShade loaded, for the offer to start again without it if the game closes at once.</summary>
    public bool LastLaunchUsedReShade { get; private set; }

    public LoginClient LoginClient => LoginClient.ForXiloaderVersion(Manifest["xiloader"].Version);

    /// <summary>The address the game's loader connects to.</summary>
    public string GameServerAddress => Config.Mode switch
    {
        PlayMode.Join => Config.Join.ServerAddress,
        // The host plays through the same address as friends so the login and zone connections come from one IP.
        PlayMode.Host => Config.Host.AdvertisedIp,
        _ => "127.0.0.1",
    };

    public void SaveConfig() => ConfigStore.Save(Paths.ConfigFile, Config);

    /// <summary>Call after changing the mode, database or server folder so cached objects pick it up.</summary>
    public void Reload()
    {
        _package = null;
        _server = null;
        _catalog = null;
    }

    // ---------------------------------------------------------------- setup

    public IReadOnlyList<ComponentSpec> RequiredComponents() =>
        Manifest.ForRole(includeServer: Config.RunsLocalServer)
            .Where(c => c.Id is not ("server" or "meshes") || string.IsNullOrWhiteSpace(Config.Server.OverrideDirectory))
            .ToList();

    /// <summary>
    /// Components to download: not installed, or installed at another version than this LocalXI pins. Components the
    /// player holds (Settings > Updates) only count when they aren't installed at all.
    /// </summary>
    public IReadOnlyList<ComponentSpec> MissingComponents() =>
        RequiredComponents().Where(c => !Installer.IsInstalled(c) && !(IsHeld(c) && Installer.IsPresent(c))).ToList();

    private bool IsHeld(ComponentSpec component) => component.Id switch
    {
        "server" or "meshes" => Config.Updates.HoldServer,
        "ashita" or "xiloader" => Config.Updates.HoldClient,
        _ => false,
    };

    /// <summary>Components held at an older version than this LocalXI pins, for the Settings page to mention.</summary>
    public IReadOnlyList<ComponentSpec> HeldBack() =>
        RequiredComponents().Where(c => IsHeld(c) && Installer.IsPresent(c) && !Installer.IsInstalled(c)).ToList();

    public async Task InstallComponentsAsync(IProgress<InstallProgress>? progress, CancellationToken cancellationToken)
    {
        if (_server?.IsRunning == true)
        {
            throw new InvalidOperationException("Stop the server before updating its files.");
        }

        foreach (var component in MissingComponents())
        {
            await Installer.InstallAsync(component, progress, cancellationToken);
        }

        Reload();
    }

    /// <summary>Creates MariaDB's data folder (first run), starts it, and loads LandSandBoat's game data if that hasn't happened yet.</summary>
    public async Task PrepareDatabaseAsync(IProgress<string>? status, IProgress<ImportProgress>? import, CancellationToken cancellationToken)
    {
        if (!MariaDb.IsInitialized)
        {
            Config.Database.Port = PortProbe.FindFreeTcpPort(DatabaseSettings.DefaultPort);
            if (string.IsNullOrEmpty(Config.Database.RootPassword))
            {
                Config.Database.RootPassword = Secrets.NewPassword();
            }

            SaveConfig();
            status?.Report("Creating the database...");
            await MariaDb.InitializeAsync(Database, cancellationToken);
        }

        status?.Report("Starting the database...");
        await MariaDb.StartAsync(Database, cancellationToken);

        var era = Config.Server.Era.ToString();
        var imported = await ImportedServerVersionAsync(cancellationToken);
        var serverCurrent = imported is not null && (ServerPackage.LsbCommit is null || imported == ServerPackage.LsbCommit);
        var eraCurrent = await ReadMetaAsync("imported_era", cancellationToken) == era;
        if (serverCurrent && eraCurrent)
        {
            // Game data matches the installed server and the chosen era; player tables may still be older (a loaded save).
            await EnsureMigratedAsync(status, cancellationToken);
            return;
        }

        if (!ServerPackage.LooksValid)
        {
            throw new InvalidOperationException($"No LandSandBoat server was found in {ServerDirectory}.");
        }

        var database = Database;
        var importer = new SchemaImporter(database, MariaDb.Tool("mariadb"), ServerDirectory);
        if (imported is null)
        {
            await database.CreateDatabaseAsync(cancellationToken);
            status?.Report("Loading game data (a few minutes)...");
            await importer.ImportAllAsync(import, cancellationToken);
        }
        else
        {
            // A newer server or a different era: reload game data, keep every player table.
            status?.Report(serverCurrent ? "Switching game era - backing up your characters first..." : "Server updated - backing up your characters first...");
            await Saves.BackupAsync(serverCurrent ? "before-era-change" : "before-update", Config.Account.Username, Config.Backups.Keep, cancellationToken);
            status?.Report("Reloading game data...");
            await importer.RefreshGameDataAsync(ServerPackage.PlayerTables, import, cancellationToken);
        }

        // Era data packs edit game data in place, so they go on after every fresh load of it.
        var eraFiles = importer.EraSqlFiles(EraPresets.SqlPacks(Config.Server.Era));
        if (eraFiles.Count > 0)
        {
            status?.Report("Applying classic-era game data...");
            var skipped = await importer.ApplyEraPacksAsync(eraFiles, import, cancellationToken);
            foreach (var problem in skipped)
            {
                Logs.Add("launcher", "Skipped part of a LandSandBoat era data pack (out of date upstream): " + problem);
            }
        }

        await WriteMetaAsync("imported_server", ServerPackage.LsbCommit ?? "unknown", cancellationToken);
        await WriteMetaAsync("imported_era", era, cancellationToken);

        if (imported is null)
        {
            // A new world's player tables come straight from this server's own SQL: already in its layout.
            await WriteMetaAsync("migrated_server", ServerPackage.LsbCommit ?? "unknown", cancellationToken);
        }
        else
        {
            // Like dbtool's update: game data first, then convert the player tables to this server version.
            await EnsureMigratedAsync(status, cancellationToken);
        }
    }

    /// <summary>
    /// Converts the player tables (accounts, characters and everything they own) to the installed server's layout
    /// with LandSandBoat's own migrations; see <see cref="MigrationRunner"/>. Runs once per server version, and again
    /// after a save is loaded. Rather than start the server on half-converted data, a failure stops here.
    /// </summary>
    private async Task EnsureMigratedAsync(IProgress<string>? status, CancellationToken cancellationToken)
    {
        var current = ServerPackage.LsbCommit ?? "unknown";
        if (await ReadMetaAsync("migrated_server", cancellationToken) == current)
        {
            return;
        }

        var runner = new MigrationRunner(Paths, Database, ServerDirectory);
        if (!runner.IsAvailable)
        {
            Logs.Add("launcher", "Character data conversion skipped: the converter or the server's migrations aren't installed.");
            return;
        }

        var result = await runner.RunAsync(status, cancellationToken);
        foreach (var migration in result.Ran)
        {
            Logs.Add("launcher", "Converted character data: " + migration);
        }

        foreach (var warning in result.Warnings)
        {
            Logs.Add("launcher", warning);
        }

        if (!result.Succeeded)
        {
            foreach (var failure in result.Failed)
            {
                Logs.Add("launcher", "Character data conversion failed: " + failure);
            }

            throw new InvalidOperationException(
                "Some character data couldn't be converted to this server version, so the server wasn't started. " +
                "Your characters were backed up first (Saves page). The Logs page has the details.");
        }

        await WriteMetaAsync("migrated_server", current, cancellationToken);
    }

    /// <summary>
    /// Installs anything new in components.json (a launcher update may pin a newer server) and brings the game data
    /// up to date. Does nothing when everything is current, so it is safe to run before every Play.
    /// </summary>
    public async Task UpdateIfNeededAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (MissingComponents().Count > 0)
        {
            await InstallComponentsAsync(new InlineProgress<InstallProgress>(p => progress?.Report(p.Message)), cancellationToken);
        }

        if (Config.RunsLocalServer)
        {
            await PrepareDatabaseAsync(progress, new InlineProgress<ImportProgress>(p =>
            {
                if (p.Total > 0)
                {
                    progress?.Report($"Loading game data... {p.Done} of {p.Total}");
                }
            }), cancellationToken);
        }
    }

    /// <summary>Which server build the game data was last imported from, or null if the import never finished.</summary>
    public Task<string?> ImportedServerVersionAsync(CancellationToken cancellationToken = default) =>
        ReadMetaAsync("imported_server", cancellationToken);

    /// <summary>The launcher's own bookkeeping, kept in a small table inside the game database.</summary>
    private async Task<string?> ReadMetaAsync(string name, CancellationToken cancellationToken)
    {
        var database = Database;
        if (!await database.DatabaseExistsAsync(cancellationToken) || (await database.ExistingTablesAsync([MetaTable], cancellationToken)).Count == 0)
        {
            return null;
        }

        return await database.ScalarAsync(
            $"SELECT value FROM `{MetaTable}` WHERE name = @name",
            new Dictionary<string, object?> { ["@name"] = name },
            cancellationToken) as string;
    }

    private async Task WriteMetaAsync(string name, string value, CancellationToken cancellationToken)
    {
        var database = Database;
        await database.ExecuteAsync($"CREATE TABLE IF NOT EXISTS `{MetaTable}` (`name` VARCHAR(64) PRIMARY KEY, `value` TEXT)", cancellationToken: cancellationToken);
        await database.ExecuteAsync(
            $"REPLACE INTO `{MetaTable}` (name, value) VALUES (@name, @value)",
            new Dictionary<string, object?> { ["@name"] = name, ["@value"] = value },
            cancellationToken);
    }

    /// <summary>Creates the launcher's account on the local server, or resets its password to match the launcher's.</summary>
    public Task EnsureLocalAccountAsync(CancellationToken cancellationToken) =>
        new AccountStore(Database).EnsureAsync(Config.Account.Username, Config.Account.Password, cancellationToken);

    public async Task RepairRegistryAsync(FfxiInstallation install)
    {
        if (install.PlayOnlineViewerPath is null)
        {
            throw new InvalidOperationException("PlayOnline Viewer was not found next to the game, so the registry can't be repaired automatically.");
        }

        if (!await Elevation.RunAsync(Elevation.RepairRegistry, install.FfxiPath, install.PlayOnlineViewerPath, install.Region.ToString()))
        {
            throw new OperationCanceledException("Registry repair was cancelled at the Windows permission prompt.");
        }
    }

    public async Task InstallFirewallRulesAsync()
    {
        if (!await Elevation.RunAsync(Elevation.AddFirewallRules, ServerDirectory))
        {
            throw new OperationCanceledException("Firewall setup was cancelled at the Windows permission prompt.");
        }
    }

    // ---------------------------------------------------------------- play

    public async Task StartServerAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (!ServerPackage.LooksValid)
        {
            throw new InvalidOperationException($"The server files in {ServerDirectory} are missing or incomplete. Run setup again from Settings.");
        }

        progress?.Report("Starting the database...");
        await MariaDb.StartAsync(Database, cancellationToken);

        // Low memory mode loads zones on demand even in classic, giving up the classic rules kept in zone scripts.
        var lazy = (Config.Server.LoadZonesOnDemand && EraPresets.AllowsLazyZones(Config.Server.Era)) || Config.Server.LowMemory;

        // Only manage the module list and settings files in the downloaded server; a developer's own build keeps theirs.
        if (string.IsNullOrWhiteSpace(Config.Server.OverrideDirectory))
        {
            LocalXiModule.Write(ServerDirectory);
            SeasonalEvents.WriteModule(ServerDirectory, Config.Server.Events, lazy);
            WorldRulesModule.WriteModule(ServerDirectory, Config.Server.Rules);
            await LocalXiModule.AddDualWieldTraitsAsync(Database, cancellationToken);
            EraPresets.WriteModuleList(ServerDirectory, Config.Server.Era);
            foreach (var problem in ServerSettingsFiles.Apply(ServerDirectory, Config.Server).Concat(Utf8CodePage.Apply(ServerDirectory)))
            {
                Logs.Add("launcher", problem);
            }
        }

        var era = new Dictionary<string, string>(EraPresets.Settings(Config.Server.Era));
        foreach (var (key, value) in SeasonalEvents.Settings(Config.Server.Events).Concat(ServerTuning.Settings(Config.Server)))
        {
            era[key] = value;
        }

        var options = Config.Mode == PlayMode.Host
            ? new ServerStartOptions(CheckHostAddress(), LocalOnly: false, lazy, Config.Server.AllowOlderClients, era)
            : new ServerStartOptions("127.0.0.1", LocalOnly: true, lazy, Config.Server.AllowOlderClients, era);
        await Server.StartAsync(options, progress, cancellationToken);
        RestartAuctionBot();
    }

    /// <summary>Whether the auction house bot is running its rounds now.</summary>
    public bool AuctionBotRunning => _auctionBot is { IsCancellationRequested: false };

    /// <summary>
    /// (Re)starts the auction house bot's rounds if it's enabled and the server is up, or stops them; when it's turned
    /// off its unsold listings come off the auction house.
    /// </summary>
    public void RestartAuctionBot()
    {
        _auctionBot?.Cancel();
        _auctionBot = null;
        if (!Config.RunsLocalServer || _server is not { IsRunning: true })
        {
            return;
        }

        var settings = Config.Server.AuctionBot;
        var database = Database;
        if (!settings.Enabled)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var removed = await AuctionHouseBot.RemoveListingsAsync(database);
                    if (removed > 0)
                    {
                        Logs.Add("launcher", $"Auction house bot off: took its {removed} unsold listings off the auction house.");
                    }
                }
                catch (Exception e)
                {
                    Logs.Add("launcher", "The auction house bot's listings couldn't be removed: " + e.Message);
                }
            });
            return;
        }

        var stop = new CancellationTokenSource();
        _auctionBot = stop;
        _ = Task.Run(async () =>
        {
            var interval = TimeSpan.FromMinutes(Math.Clamp(settings.IntervalMinutes, 1, 1440));
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var (listed, bought) = await AuctionHouseBot.RunOnceAsync(database, settings, stop.Token);
                    if (listed > 0 || bought > 0)
                    {
                        Logs.Add("launcher", $"Auction house bot: listed {listed} items, bought {bought} from players.");
                    }

                    await Task.Delay(interval, stop.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception e)
                {
                    Logs.Add("launcher", "Auction house bot round failed: " + e.Message);
                    try
                    {
                        await Task.Delay(interval, stop.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        });
    }

    public async Task PlayAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (Game.IsGameRunning)
        {
            throw new InvalidOperationException("The game is already running.");
        }

        if (!Config.RunsLocalServer || !Server.IsRunning)
        {
            await UpdateIfNeededAsync(progress, cancellationToken);
        }

        if (Config.RunsLocalServer && !Server.IsRunning)
        {
            await StartServerAsync(progress, cancellationToken);
        }

        // The PlayOnline edition (North American, European or Japanese) tells xiloader which core DLL and registry key to use.
        var region = string.IsNullOrWhiteSpace(Config.FfxiPath) ? PlayOnlineRegion.US : FfxiInstallation.Inspect(Config.FfxiPath).Region;
        if (region != PlayOnlineRegion.US)
        {
            Logs.Add("launcher", $"PlayOnline: {FfxiInstallation.RegionName(region)} edition (xiloader --lang {region}).");
        }

        if (Config.UseAshita)
        {
            await InstallMissingAddonsAsync(progress, cancellationToken);
            var pivot = Addons.PrepareForLaunch(Config.Addons, message => Logs.Add("launcher", message));
            Game.WriteBootConfig(GameServerAddress, Config.Account, Config.Window, Config.Gamepad, pivot, region);
        }

        // ReShade's files go into the bootloader folder only for this launch, and only when switched on; otherwise this
        // makes sure none are left there, so the game runs on plain Direct3D 8.
        LastLaunchUsedReShade = ReShade.PrepareForLaunch(Config.ReShade, Paths.ScreenshotsDir, message => Logs.Add("launcher", message));

        progress?.Report(OperatingSystemInfo.IsWine ? "Launching the game..." : "Launching the game - Windows will ask for permission...");

        try
        {
            Game.Launch(Config.UseAshita, GameServerAddress, Config.Account, region);
        }
        catch
        {
            ReShade.Teardown(Config.ReShade);
            LastLaunchUsedReShade = false;
            throw;
        }
    }

    /// <summary>
    /// Downloads switched-on addons that aren't on this PC yet (a new PC, or a config copied over). A download that
    /// fails doesn't stop the game: it starts without that addon and the Logs page says why.
    /// </summary>
    private async Task InstallMissingAddonsAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var wanted = AddonManager.Resolve(Config.Addons).ToList();
        if (Config.Addons.PivotEnabled)
        {
            wanted.Add(AddonManager.Pivot);
        }

        foreach (var addon in wanted.Where(a => a.Origin != AddonOrigin.Bundled && !Addons.IsAvailable(a)))
        {
            try
            {
                await Addons.InstallAsync(addon, progress, cancellationToken);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or TaskCanceledException
                                           or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                Logs.Add("launcher", $"{addon.Name} couldn't be downloaded, so the game starts without it: {e.Message}");
            }
        }
    }

    /// <summary>Called once the game window closes: back up and, unless friends are still online, shut the server down.</summary>
    /// <param name="ran">How long the game ran, or null if it never appeared.</param>
    /// <returns>A message for the player when the game closed straight after starting, otherwise null.</returns>
    public async Task<string?> AfterGameClosedAsync(TimeSpan? ran, IProgress<string>? progress)
    {
        ReShade.Teardown(Config.ReShade, message => Logs.Add("launcher", message));
        if (ran is null || ran < GameDiagnostics.EarlyExit)
        {
            // It didn't really start. Keep the server running so the next try doesn't wait for it to load again.
            progress?.Report("The game closed right after starting. See the Logs page.");
            return DescribeEarlyExit(ran);
        }

        if (!Config.RunsLocalServer || _server is not { IsRunning: true } server)
        {
            return null;
        }

        // The map server notices the player left after a short timeout and saves them; wait for that.
        progress?.Report("Waiting for the server to save your character...");
        for (var i = 0; i < 30 && await server.OnlinePlayersAsync() is > 0; i++)
        {
            await Task.Delay(2000);
        }

        if (Config.Mode == PlayMode.Host && await server.OnlinePlayersAsync() is > 0)
        {
            progress?.Report("Friends are still online - the server keeps running.");
            return null;
        }

        if (Config.Server.StopWhenGameCloses)
        {
            await StopServerAsync(progress);
        }
        else if (Config.Backups.OnGameExit)
        {
            await BackupAsync("auto", progress);
        }

        return null;
    }

    /// <summary>
    /// Puts what's known about a game that closed straight after starting on the Logs page (Ashita's own log for
    /// the launch and any crash Windows recorded) and turns it into advice.
    /// </summary>
    private string DescribeEarlyExit(TimeSpan? ran)
    {
        var since = DateTime.Now - (ran ?? TimeSpan.Zero) - TimeSpan.FromMinutes(2);
        var findings = new List<string>();

        if (WindowsFeatures.IsDirectPlayEnabled() == false)
        {
            findings.Add("DirectPlay is turned off on this PC, and FINAL FANTASY XI needs it. Press \"Turn on DirectPlay\" on the Play page, then try again.");
        }

        foreach (var crash in GameDiagnostics.CrashesSince(since))
        {
            Logs.Add("launcher", $"Windows recorded a crash: {crash.Application} in {crash.Module} (exception {crash.ExceptionCode}) at {crash.Time:HH:mm:ss}, module {crash.ModulePath}");
            findings.Add($"Windows recorded the game crashing in {crash.Module} (exception {crash.ExceptionCode}).");
        }

        if (OperatingSystemInfo.IsWine)
        {
            Logs.Add("launcher", $"Running under {OperatingSystemInfo.Describe}.");
        }

        if (Config.UseAshita && GameDiagnostics.AshitaLogSince(Paths.AshitaDir, since) is { } ashitaLog)
        {
            var lines = File.ReadAllLines(ashitaLog);
            var reached = GameDiagnostics.StartupStepsReached(lines);
            var steps = GameDiagnostics.StartupSteps;
            Logs.Add("launcher", reached == steps.Count
                ? "The game got through every start-up step Ashita records."
                : $"The game's start-up stopped after {(reached == 0 ? "nothing" : steps[reached - 1].Name)}; it never reached \"{steps[reached].Name}\".");
            findings.Add(GameDiagnostics.DescribeStartupStop(reached));

            Logs.Add("launcher", $"Ashita's log for this launch ({ashitaLog}), warnings and the last lines before it shut down:");
            foreach (var line in GameDiagnostics.SummarizeAshitaLog(lines))
            {
                Logs.Add("ashita", line);
            }
        }

        if (Config.RunsLocalServer && GameDiagnostics.TotalMemoryGb < GameDiagnostics.LowMemoryGb)
        {
            findings.Add($"This PC has {GameDiagnostics.TotalMemoryGb:0.#} GB of memory, and the server already uses about 3 GB of it. Close other programs, then try again.");
        }

        var serverNote = Config.RunsLocalServer && _server is { IsRunning: true }
            ? "The server is still running, so the next try starts straight away."
            : "";
        var found = findings.Count > 0 ? string.Join("\n\n", findings.Distinct()) + "\n\n" : "";
        return
            "FINAL FANTASY XI closed right after it started.\n\n" + found +
            "Other things to try:\n" +
            "- Settings > Display > Window: choose Windowed.\n" +
            "- Settings: untick \"Start the game through Ashita\", to see whether Ashita is the cause.\n" +
            "- Update the graphics driver from AMD, NVIDIA or Intel.\n\n" +
            (serverNote.Length > 0 ? serverNote + " " : "") +
            "The Logs page now has Ashita's log for this launch; send it along if this keeps happening.";
    }

    /// <summary>Turns on DirectPlay, which the game needs; Windows asks for permission once.</summary>
    public async Task EnableDirectPlayAsync()
    {
        if (!await Elevation.RunAsync(Elevation.EnableDirectPlay))
        {
            throw new OperationCanceledException("DirectPlay wasn't turned on: the Windows permission prompt was declined.");
        }
    }

    public async Task StopServerAsync(IProgress<string>? progress, bool backup = true)
    {
        _auctionBot?.Cancel();
        _auctionBot = null;
        if (_server is { } server)
        {
            await server.StopAsync(progress);
        }

        if (backup && Config.Backups.OnGameExit && Config.SetupComplete && await Database.CanConnectAsync())
        {
            await BackupAsync("auto", progress);
        }

        progress?.Report("Stopping the database...");
        await MariaDb.StopAsync(Database);
        progress?.Report("Server stopped.");
    }

    // ---------------------------------------------------------------- character editing

    /// <summary>
    /// Gets ready to edit characters: the game server must be stopped (it keeps characters in memory and would write
    /// over the changes), the database running, and, before the first change of each session, a backup of everything.
    /// </summary>
    public async Task BeginCharacterEditAsync(IProgress<string>? progress, CancellationToken cancellationToken = default)
    {
        if (!Config.RunsLocalServer)
        {
            throw new InvalidOperationException("While joining a friend, your characters live on their PC, so they can't be edited here.");
        }

        if (_server is { IsRunning: true })
        {
            throw new InvalidOperationException("Stop the server first (Play page). The game server keeps characters in memory and would overwrite the changes.");
        }

        await MariaDb.StartAsync(Database, cancellationToken);
        if (!_backedUpForEdits)
        {
            progress?.Report("Backing up all characters before the first change...");
            if (await BackupAsync("before-modify", progress, cancellationToken) is null)
            {
                throw new InvalidOperationException("The safety backup failed, so nothing was changed. See the Logs page.");
            }

            _backedUpForEdits = true;
        }
    }

    // ---------------------------------------------------------------- saves

    public async Task<string?> BackupAsync(string reason, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        progress?.Report("Backing up your characters...");
        try
        {
            return await Saves.BackupAsync(reason, Config.Account.Username, Config.Backups.Keep, cancellationToken);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            Logs.Add("launcher", "Backup failed: " + e.Message);
            return null;
        }
    }

    public async Task<SaveManifest> ExportSaveAsync(string destination, CancellationToken cancellationToken = default)
    {
        await MariaDb.StartAsync(Database, cancellationToken);
        return await Saves.ExportAsync(destination, "export", Config.Account.Username, cancellationToken);
    }

    /// <summary>
    /// Replaces this PC's characters with the ones in a save. The server is stopped first and the current state is
    /// backed up, so an import can always be undone by importing that backup.
    /// </summary>
    public async Task<SaveManifest> ImportSaveAsync(string saveFile, IProgress<string>? progress, CancellationToken cancellationToken = default)
    {
        if (_server is { IsRunning: true } server)
        {
            progress?.Report("Stopping the server...");
            await server.StopAsync(progress);
        }

        await MariaDb.StartAsync(Database, cancellationToken);
        progress?.Report("Backing up your current characters first...");
        await Saves.BackupAsync("before-import", Config.Account.Username, Config.Backups.Keep, cancellationToken);

        progress?.Report("Loading the save...");
        var manifest = await Saves.ImportAsync(saveFile, cancellationToken);

        // The save may come from an older server version: convert its tables before anything reads them.
        await WriteMetaAsync("migrated_server", "", cancellationToken);
        await EnsureMigratedAsync(progress, cancellationToken);

        // The save brings its own accounts. Log in as the account that owned it, with this PC's password,
        // so the imported characters show up straight away.
        var accounts = new AccountStore(Database);
        if (manifest.PrimaryAccount is { Length: > 0 } owner && await accounts.ExistsAsync(owner, cancellationToken))
        {
            Config.Account.Username = owner;
            SaveConfig();
        }

        await EnsureLocalAccountAsync(cancellationToken);
        progress?.Report("Save loaded.");
        return manifest;
    }

    // ---------------------------------------------------------------- helpers

    private string CheckHostAddress()
    {
        var address = Config.Host.AdvertisedIp;
        if (string.IsNullOrWhiteSpace(address) || !PortProbe.IsLocalAddress(address))
        {
            throw new InvalidOperationException(
                $"The hosting address \"{address}\" isn't on this PC right now. If you use Radmin VPN, make sure it's " +
                "connected, or choose another address on the Network page.");
        }

        return address;
    }

    private LsbServer CreateServer()
    {
        var server = new LsbServer(ServerPackage, Database, Paths, Logs);
        server.ProcessCrashed += (name, tail) => Logs.Add("launcher", $"{name} stopped unexpectedly:\n{tail}");
        return server;
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is { IsRunning: true })
        {
            await StopServerAsync(null);
        }
        else if (MariaDb.StartedHere)
        {
            await MariaDb.StopAsync(Database);
        }

        Http.Dispose();
    }
}
