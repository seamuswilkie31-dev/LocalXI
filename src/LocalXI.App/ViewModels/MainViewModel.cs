using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using LocalXI.Core;
using LocalXI.Core.Config;
using LocalXI.Core.Server;
using LocalXI.Core.Util;

namespace LocalXI.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel(LauncherService launcher)
    {
        Launcher = launcher;
        Logs = new LogsViewModel(this);
        Play = new PlayViewModel(this);
        Saves = new SavesViewModel(this);
        Modifiers = new ModifiersViewModel(this);
        Addons = new AddonsViewModel(this);
        Network = new NetworkViewModel(this);
        Settings = new SettingsViewModel(this);
        AuctionBot = new AuctionBotViewModel(this);
        Credits = new CreditsViewModel(this);
        Blog = new BlogViewModel(this);
        Themes = new ThemesViewModel(this);

        CurrentPageName = "Play";
        RefreshModeSummary();
        if (!launcher.Config.SetupComplete)
        {
            StartSetup(resume: false);
        }

        ApplyAppearance();
        UpdatePresence();
    }

    public LauncherService Launcher { get; }
    public PlayViewModel Play { get; }
    public SavesViewModel Saves { get; }
    public ModifiersViewModel Modifiers { get; }
    public AddonsViewModel Addons { get; }
    public NetworkViewModel Network { get; }
    public SettingsViewModel Settings { get; }
    public AuctionBotViewModel AuctionBot { get; }
    public CreditsViewModel Credits { get; }
    public BlogViewModel Blog { get; }
    public ThemesViewModel Themes { get; }

    /// <summary>The art beside the blog bubble on the Play page, picked for this launch.</summary>
    public MascotArt Mascot => MascotArt.ThisLaunch;

    /// <summary>The oldest game version this build accepts, shown in the sidebar.</summary>
    public string MinimumClient => ServerPackage.MinimumClientText(Launcher.ServerPackage.ClientVersion);

    /// <summary>"Playing LocalXI" on the user's Discord profile.</summary>
    public LocalXI.Core.Discord.DiscordPresence Presence { get; } = new();

    private DateTimeOffset? _gameStartedAt;
    private readonly DateTimeOffset _openedAt = DateTimeOffset.Now;

    /// <summary>The game started or closed (from the Play page).</summary>
    public void SetGameRunning(bool running)
    {
        _gameStartedAt = running ? _gameStartedAt ?? DateTimeOffset.Now : null;
        UpdatePresence();
    }

    /// <summary>Tells Discord what the user is doing: in the launcher or in game, and how they play. No addresses.</summary>
    public void UpdatePresence()
    {
        var config = Launcher.Config;
        if (!config.ShowOnDiscord)
        {
            Presence.Set(null);
            return;
        }

        if (Setup is not null || !config.SetupComplete)
        {
            Presence.Set(new("Setting up LocalXI", null, _openedAt));
            return;
        }

        var era = EraPresets.ShortName(config.Server.Era);
        var how = config.Mode switch
        {
            PlayMode.Host => $"Hosting for friends · {era}",
            PlayMode.Join => "Playing on a friend's server",
            _ => $"Playing solo · {era}",
        };
        Presence.Set(_gameStartedAt is { } started
            ? new("In Vana'diel", how, started)
            : new("In the launcher", how, _openedAt));
    }

    /// <summary>Snow is falling (the Themes page; never during setup).</summary>
    [ObservableProperty]
    private bool _showSnow;
    public LogsViewModel Logs { get; }

    [ObservableProperty]
    private string _currentPageName = "";

    [ObservableProperty]
    private PageViewModel? _currentPage;

    /// <summary>Non-null while the setup wizard covers the window.</summary>
    [ObservableProperty]
    private SetupViewModel? _setup;

    [ObservableProperty]
    private string _modeSummary = "";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = "";

    partial void OnCurrentPageNameChanged(string value)
    {
        CurrentPage = value switch
        {
            "Saves" => Saves,
            "Modifiers" => Modifiers,
            "Addons" => Addons,
            "Network" => Network,
            "Settings" => Settings,
            "AuctionBot" => AuctionBot,
            "Credits" => Credits,
            "Blog" => Blog,
            "Themes" => Themes,
            "Logs" => Logs,
            _ => Play,
        };
        CurrentPage.OnShown();
    }

    public void StartSetup(bool resume) => Setup = new SetupViewModel(this, resume);

    partial void OnSetupChanged(SetupViewModel? value)
    {
        ApplyAppearance();
        UpdatePresence();
    }

    /// <summary>
    /// Shows the saved theme and snow (or, until the user picks, the season's: Christmas with snow in December),
    /// except while the setup wizard is up: setup always looks like the default theme.
    /// </summary>
    public void ApplyAppearance()
    {
        var setup = Setup is not null || !Launcher.Config.SetupComplete;
        var (theme, snow) = Launcher.Config.Appearance.Effective(DateTime.Now);
        LocalXI.App.Themes.ThemeManager.Apply(setup ? LauncherTheme.Default : theme);
        ShowSnow = !setup && snow;
    }

    public void FinishSetup()
    {
        Setup = null;
        Launcher.Reload();
        ApplyAppearance();
        UpdatePresence();
        OnPropertyChanged(nameof(MinimumClient));
        RefreshModeSummary();
        CurrentPageName = "Play";
        CurrentPage?.OnShown();
    }

    public void RefreshModeSummary()
    {
        var era = EraPresets.ShortName(Launcher.Config.Server.Era);
        ModeSummary = Launcher.Config.Mode switch
        {
            PlayMode.Host => $"Hosting for friends\n{Launcher.Config.Host.AdvertisedIp}\n{era}",
            PlayMode.Join => $"Joining a friend\n{Launcher.Config.Join.ServerAddress}",
            _ => $"Playing solo\n{era}",
        };
    }

    /// <summary>
    /// Runs one long operation at a time (Play, Stop, Import...), reporting progress in the status bar and showing
    /// any failure as a message rather than crashing.
    /// </summary>
    public async Task<bool> RunAsync(Func<IProgress<string>, Task> work)
    {
        if (IsBusy)
        {
            return false;
        }

        IsBusy = true;
        var progress = new Progress<string>(message =>
        {
            Status = message;
            Launcher.Logs.Add("launcher", message);
        });

        try
        {
            await work(progress);
            return true;
        }
        catch (OperationCanceledException e)
        {
            Status = e.Message;
            return false;
        }
        catch (Exception e)
        {
            Status = "Something went wrong.";
            Launcher.Logs.Add("launcher", e.ToString());
            MessageBox.Show(e.Message, "LocalXI", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        finally
        {
            IsBusy = false;
            Play.RefreshServerStatus();
        }
    }

    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);

        // Under Wine, winebrowser opens the folder in the Linux desktop's own file manager.
        var opener = OperatingSystemInfo.IsWine ? "winebrowser" : "explorer.exe";
        Process.Start(new ProcessStartInfo(opener, $"\"{path}\"") { UseShellExecute = true })?.Dispose();
    }
}

/// <summary>Base for the sidebar pages.</summary>
public abstract class PageViewModel(MainViewModel main) : ObservableObject
{
    protected MainViewModel Main { get; } = main;
    protected LauncherService Launcher => Main.Launcher;

    /// <summary>Called each time the page is navigated to, to refresh anything that may have changed.</summary>
    public virtual void OnShown()
    {
    }
}
