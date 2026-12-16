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

// Batch 3: the seasonal default theme and Discord Rich Presence.

public class SeasonalThemeTests
{
    [Fact]
    public void December_DefaultsToChristmasWithSnow_UntilTheUserChooses()
    {
        var december = new DateTime(2026, 12, 16);
        var appearance = new AppearanceSettings();
        Assert.Equal((LauncherTheme.Christmas, true), appearance.Effective(december));
        Assert.Equal((LauncherTheme.Default, false), appearance.Effective(new DateTime(2027, 1, 2)));

        appearance.Theme = LauncherTheme.Default;
        appearance.Snow = false;
        appearance.Chosen = true;
        Assert.Equal((LauncherTheme.Default, false), appearance.Effective(december));

        appearance.Theme = LauncherTheme.Halloween;
        Assert.Equal((LauncherTheme.Halloween, false), appearance.Effective(december));
    }
}

public class DiscordPresenceTests
{
    [Fact]
    public void ActivityCommand_HasTheActivityAndIcon()
    {
        var since = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        var json = System.Text.Json.Nodes.JsonNode.Parse(
            Discord.DiscordPresence.ActivityCommand("123", new("In Vana'diel", "Playing solo · Classic era, level 75", since), 42))!;

        Assert.Equal("SET_ACTIVITY", (string?)json["cmd"]);
        Assert.Equal(42, (int?)json["args"]!["pid"]);
        var activity = json["args"]!["activity"]!;
        Assert.Equal("In Vana'diel", (string?)activity["details"]);
        Assert.Equal("Playing solo · Classic era, level 75", (string?)activity["state"]);
        Assert.Equal(since.ToUnixTimeSeconds(), (long?)activity["timestamps"]!["start"]);
        Assert.Equal("localxi", (string?)activity["assets"]!["large_image"]);
    }

    [Fact]
    public void ActivityCommand_Null_ClearsThePresence()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(Discord.DiscordPresence.ActivityCommand("123", null, 42))!;
        Assert.Null(json["args"]!["activity"]);
    }

    [Fact]
    public void WithoutAnApplicationId_NothingIsSent()
    {
        using var presence = new Discord.DiscordPresence("");
        Assert.False(presence.IsAvailable);
        presence.Set(new("In the launcher", null, null));
        Assert.False(presence.IsConnected);
    }
}
