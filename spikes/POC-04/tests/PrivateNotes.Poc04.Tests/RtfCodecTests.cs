using System.Text.Json.Nodes;
using PrivateNotes.Poc04.Documents.Canonical;
using PrivateNotes.Poc04.Documents.Editor;
using Xunit;

namespace PrivateNotes.Poc04.Tests;

/// <summary>
/// Pure codec round-trip: canonical → RTF → canonical, without the editor.
/// The harness covers the same path through a real RichEditBox.
/// </summary>
public class RtfCodecTests
{
    public static IEnumerable<object[]> FixtureFiles() =>
        FixturePaths.All().Select(p => new object[] { p });

    [Theory]
    [MemberData(nameof(FixtureFiles))]
    public void Codec_round_trip_preserves_document(string path)
    {
        var original = CanonicalDocument.Parse(File.ReadAllText(path));
        original.ValidateOrThrow();

        var rtf = RtfWriter.Write(original);
        var back = RtfReader.Read(rtf);
        back.ValidateOrThrow();

        Assert.True(
            JsonNode.DeepEquals(original.Root, back.Root),
            $"round-trip mismatch for {Path.GetFileName(path)}\n--- original ---\n{original.ToJson()}\n--- read back ---\n{back.ToJson()}");
    }

    [Fact]
    public void Writer_emits_metadata_anchor_per_block()
    {
        var doc = CanonicalDocument.Parse(
            """{"schemaVersion":1,"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"hi"}]}]}""");
        var rtf = RtfWriter.Write(doc);
        Assert.Contains("HYPERLINK \"https://pn.invalid/m?", rtf);
        Assert.Contains("\\u8203?", rtf);
    }

    [Fact]
    public void Code_mark_uses_metadata_channel()
    {
        var doc = CanonicalDocument.Parse(
            """{"schemaVersion":1,"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x=1","marks":[{"type":"code"}]}]}]}""");
        var rtf = RtfWriter.Write(doc);
        Assert.Contains("https://pn.invalid/c?", rtf);
        var back = RtfReader.Read(rtf);
        var marks = back.Content[0]!["content"]![0]!["marks"]!.AsArray();
        Assert.Contains(marks, m => m!["type"]!.GetValue<string>() == "code");
    }
}
