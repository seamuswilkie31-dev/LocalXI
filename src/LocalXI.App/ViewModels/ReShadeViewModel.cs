using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalXI.Core;
using LocalXI.Core.Graphics;
using Microsoft.Win32;

namespace LocalXI.App.ViewModels;

/// <summary>
/// The ReShade add-on part of the Settings page's Display box: a download button until it's installed, then its
/// switch, preset, custom shaders folder and uninstall. Its settings save straight away, like the Themes page.
/// Self-contained so it can be taken out again (docs/RESHADE.md).
/// </summary>
public sealed partial class ReShadeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _loading;

    public ReShadeViewModel(MainViewModel main)
    {
        _main = main;
        _ = RefreshAsync();
    }

    private LauncherService Launcher => _main.Launcher;

    private ReShadePackageManager Manager => Launcher.ReShade;

    public IReadOnlyList<string> Presets => ReShadePackageManager.Presets;

    public string Versions
    {
        get
        {
            var manifest = Manager.Manifest;
            return $"ReShade {manifest["reshade"].Version} with Full Add-on Support (needed for depth-based shaders such as MXAO over FFXI's network connection), d3d8to9 {manifest["d3d8to9"].Version}, ReShade's standard shaders and SweetFX.";
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDownload))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDownload))]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand), nameof(UninstallCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private bool _enabled;

    [ObservableProperty]
    private string _selectedPreset = "Default";

    [ObservableProperty]
    private string? _ownWrapperNote;

    [ObservableProperty]
    private bool _hasOwnWrapper;

    /// <summary>The download prompt shows until the add-on is installed (and while it is downloading).</summary>
    public bool ShowDownload => !IsInstalled;

    public async Task RefreshAsync()
    {
        var settings = Launcher.Config.ReShade;
        var manager = Manager;
        var (installed, own) = await Task.Run(() => (manager.IsInstalled(), manager.HasOwnWrapper(settings)));
        _loading = true;
        IsInstalled = installed;
        Enabled = settings.Enabled;
        SelectedPreset = Presets.Contains(settings.ActiveShaderPreset) ? settings.ActiveShaderPreset : "Default";
        HasOwnWrapper = own;
        OwnWrapperNote = own ? "Using your own d3d8.dll in place of d3d8to9." : null;
        _loading = false;
    }

    partial void OnEnabledChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        Launcher.Config.ReShade.Enabled = value;
        Launcher.SaveConfig();
        _main.Status = value
            ? "ReShade will load the next time you press Play."
            : "ReShade is off: the game starts on plain Direct3D 8 next time. The downloaded files are kept.";
    }

    partial void OnSelectedPresetChanged(string value)
    {
        if (_loading || string.IsNullOrEmpty(value))
        {
            return;
        }

        Launcher.Config.ReShade.ActiveShaderPreset = value;
        Launcher.SaveConfig();
    }

    private bool CanChange() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task DownloadAsync()
    {
        IsBusy = true;
        Progress = 0;
        Status = "Downloading...";
        try
        {
            var progress = new Progress<double>(p =>
            {
                Progress = p * 100;
                Status = $"Downloading and checking... {p:P0}";
            });
            // Off the UI thread: downloading, checking and unpacking take a few seconds and must not freeze the window.
            var manager = Manager;
            await Task.Run(() => manager.DownloadAndInstallAsync(progress));

            // Switched on straight after a fresh install.
            Launcher.Config.ReShade.Enabled = true;
            Launcher.SaveConfig();
            Status = null;
            await RefreshAsync();
            _main.Status = "ReShade is installed and on. Press Home in game to open its menu.";
        }
        catch (Exception e)
        {
            Status = $"The download didn't finish: {e.Message} Press the button to try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenCustomShadersFolder()
    {
        Directory.CreateDirectory(Manager.CustomShadersDir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Manager.CustomShadersDir}\"") { UseShellExecute = true });
    }

    [RelayCommand]
    private async Task ChooseOwnWrapperAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose your own d3d8.dll (for example atom0s's dx8to9)",
            Filter = "d3d8.dll|d3d8.dll",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await Manager.UseOwnWrapperAsync(Launcher.Config.ReShade, dialog.FileName);
            Launcher.SaveConfig();
            await RefreshAsync();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show(e.Message, "ReShade", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    [RelayCommand]
    private async Task UseBuiltInWrapperAsync()
    {
        Manager.ClearOwnWrapper(Launcher.Config.ReShade);
        Launcher.SaveConfig();
        await RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task UninstallAsync()
    {
        if (Launcher.Game.IsGameRunning)
        {
            MessageBox.Show("Close the game first: its folder is in use while it runs.", "ReShade", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var manager = Manager;
        var keepCustom = true;
        if (manager.HasCustomShaders() || manager.HasSavedSettings())
        {
            var answer = MessageBox.Show(
                "Keep your custom shaders and the ReShade settings you changed in game?\n\nYes keeps them for next time, No deletes them too.",
                "Uninstall ReShade", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel)
            {
                return;
            }

            keepCustom = answer == MessageBoxResult.Yes;
        }
        else if (MessageBox.Show("Remove the ReShade add-on? The game goes back to plain Direct3D 8.", "Uninstall ReShade",
                     MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await manager.UninstallAsync(Launcher.Config.ReShade, keepCustom, message => Launcher.Logs.Add("launcher", message));
            Launcher.SaveConfig();
            await RefreshAsync();
            _main.Status = "ReShade was removed; the game runs on plain Direct3D 8.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Couldn't remove everything: {e.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
