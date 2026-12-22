using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LocalXI.Core.Config;
using LocalXI.Core.Util;

namespace LocalXI.Core.Graphics;

/// <summary>One pinned download of the ReShade add-on (Graphics/reshade.json).</summary>
public sealed class ReShadePart
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }

    /// <summary>"file" (copied as is), "zip" (extracted, its top folder dropped) or "installer-zip" (one file taken
    /// out of the zip inside ReShade's setup program).</summary>
    public required string Kind { get; init; }

    public required string Url { get; init; }
    public required string Sha256 { get; init; }
    public required string InstallAs { get; init; }

    /// <summary><see cref="InstallAs"/> with Windows separators.</summary>
    public string InstallPath => InstallAs.Replace('/', Path.DirectorySeparatorChar);
    public string? Entry { get; init; }
    public string? EntrySha256 { get; init; }
    public string? License { get; init; }
    public string? Homepage { get; init; }
}

public sealed class ReShadeManifest
{
    public int FormatVersion { get; init; }
    public IReadOnlyList<ReShadePart> Parts { get; init; } = [];

    public ReShadePart this[string id] => Parts.First(p => p.Id == id);

    public static ReShadeManifest LoadEmbedded()
    {
        using var stream = typeof(ReShadeManifest).Assembly.GetManifestResourceStream("reshade.json")
            ?? throw new InvalidOperationException("reshade.json is missing from the build.");
        return JsonSerializer.Deserialize<ReShadeManifest>(stream, JsonDefaults.Options)
            ?? throw new InvalidDataException("reshade.json is empty.");
    }
}

/// <summary>
/// The optional ReShade add-on: FINAL FANTASY XI is a Direct3D 8 game, so crosire's d3d8to9 (d3d8.dll) turns it into
/// Direct3D 9, where ReShade (as d3d9.dll) can add its effects.
/// <para>
/// Nothing is downloaded until the player asks. The files are kept in <c>graphics\reshade</c> under the launcher's
/// data folder, and only copied into Ashita's bootloader folder (where the game process starts, so Windows loads them
/// before its own) just before a launch with ReShade on. Every other launch, and every time the game closes, they are
/// taken out again, so the game runs on plain Direct3D 8 exactly as if the add-on had never been there. LocalXI only
/// removes DLLs whose SHA-256 it knows, so a d3d8.dll or d3d9.dll someone put there by hand is never touched.
/// </para>
/// <para>Self-contained on purpose: see docs/RESHADE.md for how to take it out of the launcher again.</para>
/// </summary>
public sealed class ReShadePackageManager(AppPaths paths, HttpClient http)
{
    /// <summary>A game that closes this soon after starting with ReShade on gets the offer to start again without it.</summary>
    public static readonly TimeSpan CrashWindow = TimeSpan.FromSeconds(20);

    public static readonly IReadOnlyList<string> Presets = ["Default", "Minimal", "Custom"];

    private const string WrapperDll = "d3d8.dll";
    private const string ReShadeDll = "d3d9.dll";
    private const string StagedListName = "staged.json";

    /// <summary>The player's ReShade.ini from their last session (with what they changed in ReShade's menu), and the
    /// launcher preset that session started with.</summary>
    private const string UserIniName = "user-ReShade.ini";
    private const string UserIniPresetName = "user-ReShade.preset";

    // ReShade's own files next to its DLL; nothing else uses these names, so they always go with it.
    private static readonly string[] ReShadeFiles = ["ReShade.ini", "ReShade.log", "ReShadePreset.ini"];

    // A d3d8.dll of the player's own may come with its settings file (atom0s's dx8to9 reads d3d8.ini).
    private static readonly string[] OwnWrapperSettings = ["d3d8.ini", "dx8to9.ini"];

    private static readonly Dictionary<string, string[]> PresetTechniques = new()
    {
        ["Default"] = ["SMAA@SMAA.fx", "LumaSharpen@LumaSharpen.fx", "Vibrance@Vibrance.fx"],
        ["Minimal"] = ["SMAA@SMAA.fx"],
    };

    public ReShadeManifest Manifest { get; } = ReShadeManifest.LoadEmbedded();

    /// <summary>For tests: the same manager with other pinned files (stand-ins they can install).</summary>
    internal ReShadePackageManager(AppPaths paths, HttpClient http, ReShadeManifest manifest)
        : this(paths, http) => Manifest = manifest;

    /// <summary>Where the downloaded add-on lives: graphics\reshade under the launcher's data folder.</summary>
    public string Root => Path.Combine(paths.DataRoot, "graphics", "reshade");

    /// <summary>Drop-in .fx shaders of the player's own (RTGI, MXAO...), kept when the add-on is uninstalled.</summary>
    public string CustomShadersDir => Path.Combine(Root, "custom-shaders");

    public string PresetsDir => Path.Combine(Root, "presets");

    /// <summary>The folder the game process (xiloader) starts from, where Windows looks for d3d8.dll first.</summary>
    public string BootloaderDir => Path.Combine(paths.AshitaDir, "bootloader");

    private string OwnWrapperDir => Path.Combine(Root, "own-wrapper");
    private string UserIniPath => Path.Combine(Root, UserIniName);
    private string UserIniPresetPath => Path.Combine(Root, UserIniPresetName);
    private string WrapperPath => Path.Combine(Root, Manifest["d3d8to9"].InstallPath);
    private string ReShadePath => Path.Combine(Root, Manifest["reshade"].InstallPath);
    private string ShadersDir => Path.Combine(Root, Manifest["reshade-shaders"].InstallPath);
    private string SweetFxDir => Path.Combine(Root, Manifest["sweetfx"].InstallPath);

    // ------------------------------------------------------------ installed?

    /// <summary>Whether hash-checked copies of d3d8to9 and ReShade, and both shader folders, are in place.</summary>
    public bool IsInstalled() =>
        FileMatches(WrapperPath, Manifest["d3d8to9"].Sha256) &&
        FileMatches(ReShadePath, Manifest["reshade"].EntrySha256) &&
        File.Exists(Path.Combine(ShadersDir, "Shaders", "ReShade.fxh")) &&
        Directory.Exists(Path.Combine(SweetFxDir, "Shaders"));

    public bool HasOwnWrapper(ReShadeSettings settings) =>
        settings.OwnWrapperSha256 is { } hash && FileMatches(Path.Combine(OwnWrapperDir, WrapperDll), hash);

    // ------------------------------------------------------------ download

    /// <summary>
    /// Downloads every part, checks each SHA-256, and only then puts them in place, so a failed or cancelled download
    /// leaves whatever was installed before exactly as it was. Progress runs from 0 to 1.
    /// </summary>
    public async Task DownloadAndInstallAsync(IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        var staging = Path.Combine(Root, ".staging");
        DeleteDirectory(staging);
        Directory.CreateDirectory(staging);
        try
        {
            var parts = Manifest.Parts;
            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                var index = i;
                var file = await DownloadAsync(part, new Progress<double>(f => progress?.Report((index + f) / parts.Count)), cancellationToken).ConfigureAwait(false);
                InstallPart(part, file, staging);
            }

            // Everything checked out: swap the parts in, keeping custom-shaders and presets.
            Directory.CreateDirectory(Root);
            foreach (var part in parts)
            {
                var from = Path.Combine(staging, part.InstallPath);
                var to = Path.Combine(Root, part.InstallPath);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (Directory.Exists(from))
                {
                    DeleteDirectory(to);
                    Directory.Move(from, to);
                }
                else
                {
                    File.Move(from, to, overwrite: true);
                }
            }

            Directory.CreateDirectory(CustomShadersDir);
            Directory.CreateDirectory(PresetsDir);
            progress?.Report(1);
        }
        finally
        {
            DeleteDirectory(staging);
        }
    }

    private async Task<string> DownloadAsync(ReShadePart part, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(new Uri(part.Url).AbsolutePath);
        var destination = Path.Combine(paths.Downloads, $"reshade-{part.Id}-{part.Version}{Path.GetExtension(name)}");
        if (FileMatches(destination, part.Sha256))
        {
            progress.Report(1);
            return destination;
        }

        Directory.CreateDirectory(paths.Downloads);
        var partial = destination + ".part";
        using (var response = await http.GetAsync(part.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var target = File.Create(partial);
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                received += read;
                if (total > 0)
                {
                    progress.Report(Math.Min(1, (double)received / total.Value));
                }
            }
        }

        var hash = await Hashing.Sha256FileAsync(partial, cancellationToken).ConfigureAwait(false);
        if (!Hashing.HashEquals(hash, part.Sha256))
        {
            File.Delete(partial);
            throw new InvalidDataException($"{part.Name} didn't match its pinned checksum, so it wasn't installed. Try again later.");
        }

        File.Move(partial, destination, overwrite: true);
        progress.Report(1);
        return destination;
    }

    private static void InstallPart(ReShadePart part, string file, string staging)
    {
        var target = Path.Combine(staging, part.InstallPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        switch (part.Kind)
        {
            case "file":
                File.Copy(file, target, overwrite: true);
                break;

            case "zip":
                using (var zip = ZipFile.OpenRead(file))
                {
                    ExtractWithoutTopFolder(zip, target);
                }

                break;

            case "installer-zip":
                ExtractFromInstaller(file, part.Entry!, target);
                if (!FileMatches(target, part.EntrySha256))
                {
                    throw new InvalidDataException($"{part.Entry} from the {part.Name} download didn't match its pinned checksum.");
                }

                break;

            default:
                throw new InvalidDataException($"Unknown kind \"{part.Kind}\" for {part.Name} in reshade.json.");
        }
    }

    /// <summary>Extracts a GitHub source zip (one top folder) into <paramref name="target"/>, refusing paths that leave it.</summary>
    internal static void ExtractWithoutTopFolder(ZipArchive zip, string target)
    {
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            var slash = entry.FullName.IndexOf('/');
            var relative = slash < 0 ? "" : entry.FullName[(slash + 1)..];
            if (relative.Length == 0)
            {
                continue;
            }

            var path = Path.GetFullPath(Path.Combine(target, relative));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The shader download has a file outside its folder ({entry.FullName}).");
            }

            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: true);
        }
    }

    /// <summary>
    /// ReShade's setup program carries its DLLs in a zip inside the .exe. Each "PK\3\4" in the file is tried as the start
    /// of that zip until one holds <paramref name="entryName"/>.
    /// </summary>
    internal static void ExtractFromInstaller(string installer, string entryName, string target)
    {
        var bytes = File.ReadAllBytes(installer);

        // Offsets in a zip appended to a program count from the start of the zip (ReShade's setup) or of the whole
        // file (some other tools); try the whole file first, then each place a zip could start.
        try
        {
            using var whole = ZipFile.OpenRead(installer);
            if (whole.GetEntry(entryName) is { } found)
            {
                found.ExtractToFile(target, overwrite: true);
                return;
            }
        }
        catch (InvalidDataException)
        {
        }

        ReadOnlySpan<byte> signature = [0x50, 0x4B, 0x03, 0x04];
        for (var offset = bytes.AsSpan().IndexOf(signature); offset >= 0;)
        {
            try
            {
                using var stream = new MemoryStream(bytes, offset, bytes.Length - offset, writable: false);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                if (zip.GetEntry(entryName) is { } entry)
                {
                    entry.ExtractToFile(target, overwrite: true);
                    return;
                }
            }
            catch (InvalidDataException)
            {
                // Not the start of a whole zip; keep looking.
            }

            var next = bytes.AsSpan(offset + 1).IndexOf(signature);
            offset = next < 0 ? -1 : offset + 1 + next;
        }

        throw new InvalidDataException($"{entryName} wasn't found inside {Path.GetFileName(installer)}.");
    }

    // ------------------------------------------------------------ the player's own d3d8.dll

    /// <summary>
    /// Uses the player's own d3d8.dll (for example atom0s's dx8to9 from his Discord) in place of d3d8to9. Any d3d8.ini
    /// or dx8to9.ini beside it comes along.
    /// </summary>
    public async Task UseOwnWrapperAsync(ReShadeSettings settings, string dllPath, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(Path.GetFileName(dllPath), WrapperDll, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Choose a file named d3d8.dll.");
        }

        if (!Is32BitDll(dllPath))
        {
            throw new InvalidDataException("That d3d8.dll isn't a 32-bit Windows DLL, so FINAL FANTASY XI couldn't load it.");
        }

        DeleteDirectory(OwnWrapperDir);
        Directory.CreateDirectory(OwnWrapperDir);
        var copy = Path.Combine(OwnWrapperDir, WrapperDll);
        File.Copy(dllPath, copy);
        foreach (var name in OwnWrapperSettings)
        {
            var beside = Path.Combine(Path.GetDirectoryName(dllPath)!, name);
            if (File.Exists(beside))
            {
                File.Copy(beside, Path.Combine(OwnWrapperDir, name));
            }
        }

        settings.OwnWrapperSha256 = await Hashing.Sha256FileAsync(copy, cancellationToken).ConfigureAwait(false);
    }

    public void ClearOwnWrapper(ReShadeSettings settings)
    {
        DeleteDirectory(OwnWrapperDir);
        settings.OwnWrapperSha256 = null;
    }

    internal static bool Is32BitDll(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.BaseStream.Length < 0x40 || reader.ReadUInt16() != 0x5A4D)
        {
            return false;
        }

        reader.BaseStream.Position = 0x3C;
        var peOffset = reader.ReadInt32();
        if (peOffset <= 0 || peOffset + 24 > reader.BaseStream.Length)
        {
            return false;
        }

        reader.BaseStream.Position = peOffset;
        if (reader.ReadUInt32() != 0x00004550)
        {
            return false;
        }

        var machine = reader.ReadUInt16();
        reader.BaseStream.Position = peOffset + 22;
        var characteristics = reader.ReadUInt16();
        return machine == 0x014C && (characteristics & 0x2000) != 0;
    }

    // ------------------------------------------------------------ launch

    /// <summary>
    /// Called just before every launch. With ReShade on and installed, puts the wrapper, ReShade and a fresh ReShade.ini
    /// in the bootloader folder and returns true; otherwise makes sure none of them are there and returns false.
    /// </summary>
    public bool PrepareForLaunch(ReShadeSettings settings, string screenshotsDir, Action<string>? log = null)
    {
        Teardown(settings, log);
        if (!settings.Enabled)
        {
            return false;
        }

        if (!IsInstalled())
        {
            log?.Invoke("ReShade is switched on but its files are missing or changed; starting on Direct3D 8. Download it again from Settings.");
            return false;
        }

        // Someone else's d3d8.dll or d3d9.dll in the folder: leave it alone rather than replace it.
        foreach (var name in new[] { WrapperDll, ReShadeDll })
        {
            if (File.Exists(Path.Combine(BootloaderDir, name)))
            {
                log?.Invoke($"ReShade wasn't loaded: {Path.Combine(BootloaderDir, name)} isn't one LocalXI put there, so it was left alone.");
                return false;
            }
        }

        var staged = new List<StagedFile>();
        try
        {
            var wrapper = HasOwnWrapper(settings) ? Path.Combine(OwnWrapperDir, WrapperDll) : WrapperPath;
            Stage(staged, wrapper, WrapperDll);
            if (HasOwnWrapper(settings))
            {
                foreach (var name in OwnWrapperSettings.Where(n => File.Exists(Path.Combine(OwnWrapperDir, n))))
                {
                    Stage(staged, Path.Combine(OwnWrapperDir, name), name);
                }
            }

            Stage(staged, ReShadePath, ReShadeDll);
            WritePresets();
            File.WriteAllText(Path.Combine(BootloaderDir, "ReShade.ini"), BuildLaunchIni(settings, screenshotsDir), Encoding.UTF8);
            File.WriteAllText(UserIniPresetPath, PresetName(settings));
            log?.Invoke($"ReShade {Manifest["reshade"].Version} on ({PresetName(settings)} preset, {(HasOwnWrapper(settings) ? "your own d3d8.dll" : "d3d8to9 " + Manifest["d3d8to9"].Version)}).");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"ReShade couldn't be set up ({e.Message}); starting on Direct3D 8.");
            Teardown(settings, log);
            return false;
        }
    }

    /// <summary>Copies one file into the bootloader folder and notes it (name and hash) before going on, so a
    /// teardown after a failure part-way still knows what to take out.</summary>
    private void Stage(List<StagedFile> staged, string source, string name)
    {
        staged.Add(new StagedFile(name, Hashing.Sha256File(source)));
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, StagedListName), JsonSerializer.Serialize(staged, JsonDefaults.Options));
        File.Copy(source, Path.Combine(BootloaderDir, name), overwrite: false);
    }

    /// <summary>
    /// Takes the add-on's files back out of the bootloader folder: the DLLs only when their hash is one LocalXI knows,
    /// ReShade's own ini and log always. Safe to call any time the game isn't running.
    /// </summary>
    public void Teardown(ReShadeSettings? settings = null, Action<string>? log = null)
    {
        var stagedList = Path.Combine(Root, StagedListName);
        var staged = ReadStaged(stagedList);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Manifest["d3d8to9"].Sha256,
            Manifest["reshade"].EntrySha256!,
        };
        known.UnionWith(staged.Select(s => s.Sha256));
        if (settings?.OwnWrapperSha256 is { } own)
        {
            known.Add(own);
        }

        // Keep what the player changed in ReShade's menu (depth, keys, preprocessor definitions...) for next time.
        // Only after a launch LocalXI set up, so a ReShade.ini someone else left in the folder isn't taken for theirs.
        if (staged.Count > 0)
        {
            SaveUserIni(log);
        }

        var removed = 0;
        foreach (var name in new[] { WrapperDll, ReShadeDll })
        {
            var path = Path.Combine(BootloaderDir, name);
            if (File.Exists(path) && known.Contains(Hashing.Sha256File(path)))
            {
                removed += TryDelete(path, log) ? 1 : 0;
            }
        }

        foreach (var name in staged.Select(s => s.Name).Where(OwnWrapperSettings.Contains).Concat(ReShadeFiles))
        {
            var path = Path.Combine(BootloaderDir, name);
            if (File.Exists(path))
            {
                removed += TryDelete(path, log) ? 1 : 0;
            }
        }

        if (File.Exists(stagedList))
        {
            File.Delete(stagedList);
        }

        if (removed > 0)
        {
            log?.Invoke("ReShade's files were taken out of the game folder; the game runs on plain Direct3D 8 until it's switched on again.");
        }
    }

    private void SaveUserIni(Action<string>? log)
    {
        var ini = Path.Combine(BootloaderDir, "ReShade.ini");
        try
        {
            if (File.Exists(ini) && Directory.Exists(Root))
            {
                File.Copy(ini, UserIniPath, overwrite: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Couldn't keep ReShade's settings from this session ({e.Message}); the next launch starts from LocalXI's.");
        }
    }

    private static List<StagedFile> ReadStaged(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<StagedFile>>(File.ReadAllText(path), JsonDefaults.Options) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static bool TryDelete(string path, Action<string>? log)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Couldn't remove {path}: {e.Message}");
            return false;
        }
    }

    private sealed record StagedFile(string Name, string Sha256);

    // ------------------------------------------------------------ ReShade.ini and presets

    private static string PresetName(ReShadeSettings settings) =>
        Presets.Contains(settings.ActiveShaderPreset) ? settings.ActiveShaderPreset : "Default";

    /// <summary>Default and Minimal are rewritten every launch; Custom starts as a copy of Default and is then the player's.</summary>
    private void WritePresets()
    {
        Directory.CreateDirectory(PresetsDir);
        foreach (var (name, techniques) in PresetTechniques)
        {
            File.WriteAllText(Path.Combine(PresetsDir, name + ".ini"), PresetText(techniques), Encoding.UTF8);
        }

        var custom = Path.Combine(PresetsDir, "Custom.ini");
        if (!File.Exists(custom))
        {
            File.WriteAllText(custom, PresetText(PresetTechniques["Default"]), Encoding.UTF8);
        }
    }

    internal static string PresetText(IReadOnlyList<string> techniques) =>
        $"Techniques={string.Join(',', techniques)}\r\nTechniqueSorting={string.Join(',', techniques)}\r\n";

    /// <summary>
    /// ReShade's settings for FINAL FANTASY XI: the shader folders (both downloaded packs and custom-shaders, searched
    /// recursively), the chosen preset, screenshots into LocalXI's Screenshots folder, and depth-buffer settings for
    /// the game (a plain, not reversed or upside-down, depth buffer, copied before the game clears it for its menus;
    /// the buffer is picked by matching the game's aspect ratio, so it follows whatever resolution Settings uses).
    /// </summary>
    internal string BuildIni(ReShadeSettings settings, string screenshotsDir)
    {
        string Recursive(string dir) => Path.Combine(dir, "**");
        var effects = new[] { Path.Combine(ShadersDir, "Shaders"), Path.Combine(SweetFxDir, "Shaders"), CustomShadersDir }.Select(Recursive);
        var textures = new[] { Path.Combine(ShadersDir, "Textures"), Path.Combine(SweetFxDir, "Textures"), CustomShadersDir }.Select(Recursive);
        var ini = new StringBuilder();
        ini.Append("; Written by LocalXI before each launch with ReShade on. Changes made in ReShade's menu are kept between\r\n");
        ini.Append("; sessions; the shader, texture, cache and screenshot folders are always set by LocalXI.\r\n");
        ini.Append("[GENERAL]\r\n");
        ini.Append($"EffectSearchPaths={string.Join(',', effects)}\r\n");
        ini.Append($"TextureSearchPaths={string.Join(',', textures)}\r\n");
        ini.Append($"PresetPath={Path.Combine(PresetsDir, PresetName(settings) + ".ini")}\r\n");
        ini.Append($"IntermediateCachePath={Path.Combine(Root, "cache")}\r\n");
        ini.Append("PerformanceMode=0\r\n");
        ini.Append("SkipLoadingDisabledEffects=1\r\n");
        ini.Append("PreprocessorDefinitions=RESHADE_DEPTH_INPUT_IS_REVERSED=0,RESHADE_DEPTH_INPUT_IS_UPSIDE_DOWN=0,RESHADE_DEPTH_INPUT_IS_LOGARITHMIC=0,RESHADE_DEPTH_LINEARIZATION_FAR_PLANE=1000\r\n");
        ini.Append("\r\n[DEPTH]\r\n");
        ini.Append("DisableINTZ=0\r\n");
        ini.Append("DepthCopyBeforeClears=1\r\n");
        ini.Append("DepthCopyAtClearIndex=0\r\n");
        ini.Append("UseAspectRatioHeuristics=1\r\n");
        ini.Append("\r\n[INPUT]\r\n");
        ini.Append("KeyOverlay=36,0,0,0\r\n"); // Home opens ReShade's menu.
        ini.Append("\r\n[OVERLAY]\r\n");
        ini.Append("TutorialProgress=4\r\n"); // Skip the first-run tutorial.
        ini.Append("ShowClock=0\r\n");
        ini.Append("ShowFPS=0\r\n");
        ini.Append("\r\n[SCREENSHOT]\r\n");
        ini.Append($"SavePath={screenshotsDir}\r\n");
        return ini.ToString();
    }

    /// <summary>Folders LocalXI always sets, whatever the saved ini says (they move if the data folder does).</summary>
    private static readonly (string Section, string Key)[] LauncherOwnedKeys =
    [
        ("GENERAL", "EffectSearchPaths"),
        ("GENERAL", "TextureSearchPaths"),
        ("GENERAL", "IntermediateCachePath"),
        ("SCREENSHOT", "SavePath"),
    ];

    /// <summary>
    /// The ReShade.ini for this launch: LocalXI's own, with the player's last session laid over it when there is one.
    /// </summary>
    private string BuildLaunchIni(ReShadeSettings settings, string screenshotsDir)
    {
        var launcher = BuildIni(settings, screenshotsDir);
        try
        {
            if (!File.Exists(UserIniPath))
            {
                return launcher;
            }

            // The preset picked in Settings wins once it changes; until then, one picked in ReShade's menu stays.
            var presetUnchanged = File.Exists(UserIniPresetPath) &&
                string.Equals(File.ReadAllText(UserIniPresetPath).Trim(), PresetName(settings), StringComparison.Ordinal);
            return MergeIni(launcher, File.ReadAllText(UserIniPath), presetUnchanged);
        }
        catch (IOException)
        {
            return launcher;
        }
    }

    /// <summary>
    /// The player's saved ReShade.ini with LocalXI's folders put back: everything they changed stays, settings they
    /// don't have come from LocalXI's, and the shader, texture, cache and screenshot folders are always LocalXI's.
    /// PresetPath stays theirs only when <paramref name="keepUserPreset"/> and that preset file still exists.
    /// </summary>
    internal static string MergeIni(string launcherIni, string userIni, bool keepUserPreset)
    {
        var launcher = ParseIni(launcherIni);
        var merged = ParseIni(userIni);
        foreach (var section in launcher)
        {
            var target = merged.Find(s => string.Equals(s.Name, section.Name, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                merged.Add(target = new IniSection(section.Name));
            }

            foreach (var (key, value) in section.Entries)
            {
                var index = target.Entries.FindIndex(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase));
                var owned = LauncherOwnedKeys.Any(k => string.Equals(k.Section, section.Name, StringComparison.OrdinalIgnoreCase) &&
                                                       string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase));
                if (string.Equals(key, "PresetPath", StringComparison.OrdinalIgnoreCase))
                {
                    owned = !(keepUserPreset && index >= 0 && File.Exists(target.Entries[index].Value));
                }

                if (index < 0)
                {
                    target.Entries.Add(new(key, value));
                }
                else if (owned)
                {
                    target.Entries[index] = new(key, value);
                }
            }
        }

        var text = new StringBuilder();
        foreach (var comment in launcherIni.Split('\n').Select(l => l.TrimEnd('\r')).TakeWhile(l => l.StartsWith(';')))
        {
            text.Append(comment).Append("\r\n");
        }

        foreach (var section in merged.Where(s => s.Entries.Count > 0))
        {
            if (section.Name.Length > 0)
            {
                text.Append(text.Length > 0 ? "\r\n" : "").Append('[').Append(section.Name).Append("]\r\n");
            }

            foreach (var (key, value) in section.Entries)
            {
                text.Append(key).Append('=').Append(value).Append("\r\n");
            }
        }

        return text.ToString();
    }

    internal sealed class IniSection(string name)
    {
        public string Name { get; } = name;
        public List<KeyValuePair<string, string>> Entries { get; } = [];
    }

    /// <summary>Sections and key=value lines, in file order; comments and blank lines are dropped.</summary>
    internal static List<IniSection> ParseIni(string text)
    {
        var current = new IniSection("");
        var sections = new List<IniSection> { current };
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var name = line[1..^1].Trim();
                current = sections.Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) ?? new IniSection(name);
                if (!sections.Contains(current))
                {
                    sections.Add(current);
                }

                continue;
            }

            var equals = line.IndexOf('=');
            if (equals > 0)
            {
                var key = line[..equals].Trim();
                var value = line[(equals + 1)..].Trim();
                var index = current.Entries.FindIndex(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    current.Entries[index] = new(key, value);
                }
                else
                {
                    current.Entries.Add(new(key, value));
                }
            }
        }

        return sections;
    }

    // ------------------------------------------------------------ uninstall

    /// <summary>
    /// Takes the add-on back out completely: out of the bootloader folder, then its downloaded files. The player's
    /// custom shaders stay unless <paramref name="keepCustomShaders"/> is false, and so do the ReShade settings they changed
    /// in game. ReShade is switched off.
    /// </summary>
    public Task UninstallAsync(ReShadeSettings settings, bool keepCustomShaders = true, Action<string>? log = null) => Task.Run(() =>
    {
        Teardown(settings, log);
        if (Directory.Exists(Root))
        {
            foreach (var dir in Directory.EnumerateDirectories(Root))
            {
                if (!keepCustomShaders || !string.Equals(Path.GetFullPath(dir), Path.GetFullPath(CustomShadersDir), StringComparison.OrdinalIgnoreCase))
                {
                    DeleteDirectory(dir);
                }
            }

            foreach (var file in Directory.EnumerateFiles(Root))
            {
                // The player's saved ReShade settings go with their custom shaders.
                if (keepCustomShaders && (file == UserIniPath || file == UserIniPresetPath))
                {
                    continue;
                }

                File.Delete(file);
            }

            if (!Directory.EnumerateFileSystemEntries(Root).Any())
            {
                Directory.Delete(Root);
            }
        }

        foreach (var download in Directory.Exists(paths.Downloads) ? Directory.EnumerateFiles(paths.Downloads, "reshade-*") : [])
        {
            File.Delete(download);
        }

        settings.Enabled = false;
        settings.OwnWrapperSha256 = null;
    });

    public bool HasCustomShaders() =>
        Directory.Exists(CustomShadersDir) && Directory.EnumerateFileSystemEntries(CustomShadersDir).Any();

    /// <summary>Whether ReShade settings from an earlier session are saved (changes made in ReShade's menu).</summary>
    public bool HasSavedSettings() => File.Exists(UserIniPath);

    // ------------------------------------------------------------ helpers

    private static bool FileMatches(string path, string? sha256) =>
        sha256 is not null && File.Exists(path) && Hashing.HashEquals(Hashing.Sha256File(path), sha256);

    private static void DeleteDirectory(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
