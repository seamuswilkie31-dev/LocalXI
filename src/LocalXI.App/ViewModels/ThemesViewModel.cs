using CommunityToolkit.Mvvm.ComponentModel;
using LocalXI.App.Audio;
using LocalXI.Core.Config;

namespace LocalXI.App.ViewModels;

public sealed record ThemeOption(LauncherTheme Theme, string Name, string Description, string[] Swatches);

/// <summary>
/// The Themes page. Changes show at once and are saved, so the launcher opens looking the same next time. Until the
/// user changes something here, the launcher follows the season (Christmas with snow in December).
/// </summary>
public sealed partial class ThemesViewModel : PageViewModel
{
    private bool _loading;

    public ThemesViewModel(MainViewModel main) : base(main)
    {
        _selected = Options[0];
        Load();
    }

    public IReadOnlyList<ThemeOption> Options { get; } =
    [
        new(LauncherTheme.Default, "Default", "LocalXI's own dark blue and gold.", ["#10151C", "#1C2430", "#D9B25A"]),
        new(LauncherTheme.Christmas, "Christmas", "Pine green and holly red.", ["#0C1A12", "#4E1016", "#D9434B"]),
        new(LauncherTheme.Halloween, "Halloween", "Dark purple and pumpkin orange.", ["#120C1A", "#2A1A40", "#F2892B"]),
        new(LauncherTheme.PlayOnline, "PlayOnline", "The PlayOnline Viewer's glossy blues and chrome text.", ["#0A2349", "#3F72B9", "#5BBEF5"]),
    ];

    [ObservableProperty]
    private ThemeOption _selected;

    [ObservableProperty]
    private bool _snow;

    [ObservableProperty]
    private bool _sounds;

    [ObservableProperty]
    private bool _music;

    /// <summary>The music's volume, 0 to 100.</summary>
    [ObservableProperty]
    private int _musicVolume;

    /// <summary>Where the PlayOnline Viewer's sounds come from, or why there are none.</summary>
    public string SoundsSource => ViewerSounds.Folder is { } folder
        ? "Played from your PlayOnline Viewer: " + folder
        : "Your PlayOnline Viewer wasn't found next to the game, so there are no sounds to play. Check the game folder in Settings.";

    public override void OnShown() => Load();

    /// <summary>Shows what the launcher is wearing now, which in December may be the seasonal default.</summary>
    private void Load()
    {
        var (theme, snow) = Launcher.Config.Appearance.Effective(DateTime.Now);
        _loading = true;
        Selected = Options.FirstOrDefault(option => option.Theme == theme) ?? Options[0];
        Snow = snow;
        Sounds = Launcher.Config.Appearance.PlayOnlineSounds;
        Music = Launcher.Config.Appearance.PlayOnlineMusic;
        MusicVolume = Launcher.Config.Appearance.MusicVolume;
        OnPropertyChanged(nameof(SoundsSource));
        _loading = false;
    }

    partial void OnSelectedChanged(ThemeOption value) => Save();

    partial void OnSnowChanged(bool value) => Save();

    /// <summary>Kept apart from the theme, so turning the sounds on or off doesn't stop the launcher following the season.</summary>
    partial void OnSoundsChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        Launcher.Config.Appearance.PlayOnlineSounds = value;
        Launcher.SaveConfig();
        if (value)
        {
            ViewerSounds.PlayCheckbox();
        }
    }

    partial void OnMusicChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        Launcher.Config.Appearance.PlayOnlineMusic = value;
        Launcher.SaveConfig();
        if (value)
        {
            ViewerMusic.Start();
        }
        else
        {
            ViewerMusic.Stop();
        }
    }

    /// <summary>The volume changes as the slider moves; it is saved too, for next time.</summary>
    partial void OnMusicVolumeChanged(int value)
    {
        if (_loading)
        {
            return;
        }

        Launcher.Config.Appearance.MusicVolume = Math.Clamp(value, 0, 100);
        ViewerMusic.ApplyVolume();
        Launcher.SaveConfig();
    }

    /// <summary>Keeps both settings as they show now, as the user's own choice, so the season no longer overrides them.</summary>
    private void Save()
    {
        if (_loading)
        {
            return;
        }

        var appearance = Launcher.Config.Appearance;
        appearance.Theme = Selected.Theme;
        appearance.Snow = Snow;
        appearance.Chosen = true;
        Launcher.SaveConfig();
        Main.ApplyAppearance();
    }
}
