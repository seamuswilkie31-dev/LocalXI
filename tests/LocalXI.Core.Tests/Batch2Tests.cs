using LocalXI.Core.Config;
using LocalXI.Core.News;
using LocalXI.Core.Server;

namespace LocalXI.Core.Tests;

// 0.3.0 Pre-Release Build 2: the blog, themes and the minimum game version note.

public class BlogPostTests
{
    [Fact]
    public void Parse_ReadsTheHeaderAndBlocks()
    {
        var post = BlogPost.Parse("""
            Title: Hello
            Author: River
            Date: 16 December 2026
            ---
            First line
            joins the second.

            ## Heading
            - one
            * two
            Last paragraph.
            """.Replace("\n", "\r\n"));

        Assert.Equal("Hello", post.Title);
        Assert.Equal("River", post.Author);
        Assert.Equal("16 December 2026", post.Date);
        Assert.Null(post.Build);
        Assert.Equal(
            [
                new BlogBlock(BlogBlockKind.Paragraph, "First line joins the second."),
                new BlogBlock(BlogBlockKind.Heading, "Heading"),
                new BlogBlock(BlogBlockKind.Bullet, "one"),
                new BlogBlock(BlogBlockKind.Bullet, "two"),
                new BlogBlock(BlogBlockKind.Paragraph, "Last paragraph."),
            ],
            post.Blocks);
    }

    [Fact]
    public void Parse_WithoutAHeader_TakesTheTitleFromTheFirstHeading()
    {
        var post = BlogPost.Parse("# Big news\nSome text.");
        Assert.Equal("Big news", post.Title);
        Assert.Single(post.Blocks);
    }

    [Fact]
    public void ShippedPost_HasATitleAndText()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LocalXI.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var post = BlogPost.Parse(File.ReadAllText(Path.Combine(dir.FullName, "src", "LocalXI.App", "Assets", "Blog", "latest.txt")));
        Assert.False(string.IsNullOrWhiteSpace(post.Title));
        Assert.NotEmpty(post.Blocks);
    }
}

public class AppearanceTests
{
    [Fact]
    public void Appearance_DefaultsAndSurvivesASave()
    {
        Assert.Equal(LauncherTheme.Default, new LauncherConfig().Appearance.Theme);
        Assert.False(new LauncherConfig().Appearance.Snow);

        var path = Path.Combine(Path.GetTempPath(), $"localxi-appearance-{Guid.NewGuid():N}.json");
        try
        {
            var config = new LauncherConfig { Appearance = { Theme = LauncherTheme.Halloween, Snow = true } };
            ConfigStore.Save(path, config);
            var loaded = ConfigStore.Load(path);
            Assert.Equal(LauncherTheme.Halloween, loaded.Appearance.Theme);
            Assert.True(loaded.Appearance.Snow);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MinimumClientText_NamesTheVersionAndDate()
    {
        Assert.Equal("Needs FFXI from 6 October 2026 (30261006_0) or newer", ServerPackage.MinimumClientText(null));
        Assert.Equal("Needs FFXI from 1 November 2026 (30261101_0) or newer", ServerPackage.MinimumClientText("30261101_0"));
    }
}
