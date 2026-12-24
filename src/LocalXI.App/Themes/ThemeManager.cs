using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using LocalXI.Core.Config;

namespace LocalXI.App.Themes;

/// <summary>
/// Recolours the launcher. The views take their colours from the palette in Theme.xaml through DynamicResource, so a
/// theme puts brushes of its own colours into the application's resources and the whole window follows. The PlayOnline
/// theme also gives all text a drop shadow.
/// </summary>
public static class ThemeManager
{
    public static readonly string[] Keys =
    [
        "WindowBrush", "TextBrush", "InsetBrush", "SidebarBrush", "CardBrush", "CardBorderBrush", "SubtleTextBrush",
        "GoldBrush", "AccentHoverBrush", "AccentPressedBrush", "AccentTextBrush", "NavHoverBrush", "NavSelectedBrush",
        "HoverBorderBrush", "CreditNameBrush", "PlayTextBrush",
    ];

    // In the order of Keys. The default theme removes the overrides, so Theme.xaml's own colours show.
    private static readonly Dictionary<LauncherTheme, string[]> Palettes = new()
    {
        // Pine green with a holly red sidebar and accent.
        [LauncherTheme.Christmas] =
        [
            "#0C1A12", "#F4F1EA", "#0F2418", "#4E1016", "#15301F", "#2F5B3C", "#C9D9CB",
            "#D9434B", "#E8626A", "#B8323A", "#FFFFFF", "#6A1A22", "#7E222B", "#4E8A5E", "#D9434B", "#FFFFFF",
        ],
        // Dark purple with pumpkin orange.
        [LauncherTheme.Halloween] =
        [
            "#120C1A", "#F2ECF7", "#1A1226", "#1D0F30", "#2A1A40", "#4A2F6B", "#C4B4D8",
            "#F2892B", "#F7A253", "#D2701A", "#1A0E04", "#2E1A48", "#3B2259", "#7A54A8", "#F2892B", "#1A0E04",
        ],
        // The PlayOnline Viewer's glossy blues: gradients from light at the top to deep at the bottom, chrome white
        // text and aqua buttons, in the "Frutiger Aero" style of its day. "a>b>c" is a top-to-bottom gradient.
        [LauncherTheme.PlayOnline] =
        [
            "#163E78>#0A2349>#051530", "#FFFFFF>#DCEBFA", "#0C2A55>#123A70", "#4A84CC>#1F4F95>#123569",
            "#3F72B9>#28579E>#1B4585", "#8DBDF0", "#CFE3F8", "#C6F0FF>#5BBEF5>#2A8CE0", "#E0F8FF>#86D4FA>#43A6EC",
            "#4AA6EC>#2A84D2>#1F6DB8", "#06224A", "#6098DA>#2C62AB", "#9CD0F8>#4A8FD8>#2B67B3", "#C2E2FF",
            // Names on the Credits page in plain white: easier to read than the aqua gradient.
            "#FFFFFF",
            // The Play button and the pages' main buttons (PageButton) in chrome white, like the Viewer's own buttons.
            "#FFFFFF>#E4F0FC>#C9DDF2",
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
            // Every text block passes through here when it is first laid out, including those inside buttons, lists and
            // pages opened later. (Loaded is not enough: WPF skips it for elements without a Loaded handler of their own,
            // and a class handler doesn't count, so the text on pages never got its shadow.)
            EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(OnTextSized));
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
                resources[Keys[i]] = ToBrush(palette[i]);
            }
        }

        Current = palette is null ? LauncherTheme.Default : theme;
        // Only the PlayOnline theme has shadows; the others keep their text flat.
        _shadow = theme == LauncherTheme.PlayOnline ? Shadow() : null;
        foreach (Window window in Application.Current.Windows)
        {
            ApplyShadow(window);
        }
    }

    /// <summary>A colour, or a top-to-bottom gradient written "#top>#middle>#bottom".</summary>
    public static Brush ToBrush(string spec)
    {
        var colors = spec.Split('>').Select(c => (Color)ColorConverter.ConvertFromString(c.Trim())).ToList();
        Brush brush = colors.Count == 1
            ? new SolidColorBrush(colors[0])
            : new LinearGradientBrush(new GradientStopCollection(colors.Select((c, i) => new GradientStop(c, (double)i / (colors.Count - 1)))), 90);
        brush.Freeze();
        return brush;
    }

    private static DropShadowEffect Shadow()
    {
        // A deep navy shadow gives the text the raised look of the Viewer's.
        var effect = new DropShadowEffect { Color = Color.FromRgb(0x02, 0x0C, 0x24), BlurRadius = 4, ShadowDepth = 2, Direction = 300, Opacity = 0.95 };
        effect.SetValue(OursProperty, true);
        effect.Freeze();
        return effect;
    }

    private static void OnTextSized(object sender, SizeChangedEventArgs e)
    {
        if (sender is TextBlock text)
        {
            SetShadow(text);
        }
    }

    /// <summary>Gives the text the theme's shadow, or takes LocalXI's away; an effect of the text's own is left alone.</summary>
    private static void SetShadow(TextBlock text)
    {
        if (!ReferenceEquals(text.Effect, _shadow) && (text.Effect is null || text.Effect.GetValue(OursProperty) is true))
        {
            text.Effect = _shadow;
        }
    }

    // Marks the shadows LocalXI made, so switching theme only ever replaces its own.
    private static readonly DependencyProperty OursProperty =
        DependencyProperty.RegisterAttached("Ours", typeof(bool), typeof(ThemeManager), new PropertyMetadata(false));

    private static void ApplyShadow(DependencyObject parent)
    {
        if (parent is TextBlock text)
        {
            SetShadow(text);
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            ApplyShadow(VisualTreeHelper.GetChild(parent, i));
        }
    }
}
