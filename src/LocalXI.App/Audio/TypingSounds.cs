using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LocalXI.App.Audio;

/// <summary>
/// Gives a text box the PlayOnline Viewer's typing sounds: <c>audio:TypingSounds.IsEnabled="True"</c>. Every character
/// typed plays one of the key sounds at random; Backspace is silent.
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
        if (e.NewValue is true)
        {
            box.PreviewTextInput += OnTextInput;
        }
    }

    private static void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Text) && e.Text is not ("\b" or "\u007f"))
        {
            ViewerSounds.PlayKey();
        }
    }
}
