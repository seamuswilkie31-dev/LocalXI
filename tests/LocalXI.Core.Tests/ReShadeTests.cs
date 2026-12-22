using System.IO.Compression;
using LocalXI.Core.Config;
using LocalXI.Core.Graphics;

namespace LocalXI.Core.Tests;

public sealed class ReShadeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "localxi-reshade-" + Guid.NewGuid().ToString("N"));
    private readonly ReShadePackageManager _manager;

    public ReShadeTests()
    {
        var paths = new AppPaths(_root, Path.Combine(_root, "user"));
        _manager = new ReShadePackageManager(paths, new HttpClient());
        Directory.CreateDirectory(_manager.BootloaderDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>A manager whose pinned files are small stand-ins, installed, so launches can be staged for real.</summary>
    private ReShadePackageManager InstallStandIns()
    {
        var paths = new AppPaths(_root, Path.Combine(_root, "user"));
        var root = _manager.Root;
        Directory.CreateDirectory(Path.Combine(root, "shaders", "reshade-shaders", "Shaders"));
        Directory.CreateDirectory(Path.Combine(root, "shaders", "sweetfx", "Shaders"));
        File.WriteAllText(Path.Combine(root, "shaders", "reshade-shaders", "Shaders", "ReShade.fxh"), "// stand-in");
        File.WriteAllText(Path.Combine(root, "d3d8.dll"), "stand-in d3d8to9");
        File.WriteAllText(Path.Combine(root, "ReShade32.dll"), "stand-in ReShade");
        var hashes = new Dictionary<string, string>
        {
            ["d3d8to9"] = Util.Hashing.Sha256File(Path.Combine(root, "d3d8.dll")),
            ["reshade"] = Util.Hashing.Sha256File(Path.Combine(root, "ReShade32.dll")),
        };
        var parts = _manager.Manifest.Parts.Select(p => new ReShadePart
        {
            Id = p.Id, Name = p.Name, Version = p.Version, Kind = p.Kind, Url = p.Url, InstallAs = p.InstallAs, Entry = p.Entry,
            Sha256 = p.Id == "d3d8to9" ? hashes["d3d8to9"] : p.Sha256,
            EntrySha256 = p.Id == "reshade" ? hashes["reshade"] : p.EntrySha256,
        }).ToList();
        var manager = new ReShadePackageManager(paths, new HttpClient(), new ReShadeManifest { FormatVersion = 1, Parts = parts });
        Assert.True(manager.IsInstalled());
        return manager;
    }

    private string StagedIni => Path.Combine(_manager.BootloaderDir, "ReShade.ini");

    private static string? IniValue(string ini, string section, string key) =>
        ReShadePackageManager.ParseIni(ini).Find(s => s.Name == section)?.Entries.Find(e => e.Key == key).Value;

    [Fact]
    public void ChangesMadeInGame_AreKeptForTheNextLaunch_AndTheSettingsPresetStillWins()
    {
        var manager = InstallStandIns();
        var settings = new ReShadeSettings { Enabled = true, ActiveShaderPreset = "Default" };
        Assert.True(manager.PrepareForLaunch(settings, _root));
        var launcherEffects = IniValue(File.ReadAllText(StagedIni), "GENERAL", "EffectSearchPaths");
        var custom = Path.Combine(manager.PresetsDir, "Custom.ini");

        // In game, ReShade rewrites its ini: depth and keys changed, Custom picked, and a stale shader folder.
        File.WriteAllText(StagedIni, string.Join("\r\n",
            "[ADDON]", "GenericDepth=1",
            "[DEPTH]", "DepthCopyAtClearIndex=2",
            "[GENERAL]", @"EffectSearchPaths=C:\Somewhere\Else\**", "PresetPath=" + custom,
            "PreprocessorDefinitions=RESHADE_DEPTH_LINEARIZATION_FAR_PLANE=2000",
            "[INPUT]", "KeyOverlay=113,0,0,0"));
        manager.Teardown(settings);

        Assert.False(File.Exists(StagedIni));
        Assert.True(manager.HasSavedSettings());

        Assert.True(manager.PrepareForLaunch(settings, _root));
        var ini = File.ReadAllText(StagedIni);
        Assert.Equal("1", IniValue(ini, "ADDON", "GenericDepth"));
        Assert.Equal("2", IniValue(ini, "DEPTH", "DepthCopyAtClearIndex"));
        Assert.Equal("113,0,0,0", IniValue(ini, "INPUT", "KeyOverlay"));
        Assert.Equal("RESHADE_DEPTH_LINEARIZATION_FAR_PLANE=2000", IniValue(ini, "GENERAL", "PreprocessorDefinitions"));
        Assert.Equal(custom, IniValue(ini, "GENERAL", "PresetPath"));
        Assert.Equal(launcherEffects, IniValue(ini, "GENERAL", "EffectSearchPaths"));
        Assert.Equal(_root, IniValue(ini, "SCREENSHOT", "SavePath"));
        Assert.Equal("1", IniValue(ini, "DEPTH", "DepthCopyBeforeClears")); // filled in from LocalXI's own
        manager.Teardown(settings);

        // A preset picked in Settings afterwards replaces the one picked in game, and nothing else.
        settings.ActiveShaderPreset = "Minimal";
        Assert.True(manager.PrepareForLaunch(settings, _root));
        ini = File.ReadAllText(StagedIni);
        Assert.Equal(Path.Combine(manager.PresetsDir, "Minimal.ini"), IniValue(ini, "GENERAL", "PresetPath"));
        Assert.Equal("2", IniValue(ini, "DEPTH", "DepthCopyAtClearIndex"));
        manager.Teardown(settings);
    }

    [Fact]
    public void Teardown_DoesNotKeepAnIniFromALaunchItDidNotSetUp()
    {
        var manager = InstallStandIns();
        File.WriteAllText(StagedIni, "[DEPTH]\r\nDepthCopyAtClearIndex=7");

        manager.Teardown(new ReShadeSettings());

        Assert.False(File.Exists(StagedIni));
        Assert.False(manager.HasSavedSettings());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Uninstall_KeepsTheSavedSettingsOnlyWithTheCustomFiles(bool keep)
    {
        var manager = InstallStandIns();
        var settings = new ReShadeSettings { Enabled = true };
        Assert.True(manager.PrepareForLaunch(settings, _root));
        manager.Teardown(settings);
        Assert.True(manager.HasSavedSettings());

        await manager.UninstallAsync(settings, keepCustomShaders: keep);

        Assert.Equal(keep, manager.HasSavedSettings());
        Assert.False(manager.IsInstalled());
        Assert.False(settings.Enabled);
    }

    [Fact]
    public void MergeIni_KeepsThePlayersValues_AndPutsBackLauncherFolders()
    {
        const string launcher = "; header\r\n[GENERAL]\r\nEffectSearchPaths=A\r\nPresetPath=P\r\nPerformanceMode=0\r\n[DEPTH]\r\nDisableINTZ=0\r\n";
        const string user = "[GENERAL]\r\nEffectSearchPaths=old\r\nPresetPath=missing.ini\r\nPerformanceMode=1\r\n[STYLE]\r\nFontSize=16\r\n";

        var merged = ReShadePackageManager.MergeIni(launcher, user, keepUserPreset: true);

        Assert.StartsWith("; header\r\n", merged);
        Assert.Equal("A", IniValue(merged, "GENERAL", "EffectSearchPaths"));
        Assert.Equal("P", IniValue(merged, "GENERAL", "PresetPath")); // theirs no longer exists
        Assert.Equal("1", IniValue(merged, "GENERAL", "PerformanceMode"));
        Assert.Equal("16", IniValue(merged, "STYLE", "FontSize"));
        Assert.Equal("0", IniValue(merged, "DEPTH", "DisableINTZ"));
    }

    [Fact]
    public void Manifest_PinsEveryPart()
    {
        var parts = _manager.Manifest.Parts;
        Assert.Equal(["d3d8to9", "reshade", "reshade-shaders", "sweetfx"], parts.Select(p => p.Id));
        Assert.All(parts, p => Assert.Matches("^[0-9a-f]{64}$", p.Sha256));
        Assert.All(parts, p => Assert.StartsWith("https://", p.Url));
        Assert.Matches("^[0-9a-f]{64}$", _manager.Manifest["reshade"].EntrySha256!);
        Assert.Equal("ReShade32.dll", _manager.Manifest["reshade"].Entry);

        // The Full Add-on Support build: the standard one turns off depth access over FFXI's network traffic.
        Assert.EndsWith("/ReShade_Setup_6.9.1_Addon.exe", _manager.Manifest["reshade"].Url);
        Assert.Equal("bbc176d567b1c4f68b91f1362fb24f3f607104a494f431d99427c2d819551f5a", _manager.Manifest["reshade"].Sha256);
        Assert.Equal("7010ea5137dc50973e03d355d201d02562a3ce07b9b09fa2a495203eb4f426a8", _manager.Manifest["reshade"].EntrySha256);
    }

    [Fact]
    public void NothingDownloaded_IsNotInstalled_AndLaunchStaysOnDirect3D8()
    {
        var settings = new ReShadeSettings { Enabled = true };
        var log = new List<string>();

        Assert.False(_manager.IsInstalled());
        Assert.False(_manager.PrepareForLaunch(settings, _root, log.Add));
        Assert.Empty(Directory.EnumerateFiles(_manager.BootloaderDir));
        Assert.Contains(log, l => l.Contains("missing"));
    }

    [Fact]
    public void Teardown_RemovesReShadeFiles_ButNeverSomeoneElsesDll()
    {
        var boot = _manager.BootloaderDir;
        File.WriteAllText(Path.Combine(boot, "d3d8.dll"), "someone else's wrapper");
        File.WriteAllText(Path.Combine(boot, "d3d9.dll"), "someone else's d3d9");
        File.WriteAllText(Path.Combine(boot, "ReShade.ini"), "[GENERAL]");
        File.WriteAllText(Path.Combine(boot, "ReShade.log"), "log");
        File.WriteAllText(Path.Combine(boot, "xiloader.exe"), "loader");

        _manager.Teardown(new ReShadeSettings());

        Assert.True(File.Exists(Path.Combine(boot, "d3d8.dll")));
        Assert.True(File.Exists(Path.Combine(boot, "d3d9.dll")));
        Assert.True(File.Exists(Path.Combine(boot, "xiloader.exe")));
        Assert.False(File.Exists(Path.Combine(boot, "ReShade.ini")));
        Assert.False(File.Exists(Path.Combine(boot, "ReShade.log")));
    }

    [Fact]
    public void Teardown_RemovesTheOwnWrapperItKnows()
    {
        var boot = _manager.BootloaderDir;
        File.WriteAllText(Path.Combine(boot, "d3d8.dll"), "own wrapper");
        var hash = Util.Hashing.Sha256FileAsync(Path.Combine(boot, "d3d8.dll")).GetAwaiter().GetResult();

        _manager.Teardown(new ReShadeSettings { OwnWrapperSha256 = hash });

        Assert.False(File.Exists(Path.Combine(boot, "d3d8.dll")));
    }

    /// <summary>Like the launcher's UI thread while it waits: work posted back to it never runs.</summary>
    private sealed class BlockedUiContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    [Fact]
    public void LaunchAndTeardown_DoNotWaitOnTheUiThread()
    {
        // The launcher stages and tears down from its UI thread; a hash that waits on async work posted back there
        // would never finish (this froze the first build of the add-on).
        File.WriteAllText(Path.Combine(_manager.BootloaderDir, "d3d8.dll"), "someone else's wrapper");
        var settings = new ReShadeSettings { Enabled = true };
        var work = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new BlockedUiContext());
            _manager.PrepareForLaunch(settings, _root);
            _manager.Teardown(settings);
            _manager.IsInstalled();
        });

        work.Start();

        Assert.True(work.Join(TimeSpan.FromSeconds(10)), "Staging or teardown blocked on the UI thread.");
    }

    [Fact]
    public void ExtractFromInstaller_FindsTheZipInsideAnExe()
    {
        var installer = Path.Combine(_root, "setup.exe");
        using (var file = File.Create(installer))
        {
            file.Write("MZ fake program with a stray PK\x03\x04 inside"u8);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true);
            using (var writer = new StreamWriter(zip.CreateEntry("ReShade32.dll").Open()))
            {
                writer.Write("the dll");
            }
        }

        var target = Path.Combine(_root, "out.dll");
        ReShadePackageManager.ExtractFromInstaller(installer, "ReShade32.dll", target);

        Assert.Equal("the dll", File.ReadAllText(target));
        Assert.Throws<InvalidDataException>(() => ReShadePackageManager.ExtractFromInstaller(installer, "ReShade64.dll", target));
    }

    [Fact]
    public void ExtractFromInstaller_ReadsAZipWhoseOffsetsCountFromItsOwnStart()
    {
        // ReShade's setup: a program with a zip built on its own and appended after it.
        var zipBytes = new MemoryStream();
        using (var zip = new ZipArchive(zipBytes, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("ReShade32.dll").Open()))
        {
            writer.Write("appended dll");
        }

        var installer = Path.Combine(_root, "ReShade_Setup.exe");
        File.WriteAllBytes(installer, [.. "MZ program bytes, PK\x03\x04 a false start, more bytes"u8, .. zipBytes.ToArray()]);

        var target = Path.Combine(_root, "appended.dll");
        ReShadePackageManager.ExtractFromInstaller(installer, "ReShade32.dll", target);

        Assert.Equal("appended dll", File.ReadAllText(target));
    }

    [Fact]
    public void ExtractWithoutTopFolder_DropsTheTopFolder_AndRefusesEscapes()
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("SweetFX-abc/Shaders/SweetFX/SMAA.fx").Open().Dispose();
        }

        var target = Path.Combine(_root, "shaders");
        stream.Position = 0;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        {
            ReShadePackageManager.ExtractWithoutTopFolder(zip, target);
        }

        Assert.True(File.Exists(Path.Combine(target, "Shaders", "SweetFX", "SMAA.fx")));

        var evil = new MemoryStream();
        using (var zip = new ZipArchive(evil, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("top/../../escape.fx").Open().Dispose();
        }

        evil.Position = 0;
        using var bad = new ZipArchive(evil, ZipArchiveMode.Read);
        Assert.Throws<InvalidDataException>(() => ReShadePackageManager.ExtractWithoutTopFolder(bad, target));
    }

    [Fact]
    public void BuildIni_PointsAtBothShaderPacksAndCustomShaders()
    {
        var ini = _manager.BuildIni(new ReShadeSettings { ActiveShaderPreset = "Minimal" }, @"C:\Shots");

        Assert.Contains(Path.Combine(_manager.CustomShadersDir, "**"), ini);
        Assert.Contains(Path.Combine(_manager.Root, "shaders", "reshade-shaders", "Shaders", "**"), ini);
        Assert.Contains(Path.Combine(_manager.Root, "shaders", "sweetfx", "Shaders", "**"), ini);
        Assert.Contains("PresetPath=" + Path.Combine(_manager.PresetsDir, "Minimal.ini"), ini);
        Assert.Contains("SavePath=C:\\Shots", ini);
        Assert.Contains("DepthCopyBeforeClears=1", ini);
        Assert.Contains("KeyOverlay=36,0,0,0", ini);

        // An unknown preset name falls back to Default.
        Assert.Contains(Path.Combine(_manager.PresetsDir, "Default.ini"), _manager.BuildIni(new ReShadeSettings { ActiveShaderPreset = "Nope" }, @"C:\Shots"));
    }

    [Fact]
    public void PresetText_ListsTechniquesInOrder() =>
        Assert.Equal("Techniques=SMAA@SMAA.fx,Vibrance@Vibrance.fx\r\nTechniqueSorting=SMAA@SMAA.fx,Vibrance@Vibrance.fx\r\n",
            ReShadePackageManager.PresetText(["SMAA@SMAA.fx", "Vibrance@Vibrance.fx"]));

    [Fact]
    public void Is32BitDll_RejectsWhatIsNotOne()
    {
        var text = Path.Combine(_root, "d3d8.dll");
        File.WriteAllText(text, "not a dll at all, just some text that is long enough to read a header from....");
        Assert.False(ReShadePackageManager.Is32BitDll(text));
    }
}
