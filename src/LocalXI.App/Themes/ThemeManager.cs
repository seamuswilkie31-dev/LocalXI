using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using LocalXI.Core.Config;

namespace LocalXI.App.Themes;

/// <summary>
/// Recolours the launcher. The views take their colours from the palette in Theme.xaml through DynamicResource, so a
/// theme puts brushes of its own colours into the application's resources and the whole window follows. Themes other
/// than the default also give all text a drop shadow.
/// </summary>
public static class ThemeManager
{
    public static readonly string[] Keys =
    [
        "WindowBrush", "TextBrush", "InsetBrush", "SidebarBrush", "CardBrush", "CardBorderBrush", "SubtleTextBrush",
        "GoldBrush", "AccentHoverBrush", "AccentPressedBrush", "AccentTextBrush", "NavHoverBrush", "NavSelectedBrush",
        "HoverBorderBrush",
    ];

    // In the order of Keys. The default theme removes the overrides, so Theme.xaml's own colours show.
    private static readonly Dictionary<LauncherTheme, string[]> Palettes = new()
    {
        // Pine green with a holly red sidebar and accent.
        [LauncherTheme.Christmas] =
        [
            "#0C1A12", "#F4F1EA", "#0F2418", "#4E1016", "#15301F", "#2F5B3C", "#C9D9CB",
            "#D9434B", "#E8626A", "#B8323A", "#FFFFFF", "#6A1A22", "#7E222B", "#4E8A5E",
        ],
        // Dark purple with pumpkin orange.
        [LauncherTheme.Halloween] =
        [
            "#120C1A", "#F2ECF7", "#1A1226", "#1D0F30", "#2A1A40", "#4A2F6B", "#C4B4D8",
            "#F2892B", "#F7A253", "#D2701A", "#1A0E04", "#2E1A48", "#3B2259", "#7A54A8",
        ],
    };

    private static DropShadowEffect? _shadow;
    private static bool _hooked;

    /// <summary>The theme now showing.</summary>
    public static LauncherTheme Current { get; private set; } = LauncherTheme.Default;

    public static void Apply(LauncherTheme theme)
    {
        if (!_hooked)
        {
            // Every text block passes through here as it loads, including those inside buttons and lists.
            EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnTextLoaded));
            _hooked = true;
        }

        var resources = Application.Current.Resources;
        var palette = Palettes.GetValueOrDefault(theme);
        for (var i = 0; i < Keys.Length; i++)
        {
            if (palette is null)
            {
                resources.Remove(Keys[i]);
            }
            else
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette[i]));
                brush.Freeze();
                resources[Keys[i]] = brush;
            }
        }

        Current = palette is null ? LauncherTheme.Default : theme;
        _shadow = palette is null ? null : Shadow();
        foreach (Window window in Application.Current.Windows)
        {
            ApplyShadow(window);
        }
    }

    private static DropShadowEffect Shadow()
    {
        var effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1.5, Direction = 315, Opacity = 0.8 };
        effect.Freeze();
        return effect;
    }

    private static void OnTextLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBlock text && !ReferenceEquals(text.Effect, _shadow))
        {
            text.Effect = _shadow;
        }
    }

    private static void ApplyShadow(DependencyObject parent)
    {
        if (parent is TextBlock text)
        {
            text.Effect = _shadow;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            ApplyShadow(VisualTreeHelper.GetChild(parent, i));
        }
    }
}
