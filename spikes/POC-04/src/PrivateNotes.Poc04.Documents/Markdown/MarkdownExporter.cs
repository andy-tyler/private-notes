using System.Text;
using System.Text.Json.Nodes;
using PrivateNotes.Poc04.Documents.Canonical;

namespace PrivateNotes.Poc04.Documents.Markdown;

public sealed record MarkdownLoss(string Path, string Reason);

public sealed record MarkdownResult(string Markdown, IReadOnlyList<MarkdownLoss> Losses);

/// <summary>
/// Exports a canonical document to Markdown (GFM where possible) and
/// reports every construct that could not be represented faithfully.
/// FR-15: "report unsupported formatting".
/// </summary>
public static class MarkdownExporter
{
    public static MarkdownResult Export(CanonicalDocument doc)
    {
        var ctx = new ExportContext();
        var sb = new StringBuilder();
        ExportBlocks(doc.Content, sb, ctx, indent: 0, path: "$");
        return new MarkdownResult(sb.ToString(), ctx.Losses);
    }

    private sealed class ExportContext
    {
        public List<MarkdownLoss> Losses { get; } = new();
        public void Loss(string path, string reason) => Losses.Add(new MarkdownLoss(path, reason));
    }

    private static void ExportBlocks(JsonArray blocks, StringBuilder sb, ExportContext ctx, int indent, string path)
    {
        foreach (var block in blocks)
        {
            if (block is not JsonObject node) continue;
            var type = node["type"]?.GetValue<string>() ?? "";
            var nodePath = $"{path}/content[{ArrayIndex(blocks, block)}]";
            ExportBlock(node, type, sb, ctx, indent, nodePath);
        }
    }

    private static int ArrayIndex(JsonArray arr, JsonNode item)
    {
        for (var i = 0; i < arr.Count; i++)
            if (ReferenceEquals(arr[i], item)) return i;
        return -1;
    }

    private static void ExportBlock(JsonObject node, string type, StringBuilder sb, ExportContext ctx, int indent, string path)
    {
        var pad = new string(' ', indent * 2);
        switch (type)
        {
            case "paragraph":
                sb.Append(pad).Append(InlineText(node, ctx, path)).Append("\n\n");
                break;
            case "heading":
                var level = node["attrs"]?["level"]?.GetValue<int>() ?? 1;
                sb.Append(pad).Append('#', Math.Clamp(level, 1, 6)).Append(' ')
                  .Append(InlineText(node, ctx, path)).Append("\n\n");
                break;
            case "bulletList":
            case "orderedList":
                ExportList(node, type == "orderedList", sb, ctx, path);
                break;
            case "taskList":
                ExportTaskList(node, sb, ctx, path);
                break;
            case "listItem":
            case "taskItem":
                // Stray item outside a list: export contents as a bullet.
                ctx.Loss(path, $"{type} outside a list container");
                sb.Append(pad).Append("- ").Append(InlineChildren(node, ctx, path)).Append("\n\n");
                break;
            case "blockquote":
                var inner = new StringBuilder();
                ExportBlocks(Children(node), inner, ctx, 0, path);
                foreach (var line in inner.ToString().TrimEnd('\n').Split('\n'))
                    sb.Append(pad).Append("> ").AppendLine(line);
                sb.Append('\n');
                break;
            case "codeBlock":
                var lang = node["attrs"]?["language"]?.GetValue<string>() ?? "";
                sb.Append(pad).Append("```").Append(lang).Append('\n')
                  .Append(PlainText(node)).Append("```").Append("\n\n");
                break;
            case "table":
                ExportTable(node, sb, ctx, path);
                break;
            case "tableRow":
            case "tableHeader":
            case "tableCell":
                ctx.Loss(path, $"{type} outside a table");
                break;
            case "image":
                var imgId = node["attrs"]?["attachmentId"]?.GetValue<string>() ?? "?";
                ctx.Loss(path, "image is an attachment reference; Markdown export embeds no binary data");
                sb.Append(pad).Append($"![image]({imgId})\n\n");
                break;
            case "attachment":
                var attId = node["attrs"]?["attachmentId"]?.GetValue<string>() ?? "?";
                ctx.Loss(path, "attachment is binary data; Markdown export embeds no binary data");
                sb.Append(pad).Append($"[attachment: {attId}]\n\n");
                break;
            case "noteLink":
                var noteId = node["attrs"]?["noteId"]?.GetValue<string>() ?? "?";
                ctx.Loss(path, "noteLink targets an internal note id; not resolvable in Markdown");
                sb.Append(pad).Append(InlineChildren(node, ctx, path))
                  .Append($" <!-- note:{noteId} -->\n\n");
                break;
            case "horizontalRule":
                sb.Append(pad).Append("---\n\n");
                break;
            case "hardBreak":
                ctx.Loss(path, "hardBreak inside block context exported as blank line");
                sb.Append("\n");
                break;
            case "unknown":
                ctx.Loss(path, "unknown node type cannot be represented in Markdown");
                break;
            default:
                ctx.Loss(path, $"unhandled node type \"{type}\"");
                break;
        }
    }

    private static void ExportList(JsonObject list, bool ordered, StringBuilder sb, ExportContext ctx, string path)
    {
        var index = 1;
        foreach (var item in Children(list))
        {
            if (item is not JsonObject li) continue;
            var marker = ordered ? $"{index}. " : "- ";
            index++;
            sb.Append(marker).Append(InlineChildren(li, ctx, path)).Append('\n');
        }
        sb.Append('\n');
    }

    private static void ExportTaskList(JsonObject list, StringBuilder sb, ExportContext ctx, string path)
    {
        foreach (var item in Children(list))
        {
            if (item is not JsonObject li) continue;
            var mark = li["attrs"]?["checked"]?.GetValue<bool>() == true ? "x" : " ";
            sb.Append("- [").Append(mark).Append("] ").Append(InlineChildren(li, ctx, path)).Append('\n');
        }
        sb.Append('\n');
    }

    private static void ExportTable(JsonObject table, StringBuilder sb, ExportContext ctx, string path)
    {
        // table > tableRow > (tableHeader | tableCell)*. A "header row" is a
        // tableRow whose cells are all tableHeader.
        var rows = Children(table).OfType<JsonObject>()
            .Where(r => r["type"]?.GetValue<string>() == "tableRow")
            .Select(r => Children(r).OfType<JsonObject>().ToList())
            .Where(cells => cells.Count > 0)
            .ToList();
        if (rows.Count == 0) return;

        var cols = rows.Max(r => r.Count);
        var hasHeader = rows[0].All(c => c["type"]?.GetValue<string>() == "tableHeader");
        if (!hasHeader)
            ctx.Loss(path, "table has no header row; empty GFM header synthesized");

        void EmitRow(List<JsonObject> cells, bool header)
        {
            var rendered = cells.Select(c => InlineText(c, ctx, path)).ToList();
            while (rendered.Count < cols) rendered.Add("");
            sb.Append("| ").Append(string.Join(" | ", rendered.Select(EscapeCell))).Append(" |\n");
        }

        if (hasHeader)
        {
            EmitRow(rows[0], header: true);
            sb.Append("|").Append(string.Concat(Enumerable.Repeat(" --- |", cols))).Append('\n');
            rows.RemoveAt(0);
        }
        else
        {
            sb.Append("| ").Append(string.Join(" | ", Enumerable.Repeat("", cols))).Append(" |\n");
            sb.Append("|").Append(string.Concat(Enumerable.Repeat(" --- |", cols))).Append('\n');
        }
        foreach (var row in rows) EmitRow(row, header: false);
        sb.Append('\n');
    }

    private static string EscapeCell(string s) => s.Replace("|", "\\|").Replace("\n", " ");

    /// <summary>Inline markdown for a node's inline content (text runs and
    /// inline nodes like hardBreak/noteLink).</summary>
    private static string InlineText(JsonObject node, ExportContext ctx, string path)
    {
        if (Children(node) is not { Count: > 0 } children) return "";
        var sb = new StringBuilder();
        InlineChildrenInto(children, sb, ctx, path);
        return sb.ToString();
    }

    private static string InlineChildren(JsonObject node, ExportContext ctx, string path)
    {
        var sb = new StringBuilder();
        InlineChildrenInto(Children(node), sb, ctx, path);
        return sb.ToString();
    }

    private static void InlineChildrenInto(JsonArray children, StringBuilder sb, ExportContext ctx, string path)
    {
        foreach (var child in children)
        {
            if (child is not JsonObject c) continue;
            var type = c["type"]?.GetValue<string>() ?? "";
            switch (type)
            {
                case "text":
                    sb.Append(RenderText(c, ctx, path));
                    break;
                case "hardBreak":
                    sb.Append("  \n");
                    break;
                case "noteLink":
                    var nid = c["attrs"]?["noteId"]?.GetValue<string>() ?? "?";
                    ctx.Loss(path, "noteLink targets an internal note id; not resolvable in Markdown");
                    sb.Append(InlineText(c, ctx, path)).Append($" <!-- note:{nid} -->");
                    break;
                case "image":
                    var iid = c["attrs"]?["attachmentId"]?.GetValue<string>() ?? "?";
                    ctx.Loss(path, "image attachment reference cannot embed binary data in Markdown");
                    sb.Append($"![image]({iid})");
                    break;
                default:
                    // Block-level node nested inside inline context: render its text.
                    sb.Append(InlineText(c, ctx, path));
                    break;
            }
        }
    }

    private static string RenderText(JsonObject text, ExportContext ctx, string path)
    {
        var value = text["text"]?.GetValue<string>() ?? "";
        if (text["marks"] is not JsonArray marks || marks.Count == 0) return value;

        // Apply marks innermost-last so link wraps everything.
        var result = value;
        var ordered = marks.OfType<JsonObject>()
            .OrderBy(m => m["type"]?.GetValue<string>() == "link" ? 1 : 0)
            .ThenBy(m => m["type"]?.GetValue<string>() == "code" ? 1 : 0);
        foreach (var mark in ordered)
        {
            var mtype = mark["type"]?.GetValue<string>() ?? "";
            result = mtype switch
            {
                "bold" => $"**{result}**",
                "italic" => $"*{result}*",
                "strike" => $"~~{result}~~",
                "code" => $"`{result}`",
                "link" => $"[{result}]({mark["attrs"]?["href"]?.GetValue<string>()})",
                "underline" => Underscore(result, ctx, path),
                _ => result,
            };
        }
        return result;
    }

    private static string Underscore(string text, ExportContext ctx, string path)
    {
        ctx.Loss(path, "underline has no Markdown representation; emitted as plain text");
        return text;
    }

    /// <summary>Plain text content of a node subtree (for code blocks and
    /// table cells where formatting is not meaningful).</summary>
    private static string PlainText(JsonObject node)
    {
        var sb = new StringBuilder();
        CollectText(node, sb);
        return sb.ToString();
    }

    private static void CollectText(JsonNode? node, StringBuilder sb)
    {
        if (node is JsonObject obj)
        {
            if (obj["type"]?.GetValue<string>() == "text")
            {
                sb.Append(obj["text"]?.GetValue<string>());
                return;
            }
            if (obj["content"] is JsonArray content)
                foreach (var c in content) CollectText(c, sb);
        }
    }

    private static JsonArray Children(JsonObject node) =>
        node["content"] as JsonArray ?? new JsonArray();
}
