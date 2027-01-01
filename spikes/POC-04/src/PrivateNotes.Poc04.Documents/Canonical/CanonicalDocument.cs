using System.Text.Json;
using System.Text.Json.Nodes;

namespace PrivateNotes.Poc04.Documents.Canonical;

/// <summary>
/// Canonical document per schemas/document.v1.json: a ProseMirror-style
/// tree. Backed by <see cref="JsonNode"/> so unknown attributes and
/// <c>unknown</c> node payloads (<c>attrs.raw</c>) round-trip unchanged.
/// </summary>
public sealed class CanonicalDocument
{
    public const int SchemaVersion = 1;
    public const string DocType = "doc";

    public static readonly IReadOnlySet<string> NodeTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "paragraph", "heading", "bulletList", "orderedList", "taskList",
        "listItem", "taskItem", "blockquote", "codeBlock", "table",
        "tableRow", "tableHeader", "tableCell", "image", "attachment",
        "noteLink", "horizontalRule", "hardBreak", "unknown",
    };

    public static readonly IReadOnlySet<string> MarkTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "bold", "italic", "underline", "strike", "code", "link",
    };

    public static readonly IReadOnlySet<string> LinkSchemes = new HashSet<string>(StringComparer.Ordinal)
    {
        "https", "http", "mailto",
    };

    private CanonicalDocument(JsonObject root) => Root = root;

    public JsonObject Root { get; }

    public JsonArray Content => Root["content"] as JsonArray
        ?? throw new InvalidOperationException("document has no content array");

    public static CanonicalDocument Parse(string json)
    {
        var node = JsonNode.Parse(json)
            ?? throw new DocumentFormatException("document is empty");
        if (node is not JsonObject obj)
            throw new DocumentFormatException("document root must be an object");
        return new CanonicalDocument(obj);
    }

    public CanonicalDocument Clone() => Parse(ToJson());

    public string ToJson() => Root.ToJsonString(SerializerOptions);

    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
    };

    /// <summary>Structural validation against schemas/document.v1.json plus
    /// the attribute rules in docs/design/documents-and-import.md.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        ValidateRoot(errors);
        return errors;
    }

    public void ValidateOrThrow()
    {
        var errors = Validate();
        if (errors.Count > 0)
            throw new DocumentValidationException(errors);
    }

    private void ValidateRoot(List<string> errors)
    {
        if (Root["schemaVersion"] is not JsonValue sv || !sv.TryGetValue<int>(out var version) || version != SchemaVersion)
            errors.Add("$.schemaVersion must be 1");
        if (Root["type"] is not JsonValue tv || tv.GetValue<string>() != DocType)
            errors.Add("$.type must be \"doc\"");
        if (Root["content"] is not JsonArray content)
        {
            errors.Add("$.content must be an array");
            return;
        }
        for (var i = 0; i < content.Count; i++)
        {
            if (content[i] is JsonObject top && top["type"]?.GetValue<string>() == "text")
            {
                errors.Add($"$.content[{i}]: top-level text nodes are not allowed (doc.content holds nodes only)");
                continue;
            }
            ValidateNode(content[i], $"$.content[{i}]", errors, isTopLevel: true);
        }
    }

    internal static void ValidateNode(JsonNode? node, string path, List<string> errors, bool isTopLevel = false)
    {
        if (node is not JsonObject obj)
        {
            errors.Add($"{path}: node must be an object");
            return;
        }
        var type = obj["type"]?.GetValue<string>();
        if (type is null)
        {
            errors.Add($"{path}: missing required \"type\"");
            return;
        }
        if (type == "text")
        {
            ValidateText(obj, path, errors);
            return;
        }
        if (!NodeTypes.Contains(type))
        {
            errors.Add($"{path}: unknown node type \"{type}\"");
            return;
        }
        ValidateAttrs(obj, type, path, errors);

        if (obj["content"] is JsonArray children)
        {
            for (var i = 0; i < children.Count; i++)
            {
                var childPath = $"{path}.content[{i}]";
                if (children[i] is JsonObject child && child["type"]?.GetValue<string>() == "text")
                    ValidateText(child, childPath, errors);
                else
                    ValidateNode(children[i], childPath, errors);
            }
        }
        else if (obj.ContainsKey("content") && obj["content"] is not null)
        {
            errors.Add($"{path}.content must be an array");
        }
    }

    private static void ValidateText(JsonObject obj, string path, List<string> errors)
    {
        if (obj["text"] is not JsonValue tv || tv.GetValue<string>() is null)
            errors.Add($"{path}: text node requires string \"text\"");
        if (obj["marks"] is JsonArray marks)
        {
            for (var i = 0; i < marks.Count; i++)
                ValidateMark(marks[i], $"{path}.marks[{i}]", errors);
        }
        else if (obj.ContainsKey("marks") && obj["marks"] is not null)
        {
            errors.Add($"{path}.marks must be an array");
        }
    }

    private static void ValidateMark(JsonNode? mark, string path, List<string> errors)
    {
        if (mark is not JsonObject obj)
        {
            errors.Add($"{path}: mark must be an object");
            return;
        }
        var type = obj["type"]?.GetValue<string>();
        if (type is null || !MarkTypes.Contains(type))
        {
            errors.Add($"{path}: mark type must be one of {string.Join(", ", MarkTypes)}");
            return;
        }
        if (type == "link")
        {
            var href = obj["attrs"]?["href"]?.GetValue<string>();
            if (href is null)
            {
                errors.Add($"{path}: link mark requires attrs.href");
                return;
            }
            var scheme = href.Split(':', 2)[0];
            if (!LinkSchemes.Contains(scheme))
                errors.Add($"{path}: link href scheme \"{scheme}\" not in {string.Join(", ", LinkSchemes)}");
        }
    }

    private static void ValidateAttrs(JsonObject node, string type, string path, List<string> errors)
    {
        var attrs = node["attrs"] as JsonObject;
        string? Attr(string name) => attrs?[name]?.GetValue<string>();

        switch (type)
        {
            case "heading":
                if (attrs?["level"] is not JsonValue lv || !lv.TryGetValue<int>(out var level) || level is < 1 or > 4)
                    errors.Add($"{path}: heading requires attrs.level integer 1-4");
                break;
            case "taskItem":
                if (attrs?["checked"] is not JsonValue ck || !ck.TryGetValue<bool>(out _))
                    errors.Add($"{path}: taskItem requires attrs.checked boolean");
                break;
            case "codeBlock":
                if (attrs?.ContainsKey("language") == true && attrs["language"] is not null
                    && attrs["language"] is not JsonValue)
                    errors.Add($"{path}: codeBlock attrs.language must be a string");
                break;
            case "image":
            case "attachment":
                if (Attr("attachmentId") is null)
                    errors.Add($"{path}: {type} requires attrs.attachmentId");
                break;
            case "noteLink":
                if (Attr("noteId") is null)
                    errors.Add($"{path}: noteLink requires attrs.noteId");
                break;
            case "unknown":
                if (attrs?["raw"] is null)
                    errors.Add($"{path}: unknown node requires attrs.raw with the original JSON");
                break;
        }
    }
}

public sealed class DocumentFormatException : Exception
{
    public DocumentFormatException(string message) : base(message) { }
}

public sealed class DocumentValidationException : Exception
{
    public DocumentValidationException(IReadOnlyList<string> errors)
        : base("document failed schema validation: " + string.Join("; ", errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}
