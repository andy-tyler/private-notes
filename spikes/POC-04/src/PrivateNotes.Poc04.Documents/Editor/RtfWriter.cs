using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PrivateNotes.Poc04.Documents.Canonical;

namespace PrivateNotes.Poc04.Documents.Editor;

/// <summary>
/// Serializes a canonical document to the RTF subset exchanged with
/// RichEditBox. Structure RTF cannot express natively (node types,
/// attributes, list semantics, attachment ids) is carried in invisible
/// metadata anchors: a ZWSP inside a HYPERLINK field pointing at
/// https://pn.invalid/m/&lt;base64url JSON&gt;. This is the spike's
/// stand-in for editor bookmarks/anchors; a production adapter would use
/// TOM ranges or an out-of-band channel instead.
/// </summary>
public static class RtfWriter
{
    internal const string MetaPrefix = "https://pn.invalid/m?";
    internal const string CodePrefix = "https://pn.invalid/c?";

    private static readonly JsonSerializerOptions JsonOpts = CanonicalDocument.SerializerOptions;

    public static string Write(CanonicalDocument doc)
    {
        var sb = new StringBuilder();
        sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0 Calibri;}{\f1 Courier New;}}{\colortbl;}\uc1 ");
        WriteBlocks(doc.Content, sb, Array.Empty<ChainItem>());
        return sb.ToString();
    }

    internal sealed record ChainItem(string T, int I, JsonObject? A)
    {
        public JsonObject ToJson()
        {
            var o = new JsonObject { ["t"] = T, ["i"] = I };
            if (A is { } a) o["a"] = a.DeepClone();
            return o;
        }
    }

    private static int IndexOf(JsonArray parent, JsonNode node)
    {
        for (var i = 0; i < parent.Count; i++)
            if (ReferenceEquals(parent[i], node)) return i;
        return -1;
    }

    // Returns the number of RTF paragraphs emitted. Containers that emit
    // nothing get a metadata-only paragraph so the reader can still place
    // them at their content index.
    private static int WriteBlocks(JsonArray blocks, StringBuilder sb, ChainItem[] chain)
    {
        var emitted = 0;
        foreach (var block in blocks)
        {
            if (block is not JsonObject node) continue;
            var type = node["type"]?.GetValue<string>() ?? "";
            var index = IndexOf(blocks, node);
            var nodeChain = chain.Append(Item(type, index, Attrs(node))).ToArray();
            switch (type)
            {
                case "bulletList":
                case "orderedList":
                case "taskList":
                    {
                        var n = WriteList(node, type, index, chain, sb);
                        if (n == 0) { WriteMetaOnly(sb, nodeChain); n = 1; }
                        emitted += n;
                        break;
                    }
                case "blockquote":
                    {
                        var n = WriteBlocks(Children(node), sb, nodeChain);
                        if (n == 0) { WriteMetaOnly(sb, nodeChain); n = 1; }
                        emitted += n;
                        break;
                    }
                case "table":
                    {
                        var n = WriteTable(node, index, chain, sb);
                        if (n == 0) { WriteMetaOnly(sb, nodeChain); n = 1; }
                        emitted += n;
                        break;
                    }
                default:
                    WriteBlockNode(node, type, index, sb, chain);
                    emitted++;
                    break;
            }
        }
        return emitted;
    }

    private static void WriteMetaOnly(StringBuilder sb, ChainItem[] chain)
    {
        sb.Append(@"\pard\plain\ltrpar");
        WriteMetaField(sb, chain);
        sb.Append(@"\par ");
    }

    private static ChainItem Item(string type, int index, JsonObject? attrs) => new(type, index, attrs);

    private static JsonArray Children(JsonObject node) =>
        node["content"] as JsonArray ?? new JsonArray();

    private static JsonObject? Attrs(JsonObject node) => node["attrs"] as JsonObject;

    private static int WriteList(JsonObject list, string listType, int listIndex, ChainItem[] chain, StringBuilder sb)
    {
        var listChain = chain.Append(Item(listType, listIndex, Attrs(list))).ToArray();
        var children = Children(list);
        var emitted = 0;
        var n = 0;
        foreach (var child in children)
        {
            if (child is not JsonObject item) continue;
            var itemType = item["type"]?.GetValue<string>() ?? "";
            if (itemType is not ("listItem" or "taskItem")) continue;
            var pre = listType switch
            {
                "bulletList" => "• ",
                "orderedList" => $"{++n}. ",
                "taskList" => item["attrs"]?["checked"]?.GetValue<bool>() == true ? "- [x] " : "- [ ] ",
                _ => "",
            };
            var itemAttrs = Attrs(item);
            if (pre.Length > 0)
            {
                itemAttrs = itemAttrs?.DeepClone() as JsonObject ?? new JsonObject();
                itemAttrs["pre"] = pre;
            }
            var itemChain = listChain.Append(Item(itemType, IndexOf(children, item), itemAttrs)).ToArray();
            var itemEmitted = WriteBlocks(Children(item), sb, itemChain);
            if (itemEmitted == 0) { WriteMetaOnly(sb, itemChain); itemEmitted = 1; }
            emitted += itemEmitted;
        }
        return emitted;
    }

    private static int WriteTable(JsonObject table, int tableIndex, ChainItem[] chain, StringBuilder sb)
    {
        var tableChain = chain.Append(Item("table", tableIndex, Attrs(table))).ToArray();
        var rows = Children(table).OfType<JsonObject>()
            .Where(r => r["type"]?.GetValue<string>() == "tableRow").ToList();
        if (rows.Count == 0) return 0;

        const int cellTwips = 4000;
        var emitted = 0;

        foreach (var row in rows)
        {
            var rowChain = tableChain.Append(Item("tableRow", IndexOf(Children(table), row), Attrs(row))).ToArray();
            var cells = Children(row).OfType<JsonObject>()
                .Where(c => c["type"]?.GetValue<string>() is "tableHeader" or "tableCell").ToList();
            sb.Append(@"\trowd \trgaph108 \trleft-108 ");
            for (var i = 1; i <= Math.Max(cells.Count, 1); i++)
                sb.Append(@"\clbrdrt \brdrs \clbrdrb \brdrs \cellx").Append(i * cellTwips).Append(' ');
            var rowEmitted = 0;
            foreach (var cell in cells)
            {
                var cellType = cell["type"]?.GetValue<string>() ?? "tableCell";
                var cellChain = rowChain.Append(Item(cellType, IndexOf(Children(row), cell), Attrs(cell))).ToArray();
                var cellEmitted = WriteBlocks(Children(cell), sb, cellChain);
                if (cellEmitted == 0) { WriteMetaOnly(sb, cellChain); cellEmitted = 1; }
                rowEmitted += cellEmitted;
                sb.Append(@"\cell ");
            }
            if (rowEmitted == 0) { WriteMetaOnly(sb, rowChain); rowEmitted = 1; }
            emitted += rowEmitted;
            sb.Append(@"\row ");
        }
        return emitted;
    }

    private static void WriteBlockNode(JsonObject node, string type, int index, StringBuilder sb, ChainItem[] chain)
    {
        var nodeChain = chain.Append(Item(type, index, Attrs(node))).ToArray();
        switch (type)
        {
            case "paragraph":
                Paragraph(nodeChain, null, sb);
                WriteMetaField(sb, nodeChain);
                WriteInline(Children(node), sb, nodeChain);
                sb.Append(@"\par ");
                break;
            case "heading":
                var level = node["attrs"]?["level"]?.GetValue<int>() ?? 1;
                Paragraph(nodeChain, level, sb);
                WriteMetaField(sb, nodeChain);
                WriteInline(Children(node), sb, nodeChain);
                sb.Append(@"\par ");
                break;
            case "codeBlock":
                Paragraph(nodeChain, null, sb);
                WriteMetaField(sb, nodeChain);
                WriteCodeContent(Children(node), sb, nodeChain);
                sb.Append(@"\par ");
                break;
            case "listItem":
            case "taskItem":
                // Stray item outside a list container.
                Paragraph(nodeChain, null, sb);
                WriteMetaField(sb, nodeChain);
                WriteInline(Children(node), sb, nodeChain);
                sb.Append(@"\par ");
                break;
            case "image":
            case "attachment":
            case "horizontalRule":
            case "unknown":
                Paragraph(nodeChain, null, sb);
                WriteMetaField(sb, nodeChain);
                sb.Append(Placeholder(type));
                sb.Append(@"\par ");
                break;
            case "noteLink":
                // Block-level noteLink: own paragraph whose content is the
                // inline meta field carrying its children.
                Paragraph(nodeChain, null, sb);
                WriteInlineMetaField(sb, nodeChain, Children(node), nodeChain);
                sb.Append(@"\par ");
                break;
            case "hardBreak":
                Paragraph(nodeChain, null, sb);
                WriteMetaField(sb, nodeChain);
                sb.Append(@"\line \par ");
                break;
            default:
                // Type the writer does not know: preserve via meta + placeholder.
                Paragraph(nodeChain, null, sb);
                WriteMetaField(sb, nodeChain);
                sb.Append(Placeholder(type));
                sb.Append(@"\par ");
                break;
        }
    }

    private static string Placeholder(string type) => type switch
    {
        "image" => @"[image] ",
        "attachment" => @"[attachment] ",
        "horizontalRule" => @"────────── ",
        "unknown" => @"[unknown content] ",
        _ => $"[{type}] ",
    };

    private static void Paragraph(ChainItem[] chain, int? headingLevel, StringBuilder sb)
    {
        sb.Append(@"\pard\plain\ltrpar");
        var indent = chain.Count(c => c.T is "listItem" or "taskItem" or "blockquote") * 720;
        if (indent > 0) sb.Append(@"\li").Append(indent).Append(' ');
        // No \b here: a paragraph-level bold would be read back as a bold
        // mark on every text node. Sizes match what RichEditBox emits for
        // its built-in heading styles (visual only; level rides in meta).
        if (headingLevel is { } h)
        {
            var size = h switch { 1 => 32, 2 => 26, 3 => 24, 4 => 22, _ => 20 };
            sb.Append(@"\fs").Append(size).Append(' ');
        }
    }

    private static void WriteMetaField(StringBuilder sb, ChainItem[] chain)
    {
        var b64 = MetaPayload(chain);
        sb.Append(@"{\field{\*\fldinst HYPERLINK """ + RtfWriter.MetaPrefix + b64 + @"""}{\fldrslt \u8203?}}");
    }

    private static void WriteInlineMetaField(StringBuilder sb, ChainItem[] chain, JsonArray children, ChainItem[] nodeChain)
    {
        var b64 = MetaPayload(nodeChain);
        sb.Append(@"{\field{\*\fldinst HYPERLINK """ + RtfWriter.MetaPrefix + b64 + @"""}{\fldrslt ");
        WriteInline(children, sb, nodeChain);
        sb.Append("}}");
    }

    private static string MetaPayload(ChainItem[] chain)
    {
        var json = JsonSerializer.Serialize(chain.Select(c => c.ToJson()).ToArray(), JsonOpts);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    internal static string MetaDecode(string b64)
    {
        b64 = b64.Replace('-', '+').Replace('_', '/');
        while (b64.Length % 4 != 0) b64 += '=';
        return Encoding.UTF8.GetString(Convert.FromBase64String(b64));
    }

    private static void WriteInline(JsonArray? content, StringBuilder sb, ChainItem[] chain)
    {
        if (content is null) return;
        foreach (var child in content)
        {
            if (child is not JsonObject c) continue;
            var type = c["type"]?.GetValue<string>() ?? "";
            switch (type)
            {
                case "text":
                    WriteTextRun(c, sb);
                    break;
                case "hardBreak":
                    sb.Append(@"\line ");
                    break;
                case "noteLink":
                    var linkChain = chain.Append(Item("noteLink", -1, Attrs(c))).ToArray();
                    WriteInlineMetaField(sb, linkChain, Children(c), linkChain);
                    break;
                default:
                    WriteInline(Children(c), sb, chain);
                    break;
            }
        }
    }

    private static void WriteCodeContent(JsonArray content, StringBuilder sb, ChainItem[] chain)
    {
        foreach (var child in content)
        {
            if (child is not JsonObject c) continue;
            var type = c["type"]?.GetValue<string>() ?? "";
            if (type == "text")
            {
                var href = LinkHref(c);
                var value = c["text"]?.GetValue<string>() ?? "";
                if (href is not null)
                {
                    sb.Append(@"{\field{\*\fldinst HYPERLINK """ + EscapeUrl(href) + @"""}{\fldrslt {\f1 ").Append(Escape(value)).Append("}}");
                }
                else
                {
                    sb.Append(@"{\f1 ").Append(Escape(value)).Append('}');
                }
            }
            else if (type == "hardBreak")
            {
                sb.Append(@"\line ");
            }
            else
            {
                WriteInline(new JsonArray(c), sb, chain);
            }
        }
    }

    private static void WriteTextRun(JsonObject text, StringBuilder sb)
    {
        var value = text["text"]?.GetValue<string>() ?? "";
        var marks = ReadMarks(text);
        var href = LinkHref(text);

        // Code rides in a metadata field: RichEditBox substitutes its own
        // monospace font, so font name alone is not a reliable signal.
        var inner = new StringBuilder();
        if (marks.Code)
        {
            inner.Append(@"{\field{\*\fldinst HYPERLINK """ + CodePrefix + CodePayload() + @"""}{\fldrslt ");
            WriteRunProps(value, marks with { Code = false }, inner);
            inner.Append("}}");
        }
        else
        {
            WriteRunProps(value, marks, inner);
        }

        if (href is not null)
        {
            sb.Append(@"{\field{\*\fldinst HYPERLINK """ + EscapeUrl(href) + @"""}{\fldrslt ");
            sb.Append(inner);
            sb.Append("}}");
            return;
        }
        sb.Append(inner);
    }

    private static string CodePayload()
    {
        var json = """{"c":1}""";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static void WriteRunProps(string value, Marks marks, StringBuilder sb)
    {
        var props = new StringBuilder();
        if (marks.Bold) props.Append(@"\b ");
        if (marks.Italic) props.Append(@"\i ");
        if (marks.Underline) props.Append(@"\ul ");
        if (marks.Strike) props.Append(@"\strike ");
        var code = marks.Code;
        if (props.Length == 0 && !code)
        {
            sb.Append(Escape(value));
            return;
        }
        sb.Append('{');
        if (code) sb.Append(@"\f1 ");
        sb.Append(props).Append(Escape(value)).Append('}');
    }

    private readonly record struct Marks(bool Bold, bool Italic, bool Underline, bool Strike, bool Code)
    {
        public static readonly Marks None = new(false, false, false, false, false);
    }

    private static Marks ReadMarks(JsonObject text)
    {
        var b = false; var i = false; var u = false; var s = false; var c = false;
        if (text["marks"] is JsonArray marks)
            foreach (var m in marks.OfType<JsonObject>())
                switch (m["type"]?.GetValue<string>())
                {
                    case "bold": b = true; break;
                    case "italic": i = true; break;
                    case "underline": u = true; break;
                    case "strike": s = true; break;
                    case "code": c = true; break;
                }
        return new Marks(b, i, u, s, c);
    }

    private static string? LinkHref(JsonObject text)
    {
        if (text["marks"] is not JsonArray marks) return null;
        foreach (var m in marks.OfType<JsonObject>())
            if (m["type"]?.GetValue<string>() == "link")
                return m["attrs"]?["href"]?.GetValue<string>();
        return null;
    }

    private static string EscapeUrl(string url) => url.Replace("\\", "\\\\").Replace("\"", "\\\"");

    internal static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '{': sb.Append(@"\{"); break;
                case '}': sb.Append(@"\}"); break;
                case '\\': sb.Append(@"\\"); break;
                case '\r': break;
                case '\n': sb.Append(@"\line "); break;
                case '\t': sb.Append(@"\tab "); break;
                default:
                    if (ch < 32 || ch > 126)
                    {
                        // UTF-16 code unit as a signed 16-bit value; '?' is
                        // the single fallback char the reader must skip.
                        sb.Append(@"\u").Append((short)ch).Append('?');
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                    break;
            }
        }
        return sb.ToString();
    }
}
