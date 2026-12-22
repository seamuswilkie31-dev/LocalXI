using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using LocalXI.Core.Game;

namespace LocalXI.App.ViewModels;

public sealed record CreditEntry(string Name, string By, string? Link = null)
{
    public bool HasLink => Link is not null;
}

/// <summary>The Credits page: the LocalXI team, and everything LocalXI is built on or can install, with its makers.</summary>
public sealed partial class CreditsViewModel(MainViewModel main) : PageViewModel(main)
{
    public IReadOnlyList<CreditEntry> Team { get; } =
    [
        new("River", "Lead Product Manager for LocalXI"),
        new("Seamus", "Compiling and shipping builds"),
        new("Claude Opus (Anthropic)", "Programming"),
        new("Gemini (Google)", "Technical Consulting"),
    ];

    /// <summary>The fan art shown on the Play page, and the mascot the app icon is made from.</summary>
    public IReadOnlyList<CreditEntry> Art { get; } =
        MascotArt.All.Select(art => new CreditEntry(art.Artist, art.File == "localximascot.png" ? "The LocalXI mascot (also the app icon)" : "Play page art")).ToList();

    /// <summary>Players who reported a bug that we then fixed.</summary>
    public IReadOnlyList<CreditEntry> BugReporters { get; } =
    [
        new("The Tricky Ginger", "Actively testing features, also solved an error with the launch process"),
        new("Alicat and Dukah", "For making us aware of progression halts in Life on the Frontier, group 2 merit points that couldn't be spent, and boats not appearing in Mhaura or Selbina"),
    ];

    public IReadOnlyList<CreditEntry> Server { get; } =
    [
        new("LandSandBoat server", "The LandSandBoat team and contributors (GPL-3.0)", "https://github.com/LandSandBoat/server"),
        new("Navigation meshes (xiNavmeshes)", "The LandSandBoat team (GPL-2.0)", "https://github.com/LandSandBoat/xiNavmeshes"),
        new("MariaDB", "The MariaDB Foundation (GPL-2.0)", "https://mariadb.org"),
        new("Python", "The Python Software Foundation (PSF-2.0)", "https://www.python.org"),
        new("MariaDB Connector/Python", "MariaDB Corporation (LGPL-2.1)", "https://github.com/mariadb-corporation/mariadb-connector-python"),
        new("packaging", "The Python Packaging Authority (Apache-2.0 / BSD-2-Clause)", "https://github.com/pypa/packaging"),
    ];

    public IReadOnlyList<CreditEntry> Client { get; } =
    [
        new("Ashita v4", "atom0s and the Ashita team (GPL-3.0)", "https://www.ashitaxi.com"),
        new("xiloader", "The LandSandBoat team (GPL-3.0)", "https://github.com/LandSandBoat/xiloader"),
        new("Microsoft Visual C++ Runtime", "Microsoft", "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"),
        new("d3d8to9 (optional ReShade add-on)", "crosire (BSD-2-Clause)", "https://github.com/crosire/d3d8to9"),
        new("ReShade (optional add-on)", "crosire and contributors (BSD-3-Clause)", "https://reshade.me"),
        new("SweetFX shaders (optional ReShade add-on)", "CeeJay.dk (MIT)", "https://github.com/CeeJayDK/SweetFX"),
    ];

    public IReadOnlyList<CreditEntry> LauncherParts { get; } =
    [
        new(".NET and WPF", "Microsoft and the .NET Foundation (MIT)", "https://dotnet.microsoft.com"),
        new("CommunityToolkit.Mvvm", "The .NET Foundation and contributors (MIT)", "https://github.com/CommunityToolkit/dotnet"),
        new("MySqlConnector", "Bradley Grainger and contributors (MIT)", "https://github.com/mysql-net/MySqlConnector"),
        new("BCrypt.Net-Next", "Chris McKee and contributors (MIT)", "https://github.com/BcryptNet/bcrypt.net"),
        new("Bouncy Castle", "The Legion of the Bouncy Castle (MIT)", "https://www.bouncycastle.org"),
    ];

    /// <summary>Every addon and plugin LocalXI can install, credited to its author's GitHub account.</summary>
    public IReadOnlyList<CreditEntry> Addons { get; } =
        AddonManager.Catalog.Append(AddonManager.Pivot)
            .Select(a => a.Repository is { } repo
                ? new CreditEntry(a.Name, "by " + repo.Split('/')[0], a.Homepage)
                : new CreditEntry(a.Name, "comes with Ashita: atom0s and the Ashita addon authors", a.Homepage))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public string Notice =>
        "FINAL FANTASY is a registered trademark of Square Enix Holdings Co., Ltd. LocalXI is a free, non-commercial fan project, " +
        "not affiliated with or endorsed by Square Enix, and is released under the GPL-3.0 like LandSandBoat, Ashita and xiloader.";

    [RelayCommand]
    private static void OpenLink(string? url)
    {
        if (url is { Length: > 0 } && url.StartsWith("https://", StringComparison.Ordinal))
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
    }
}
