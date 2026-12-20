using System.Windows;
using System.Windows.Controls;
using LocalXI.App.Audio;

namespace LocalXI.App.Views;

public partial class AddonsView : UserControl
{
    public AddonsView() => InitializeComponent();

    /// <summary>Every checkbox on the page, addons and texture packs alike, ticks with one of the Viewer's sounds.</summary>
    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is CheckBox)
        {
            ViewerSounds.PlayCheckbox();
        }
    }
}
