using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace LocalXI.Core.Server;

/// <summary>
/// Makes the server programs use UTF-8 for Windows' "ANSI" text conversions, whatever the PC's language for
/// non-Unicode programs is.
/// <para>
/// LandSandBoat's item names are UTF-8, and 44 of them have symbols (hume_♂_mannequin, ♪raptor). Loading items, the map
/// server builds each item's script path from its name with std::filesystem, which decodes it with the PC's ANSI code
/// page. On English and Western European Windows every byte decodes; with Japanese, Chinese, Korean, Greek and other
/// settings some don't, and xi_map stops at "loading items" with "No mapping for the Unicode character exists in the
/// target multi-byte code page". Windows 10 1903 and later honour an activeCodePage of UTF-8 in a program's manifest,
/// which makes those conversions UTF-8 for that program only, so LocalXI adds it to the server's own manifests.
/// </para>
/// </summary>
public static class Utf8CodePage
{
    private const string Marker = "activeCodePage";

    private const string Setting =
        "  <application xmlns=\"urn:schemas-microsoft-com:asm.v3\">\n" +
        "    <windowsSettings>\n" +
        "      <activeCodePage xmlns=\"http://schemas.microsoft.com/SMI/2019/WindowsSettings\">UTF-8</activeCodePage>\n" +
        "    </windowsSettings>\n" +
        "  </application>\n";

    private const string DefaultManifest =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" +
        "<assembly xmlns=\"urn:schemas-microsoft-com:asm.v1\" manifestVersion=\"1.0\">\n" +
        "</assembly>\n";

    /// <summary>The manifest with the UTF-8 setting added, or null when it already has a code page setting.</summary>
    public static string? WithUtf8(string? manifest)
    {
        manifest = string.IsNullOrWhiteSpace(manifest) ? DefaultManifest : manifest.TrimEnd('\0');
        if (manifest.Contains(Marker, StringComparison.Ordinal))
        {
            return null;
        }

        var end = manifest.LastIndexOf("</assembly>", StringComparison.Ordinal);
        if (end < 0)
        {
            throw new InvalidDataException("The program's manifest isn't one LocalXI can read.");
        }

        return manifest[..end] + Setting + manifest[end..];
    }

    /// <summary>
    /// Adds the setting to each server program in the folder that lacks it. Returns what went wrong, if anything; a
    /// program that can't be changed (in use, read-only) still runs as before.
    /// </summary>
    public static IReadOnlyList<string> Apply(string serverDirectory)
    {
        var problems = new List<string>();
        if (!OperatingSystem.IsWindows())
        {
            return problems;
        }

        foreach (var exe in Directory.EnumerateFiles(serverDirectory, "xi_*.exe"))
        {
            try
            {
                var (manifest, language) = ReadManifest(exe);
                if (WithUtf8(manifest) is { } updated)
                {
                    WriteManifest(exe, updated, language);
                }
            }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                problems.Add($"Couldn't set {Path.GetFileName(exe)} to UTF-8 text ({e.Message}). On Windows set to an Asian or other non-Western language it may stop while loading items.");
            }
        }

        return problems;
    }

    public static bool IsApplied(string exe) => ReadManifest(exe).Manifest?.Contains(Marker, StringComparison.Ordinal) == true;

    /// <summary>The program's manifest and the language it is stored under (replacing it needs the same one).</summary>
    private static (string? Manifest, ushort Language) ReadManifest(string exe)
    {
        var module = LoadLibraryEx(exe, IntPtr.Zero, LoadLibraryAsDatafile | LoadLibraryAsImageResource);
        if (module == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var resource = FindResource(module, (IntPtr)1, (IntPtr)RtManifest);
            if (resource == IntPtr.Zero)
            {
                return (null, 0);
            }

            ushort language = 0;
            EnumResourceLanguages(module, (IntPtr)RtManifest, (IntPtr)1, (_, _, _, lang, _) =>
            {
                language = lang;
                return false;
            }, IntPtr.Zero);

            var size = SizeofResource(module, resource);
            var data = LockResource(LoadResource(module, resource));
            var bytes = new byte[size];
            Marshal.Copy(data, bytes, 0, (int)size);
            return (Encoding.UTF8.GetString(bytes), language);
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    private static void WriteManifest(string exe, string manifest, ushort language)
    {
        var bytes = Encoding.UTF8.GetBytes(manifest);
        var update = BeginUpdateResource(exe, false);
        if (update == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        if (!UpdateResource(update, (IntPtr)RtManifest, (IntPtr)1, language, bytes, (uint)bytes.Length))
        {
            var error = Marshal.GetLastWin32Error();
            EndUpdateResource(update, true);
            throw new Win32Exception(error);
        }

        if (!EndUpdateResource(update, false))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private const int RtManifest = 24;
    private const uint LoadLibraryAsDatafile = 0x00000002;
    private const uint LoadLibraryAsImageResource = 0x00000020;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(IntPtr module);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr data);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SizeofResource(IntPtr module, IntPtr resource);

    private delegate bool EnumLanguagesProc(IntPtr module, IntPtr type, IntPtr name, ushort language, IntPtr param);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EnumResourceLanguages(IntPtr module, IntPtr type, IntPtr name, EnumLanguagesProc callback, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr BeginUpdateResource(string fileName, bool deleteExisting);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort language, byte[] data, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EndUpdateResource(IntPtr update, bool discard);
}
