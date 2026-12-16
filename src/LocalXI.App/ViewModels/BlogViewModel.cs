using System.IO;
using System.Windows;
using LocalXI.Core.News;

namespace LocalXI.App.ViewModels;

/// <summary>The Blog page: what's in the latest build, written by the team (Assets/Blog/latest.txt).</summary>
public sealed class BlogViewModel(MainViewModel main) : PageViewModel(main)
{
    public static BlogPost Latest { get; } = Load();

    public BlogPost Post => Latest;

    public string Byline => string.Join("  ·  ", new[] { Latest.Author, Latest.Date, Latest.Build }.Where(part => part is not null));

    private static BlogPost Load()
    {
        try
        {
            var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Blog/latest.txt"));
            if (resource is not null)
            {
                using var reader = new StreamReader(resource.Stream);
                return BlogPost.Parse(reader.ReadToEnd());
            }
        }
        catch (IOException)
        {
        }

        return new BlogPost("LocalXI", null, null, null, []);
    }
}
