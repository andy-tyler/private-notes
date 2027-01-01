using PrivateNotes.Poc04.Documents.Canonical;
using PrivateNotes.Poc04.Documents.Markdown;
using Xunit;

namespace PrivateNotes.Poc04.Tests;

public class MarkdownTests
{
    [Fact]
    public void Export_rich_document_reports_all_losses()
    {
        var doc = CanonicalDocument.Parse(File.ReadAllText(
            FixturePaths.All().First(p => p.EndsWith("inline.json"))));
        var result = MarkdownExporter.Export(doc);

        var reasons = result.Losses.Select(l => l.Reason).ToList();
        Assert.Contains(reasons, r => r.Contains("noteLink"));
        Assert.Contains(reasons, r => r.Contains("image"));
        Assert.Contains(reasons, r => r.Contains("attachment"));
        Assert.Contains(reasons, r => r.Contains("unknown"));
    }

    [Fact]
    public void Export_marks_document_has_underline_loss_only_expected()
    {
        var doc = CanonicalDocument.Parse(File.ReadAllText(
            FixturePaths.All().First(p => p.EndsWith("marks.json"))));
        var result = MarkdownExporter.Export(doc);
        // underline has no Markdown representation → reported as a loss.
        Assert.Contains(result.Losses, l => l.Reason.Contains("underline"));
        Assert.Contains("**bold**", result.Markdown);
        Assert.Contains("*italic*", result.Markdown);
        Assert.Contains("~~strike~~", result.Markdown);
        Assert.Contains("`code`", result.Markdown);
        Assert.Contains("[link](https://example.com/docs)", result.Markdown);
    }

    [Fact]
    public void Export_table_produces_gfm_table()
    {
        var doc = CanonicalDocument.Parse(File.ReadAllText(
            FixturePaths.All().First(p => p.EndsWith("table.json"))));
        var result = MarkdownExporter.Export(doc);
        Assert.Contains("| **Name** | Value |", result.Markdown);
        Assert.Contains("| --- |", result.Markdown);
        Assert.Contains("| alpha | 1 |", result.Markdown);
    }

    [Fact]
    public void Export_clean_document_has_no_losses()
    {
        var doc = CanonicalDocument.Parse(
            """{"schemaVersion":1,"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"hello **world**"}]}]}""");
        var result = MarkdownExporter.Export(doc);
        Assert.Empty(result.Losses);
        Assert.Equal("hello **world**\n\n", result.Markdown);
    }
}
