using System.Text.Json.Nodes;
using PrivateNotes.Poc04.Documents.Canonical;
using Xunit;

namespace PrivateNotes.Poc04.Tests;

public class CanonicalTests
{
    public static IEnumerable<object[]> FixtureFiles()
    {
        foreach (var path in FixturePaths.All())
            yield return new object[] { path };
    }

    [Theory]
    [MemberData(nameof(FixtureFiles))]
    public void Fixtures_validate(string path)
    {
        var doc = CanonicalDocument.Parse(File.ReadAllText(path));
        var errors = doc.Validate();
        Assert.True(errors.Count == 0, string.Join("; ", errors));
    }

    [Fact]
    public void Parse_rejects_non_object_root()
    {
        Assert.Throws<DocumentFormatException>(() => CanonicalDocument.Parse("[1,2]"));
        Assert.Throws<DocumentFormatException>(() => CanonicalDocument.Parse("null"));
    }

    [Theory]
    [InlineData("""{"schemaVersion":2,"type":"doc","content":[]}""", "schemaVersion")]
    [InlineData("""{"schemaVersion":1,"type":"note","content":[]}""", "type")]
    [InlineData("""{"schemaVersion":1,"type":"doc"}""", "content")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"text","text":"x"}]}""", "top-level text")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"heading","attrs":{"level":9},"content":[]}]}""", "level")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"heading","content":[]}]}""", "level")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"taskItem","content":[]}]}""", "checked")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"image","content":[]}]}""", "attachmentId")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"noteLink","content":[]}]}""", "noteId")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"unknown","content":[]}]}""", "raw")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"madeUpType"}]}""", "unknown node type")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"bold"},{"type":"link","attrs":{"href":"ftp://x"}}]}]}]}""", "scheme")]
    [InlineData("""{"schemaVersion":1,"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"blink"}]}]}]}""", "mark type")]
    public void Validate_rejects_invalid(string json, string expectedFragment)
    {
        var doc = CanonicalDocument.Parse(json);
        var errors = doc.Validate();
        Assert.NotEmpty(errors);
        Assert.Contains(errors, e => e.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Unknown_node_attrs_raw_survives_parse_serialize_byte_identical()
    {
        const string raw = "{\"type\":\"futureWidget\",\"version\":2,\"payload\":{\"x\":[1,2,3]}}";
        var json = "{\"schemaVersion\":1,\"type\":\"doc\",\"content\":[{\"type\":\"unknown\",\"attrs\":{\"raw\":"
            + System.Text.Json.JsonSerializer.Serialize(raw) + "}}]}";
        var doc = CanonicalDocument.Parse(json);
        doc.ValidateOrThrow();
        var roundTripped = CanonicalDocument.Parse(doc.ToJson());
        var attrs = roundTripped.Content[0]!["attrs"]!.AsObject();
        Assert.Equal(raw, attrs["raw"]!.GetValue<string>());
    }

    [Fact]
    public void Clone_produces_equal_document()
    {
        var path = FixturePaths.All().First(p => p.EndsWith("blocks.json"));
        var doc = CanonicalDocument.Parse(File.ReadAllText(path));
        Assert.True(JsonNode.DeepEquals(doc.Root, doc.Clone().Root));
    }
}
