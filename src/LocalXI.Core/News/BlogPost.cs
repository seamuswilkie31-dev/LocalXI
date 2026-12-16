namespace LocalXI.Core.News;

public enum BlogBlockKind
{
    Paragraph,
    Heading,
    Bullet,
}

public sealed record BlogBlock(BlogBlockKind Kind, string Text);

/// <summary>
/// A post for the launcher's Blog page. Posts are plain text so whoever writes one needs no tools:
/// <code>
/// Title: Your Christmas Wishes Have Been Answered!
/// Author: River
/// Date: 16 December 2026
/// Build: LocalXI 0.3.0 Pre-Release Build 2
/// ---
/// A paragraph. Lines next to each other join into one paragraph; a blank line starts the next.
///
/// ## A heading
/// - a bullet point
/// </code>
/// </summary>
public sealed record BlogPost(string Title, string? Author, string? Date, string? Build, IReadOnlyList<BlogBlock> Blocks)
{
    public static BlogPost Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        string title = "", author = "", date = "", build = "";
        var start = 0;
        var hasHeader = Array.Exists(lines, line => line.Trim() == "---");
        if (hasHeader)
        {
            for (; start < lines.Length && lines[start].Trim() != "---"; start++)
            {
                var line = lines[start];
                var colon = line.IndexOf(':');
                if (colon < 0)
                {
                    continue;
                }

                var value = line[(colon + 1)..].Trim();
                switch (line[..colon].Trim().ToLowerInvariant())
                {
                    case "title": title = value; break;
                    case "author": author = value; break;
                    case "date": date = value; break;
                    case "build": build = value; break;
                }
            }

            start++;
        }

        var blocks = new List<BlogBlock>();
        var paragraph = new List<string>();
        void EndParagraph()
        {
            if (paragraph.Count > 0)
            {
                blocks.Add(new BlogBlock(BlogBlockKind.Paragraph, string.Join(" ", paragraph)));
                paragraph.Clear();
            }
        }

        for (var i = start; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0)
            {
                EndParagraph();
            }
            else if (line.StartsWith('#'))
            {
                EndParagraph();
                blocks.Add(new BlogBlock(BlogBlockKind.Heading, line.TrimStart('#').Trim()));
            }
            else if (line.StartsWith("- ") || line.StartsWith("* "))
            {
                EndParagraph();
                blocks.Add(new BlogBlock(BlogBlockKind.Bullet, line[2..].Trim()));
            }
            else
            {
                paragraph.Add(line);
            }
        }

        EndParagraph();
        if (title.Length == 0 && blocks.Count > 0 && blocks[0].Kind == BlogBlockKind.Heading)
        {
            title = blocks[0].Text;
            blocks.RemoveAt(0);
        }

        return new BlogPost(title, Empty(author), Empty(date), Empty(build), blocks);
    }

    private static string? Empty(string value) => value.Length == 0 ? null : value;
}
