namespace LocalXI.Core.Config;

/// <summary>
/// The optional ReShade add-on (Settings &gt; Display). Kept in its own class so the add-on can be taken out by
/// deleting this file, <c>Graphics/ReShadePackageManager.cs</c> and the few lines that use them (see docs/RESHADE.md).
/// </summary>
public sealed class ReShadeSettings
{
    /// <summary>Load ReShade with the game. Off by default; switched on once the add-on is downloaded.</summary>
    public bool Enabled { get; set; }

    /// <summary>"Default", "Minimal" or "Custom" (see <c>ReShadePackageManager.Presets</c>).</summary>
    public string ActiveShaderPreset { get; set; } = "Default";

    /// <summary>
    /// The player's own d3d8.dll (for example atom0s's dx8to9), used in place of d3d8to9 when set. Its SHA-256 is
    /// remembered so LocalXI only ever removes the copy it put in the game folder itself.
    /// </summary>
    public string? OwnWrapperSha256 { get; set; }
}
