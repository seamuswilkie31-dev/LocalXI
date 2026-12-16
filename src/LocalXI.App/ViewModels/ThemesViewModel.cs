using CommunityToolkit.Mvvm.ComponentModel;
using LocalXI.App.Themes;
using LocalXI.Core.Config;

namespace LocalXI.App.ViewModels;

public sealed record ThemeOption(LauncherTheme Theme, string Name, string Description, string[] Swatches);

/// <summary>The Themes page. Changes show at once and are saved, so the launcher opens looking the same next time.</summary>
public sealed partial class ThemesViewModel : PageViewModel
{
    public ThemesViewModel(MainViewModel main) : base(main)
    {
        _selected = Options.FirstOrDefault(option => option.Theme == Launcher.Config.Appearance.Theme) ?? Options[0];
        _snow = Launcher.Config.Appearance.Snow;
    }

    public IReadOnlyList<ThemeOption> Options { get; } =
    [
        new(LauncherTheme.Default, "Default", "LocalXI's own dark blue and gold.", ["#10151C", "#1C2430", "#D9B25A"]),
        new(LauncherTheme.Christmas, "Christmas", "Pine green and holly red.", ["#0C1A12", "#4E1016", "#D9434B"]),
        new(LauncherTheme.Halloween, "Halloween", "Dark purple and pumpkin orange.", ["#120C1A", "#2A1A40", "#F2892B"]),
    ];

    [ObservableProperty]
    private ThemeOption _selected;

    [ObservableProperty]
    private bool _snow;

    partial void OnSelectedChanged(ThemeOption value)
    {
        Launcher.Config.Appearance.Theme = value.Theme;
        Launcher.SaveConfig();
        Main.ApplyAppearance();
    }

    partial void OnSnowChanged(bool value)
    {
        Launcher.Config.Appearance.Snow = value;
        Launcher.SaveConfig();
        Main.ApplyAppearance();
    }
}
