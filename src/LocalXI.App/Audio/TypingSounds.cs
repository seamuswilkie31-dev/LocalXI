using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LocalXI.App.Audio;

/// <summary>
/// Gives a text box the PlayOnline Viewer's typing sounds: <c>audio:TypingSounds.IsEnabled="True"</c>. Every character
/// typed plays one of the key sounds at random, and Backspace has a sound of its own.
/// </summary>
public static class TypingSounds
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(TypingSounds), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBox box)
        {
            return;
        }

        box.PreviewTextInput -= OnTextInput;
        box.PreviewKeyDown -= OnKeyDown;
        if (e.NewValue is true)
        {
            box.PreviewTextInput += OnTextInput;
            box.PreviewKeyDown += OnKeyDown;
        }
    }

    private static void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Text))
        {
            ViewerSounds.PlayKey();
        }
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Back)
        {
            ViewerSounds.PlayBackspace();
        }
    }
}
