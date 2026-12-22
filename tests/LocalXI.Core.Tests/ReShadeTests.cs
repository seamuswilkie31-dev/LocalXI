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

    [Fact]
    public void Manifest_PinsEveryPart()
    {
        var parts = _manager.Manifest.Parts;
        Assert.Equal(["d3d8to9", "reshade", "reshade-shaders", "sweetfx"], parts.Select(p => p.Id));
        Assert.All(parts, p => Assert.Matches("^[0-9a-f]{64}$", p.Sha256));
        Assert.All(parts, p => Assert.StartsWith("https://", p.Url));
        Assert.Matches("^[0-9a-f]{64}$", _manager.Manifest["reshade"].EntrySha256!);
        Assert.Equal("ReShade32.dll", _manager.Manifest["reshade"].Entry);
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
