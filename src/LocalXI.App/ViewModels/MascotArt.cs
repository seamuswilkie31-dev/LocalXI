namespace LocalXI.App.ViewModels;

/// <summary>
/// Art made for LocalXI by fans, shown beside the blog bubble on the Play page: one picked at random each time the
/// launcher opens, with its artist credited underneath. To add a piece, put the PNG (transparent background) in
/// Assets/Sprites and add a line here.
/// </summary>
public sealed record MascotArt(string File, string Artist)
{
    public static IReadOnlyList<MascotArt> All { get; } =
    [
        new("localximascot.png", "@Phireflipikedesigns"),
    ];

    /// <summary>The piece for this run of the launcher.</summary>
    public static MascotArt ThisLaunch { get; } = All[Random.Shared.Next(All.Count)];

    public string Source => $"pack://application:,,,/Assets/Sprites/{File}";

    public string Credit => $"Art provided by {Artist}";
}
