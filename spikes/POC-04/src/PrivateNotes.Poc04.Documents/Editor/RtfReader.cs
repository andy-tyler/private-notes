using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PrivateNotes.Poc04.Documents.Canonical;

namespace PrivateNotes.Poc04.Documents.Editor;

/// <summary>
/// Reads the RtfWriter subset back out of RTF — specifically the normalized
/// output produced by RichEditBox (GetText FormatRtf). Reconstructs the
/// canonical tree from the metadata anchor chains; visible formatting is
/// recovered from character/paragraph properties.
/// </summary>
public static class RtfReader
{
    public static CanonicalDocument Read(string rtf)
    {
        var parser = new Parser(rtf);
        var paras = parser.ParseDocument();
        return BuildCanonical(paras);
    }

    // ---------- RTF tokenizing ----------

    private sealed record Run(string Text, Marks Marks);
    private sealed record Field(string Url, List<Inline> Children);
    private abstract record Inline;
    private sealed record InlineRun(string Text, Marks Marks) : Inline;
    private sealed record InlineField(string Url, List<Inline> Children) : Inline;
    private sealed record InlineBreak : Inline;
    private sealed record Para(List<Inline> Items);

    private readonly record struct Marks(bool Bold, bool Italic, bool Underline, bool Strike, bool Code)
    {
        public static readonly Marks None = new(false, false, false, false, false);
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _pos;
        private Marks _marks = Marks.None;
        private string? _font;
        private readonly Dictionary<int, string> _fonts = new();
        private int _uc = 1;

        public Parser(string s) => _s = s;

        public List<Para> ParseDocument()
        {
            PreScanFontTable();
            var paras = new List<Para>();
            var items = new List<Inline>();
            ParseGroup(paras, items, depth: 0);
            FlushPara(paras, items);
            // Drop completely empty paragraphs (engine trailing artifacts).
            paras.RemoveAll(p => p.Items.Count == 0);
            return paras;
        }

        private void FlushPara(List<Para> paras, List<Inline> items)
        {
            if (items.Count > 0) paras.Add(new Para(items.ToList()));
            items.Clear();
        }

        // Parses a {...} group's contents until matching '}'.
        private void ParseGroup(List<Para> paras, List<Inline> items, int depth)
        {
            while (_pos < _s.Length)
            {
                var c = _s[_pos];
                if (c == '}') { _pos++; return; }
                if (c == '{')
                {
                    _pos++;
                    if (Match(@"\*")) { SkipStarGroupBody(); continue; }
                    if (IsDestinationWord()) { SkipStarGroupBody(); continue; }
                    var saved = _marks; var savedFont = _font;
                    ParseGroup(paras, items, depth + 1);
                    _marks = saved; _font = savedFont;
                    continue;
                }
                if (c == '\\') { ParseControl(paras, items, depth); continue; }
                // literal text run until next control char
                var start = _pos;
                while (_pos < _s.Length && _s[_pos] != '{' && _s[_pos] != '}' && _s[_pos] != '\\')
                    _pos++;
                if (_pos > start) AppendText(_s[start.._pos], items);
            }
        }

        private bool Match(string lit)
        {
            if (_s.AsSpan(_pos).StartsWith(lit)) { _pos += lit.Length; return true; }
            return false;
        }

        private static readonly HashSet<string> DestinationWords = new(StringComparer.Ordinal)
        {
            "fonttbl", "colortbl", "stylesheet", "listtable", "listoverridetable",
            "info", "private", "latentstyles", "rsidtbl", "xmlnstbl",
            "colorschememapping", "themedata", "generator", "company", "title",
            "subject", "author", "operator", "creatim", "revtim", "printim",
            "comment", "datafield", "filetbl", "keycode", "listtext", "pntext",
            "pn", "pnseclvl", "pntxta", "pntxtb", "pntxtc", "pncard", "pnnum",
        };

        // True when the upcoming control word names an RTF destination whose
        // contents must be skipped rather than parsed as document text.
        private bool IsDestinationWord()
        {
            var p = _pos;
            if (p >= _s.Length || _s[p] != '\\') return false;
            p++;
            var start = p;
            while (p < _s.Length && char.IsLetter(_s[p])) p++;
            return DestinationWords.Contains(_s[start..p]);
        }

        private void ParseControl(List<Para> paras, List<Inline> items, int depth)
        {
            _pos++; // backslash
            if (_pos >= _s.Length) return;
            var c = _s[_pos];
            if (c is '\'')
            {
                _pos++;
                var hex = _s.Substring(_pos, Math.Min(2, _s.Length - _pos));
                _pos += hex.Length;
                if (hex.Length == 2 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var b))
                    AppendText(Cp1252((byte)b), items);
                return;
            }
            if (char.IsLetter(c))
            {
                var start = _pos;
                while (_pos < _s.Length && char.IsLetter(_s[_pos])) _pos++;
                var word = _s[start.._pos];
                int? param = null;
                var sign = 1;
                if (_pos < _s.Length && (_s[_pos] == '-' || char.IsDigit(_s[_pos])))
                {
                    if (_s[_pos] == '-') { sign = -1; _pos++; }
                    var ns = _pos;
                    while (_pos < _s.Length && char.IsDigit(_s[_pos])) _pos++;
                    if (_pos > ns) param = sign * int.Parse(_s[ns.._pos]);
                }
                // Skip one delimiter space after control word.
                if (_pos < _s.Length && _s[_pos] == ' ') _pos++;
                HandleWord(word, param, paras, items, depth);
                return;
            }
            // Control symbol
            _pos++;
            switch (c)
            {
                case '~': AppendText("\u00A0", items); break;
                case '-': AppendText("\u00AD", items); break;
                case '_': AppendText("\u2011", items); break;
                default: break;
            }
            if (c == '{') AppendText("{", items);
            else if (c == '}') AppendText("}", items);
            else if (c == '\\') AppendText("\\", items);
        }

        private void HandleWord(string word, int? param, List<Para> paras, List<Inline> items, int depth)
        {
            switch (word)
            {
                case "par":
                case "cell":
                case "row":
                    FlushPara(paras, items);
                    break;
                case "line": items.Add(new InlineBreak()); break;
                case "tab": AppendText("\t", items); break;
                case "pard":
                case "ltrpar":
                case "ltrch":
                case "rtlch":
                case "ql":
                case "qc":
                case "qr":
                case "li":
                case "fi":
                case "sl":
                case "slmult1":
                case "nowidctlpar":
                case "trowd":
                case "trgaph108":
                case "trleft-108":
                case "cellx":
                case "clbrdrt":
                case "clbrdrb":
                case "brdrs":
                case "clvertalt":
                case "intbl":
                case "ts":
                case "tsrowd":
                case "viewkind4":
                case "uc1":
                case "uc":
                    if (word == "uc" && param is { } ucp) _uc = ucp;
                    break;
                case "b": _marks = _marks with { Bold = param != 0 }; break;
                case "i": _marks = _marks with { Italic = param != 0 }; break;
                case "ul": _marks = _marks with { Underline = param != 0 }; break;
                case "ulnone": case "ul0": _marks = _marks with { Underline = false }; break;
                case "strike": _marks = _marks with { Strike = param != 0 }; break;
                case "strike0": _marks = _marks with { Strike = false }; break;
                case "f": _font = param is { } f && _fonts.TryGetValue(f, out var fn) ? fn : null; break;
                case "fs": case "cf": case "highlight": break;
                case "field": ParseField(paras, items, depth); break;
                case "u":
                    {
                        // \uN is a UTF-16 code unit (may be a surrogate half);
                        // param holds the signed value. Skip uc fallback chars.
                        var n = (char)(short)(param ?? 0);
                        for (var i = 0; i < Math.Max(_uc, 0); i++)
                            if (_pos < _s.Length) _pos++;
                        AppendText(n.ToString(), items);
                        break;
                    }
                case "plain": _marks = Marks.None; _font = null; break;
                default: break; // unknown control words ignored
            }
        }

        private void ParseField(List<Para> paras, List<Inline> items, int depth)
        {
            // Position is just after the word "field". Expect groups:
            // {\*\fldinst INSTR}{\fldrslt ...}
            var url = "";
            List<Inline>? children = null;
            while (_pos < _s.Length)
            {
                // Leave the field group's closing '}' for the caller's
                // ParseGroup recursion to consume.
                if (_s[_pos] == '}') break;
                if (_s[_pos] == '{')
                {
                    _pos++;
                    if (Match(@"\*"))
                    {
                        // could be \*\fldinst or another destination
                        if (_s.AsSpan(_pos).StartsWith(@"\fldinst"))
                        {
                            _pos += @"\fldinst".Length;
                            SkipSpace();
                            var instr = ReadUntilBrace();
                            url = ExtractUrl(instr);
                            // closing '}' of the fldinst group
                            if (_pos < _s.Length && _s[_pos] == '}') _pos++;
                            continue;
                        }
                        SkipStarGroupBody();
                        continue;
                    }
                    var saved = _marks; var savedFont = _font;
                    var subItems = new List<Inline>();
                    var subParas = new List<Para>();
                    if (_s.AsSpan(_pos).StartsWith(@"\fldrslt"))
                    {
                        _pos += @"\fldrslt".Length;
                        SkipSpace();
                        ParseGroup(subParas, subItems, depth + 1);
                        children = subItems;
                        // absorb any sub-paragraphs as breaks
                        foreach (var sp in subParas) { children.Add(new InlineBreak()); children.AddRange(sp.Items); }
                    }
                    else
                    {
                        ParseGroup(subParas, subItems, depth + 1);
                    }
                    _marks = saved; _font = savedFont;
                    continue;
                }
                _pos++;
            }
            items.Add(new InlineField(url, children ?? new List<Inline>()));
        }

        private void SkipStarGroupBody()
        {
            var braceDepth = 1;
            while (_pos < _s.Length && braceDepth > 0)
            {
                if (_s[_pos] == '{') braceDepth++;
                else if (_s[_pos] == '}') braceDepth--;
                _pos++;
            }
        }

        private void SkipSpace()
        {
            while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++;
        }

        private string ReadUntilBrace()
        {
            var start = _pos;
            while (_pos < _s.Length && _s[_pos] != '}') _pos++;
            return _s[start.._pos];
        }

        private static string ExtractUrl(string instr)
        {
            var t = instr.Trim();
            if (!t.StartsWith("HYPERLINK", StringComparison.OrdinalIgnoreCase)) return "";
            var q1 = t.IndexOf('"');
            if (q1 < 0) return "";
            var q2 = t.IndexOf('"', q1 + 1);
            if (q2 < 0) return "";
            return t[(q1 + 1)..q2];
        }

        private void PreScanFontTable()
        {
            // fonttbl groups are skipped as destinations during parsing, so
            // scan for the table up front: {\fonttbl{\f0 Calibri;}...}
            var idx = _s.IndexOf(@"{\fonttbl", StringComparison.Ordinal);
            if (idx < 0) return;
            var start = idx + @"{\fonttbl".Length;
            var depth = 1;
            var p = start;
            while (p < _s.Length && depth > 0)
            {
                if (_s[p] == '{') depth++;
                else if (_s[p] == '}') depth--;
                p++;
            }
            var body = _s[start..(p - 1)];
            var i = 0;
            while (i < body.Length)
            {
                var m = System.Text.RegularExpressions.Regex.Match(body[i..], @"\\f(\d+)");
                if (!m.Success) break;
                var fontIdx = int.Parse(m.Groups[1].Value);
                i += m.Index + m.Length;
                var semi = body.IndexOf(';', i);
                if (semi < 0) break;
                var nameRaw = body[i..semi];
                var name = System.Text.RegularExpressions.Regex.Replace(nameRaw, @"\\[a-zA-Z]+-?\d*", "").Trim();
                if (name.Length > 0) _fonts[fontIdx] = name;
                i = semi + 1;
            }
        }

        private void AppendText(string text, List<Inline> items)
        {
            var t = text.Replace("\u200B", "");
            if (t.Length == 0) return;
            // RichEditBox substitutes Consolas for monospace fonts; accept
            // the common monospace names as a backup code signal.
            var code = _font is not null
                && (_font.Equals("Consolas", StringComparison.OrdinalIgnoreCase)
                    || _font.Equals("Courier New", StringComparison.OrdinalIgnoreCase)
                    || _font.Equals("Courier", StringComparison.OrdinalIgnoreCase));
            var marks = _marks with { Code = code };
            if (items.Count > 0 && items[^1] is InlineRun last && last.Marks.Equals(marks))
                items[^1] = new InlineRun(last.Text + t, marks);
            else
                items.Add(new InlineRun(t, marks));
        }
    }

    private static string Cp1252(byte b) => b switch
    {
        >= 0x80 and <= 0x9F => b switch
        {
            0x80 => "€",
            0x82 => "‚",
            0x83 => "ƒ",
            0x84 => "„",
            0x85 => "…",
            0x86 => "†",
            0x87 => "‡",
            0x88 => "ˆ",
            0x89 => "‰",
            0x8A => "Š",
            0x8B => "‹",
            0x8C => "Œ",
            0x8E => "Ž",
            0x91 => "‘",
            0x92 => "’",
            0x93 => "“",
            0x94 => "”",
            0x95 => "•",
            0x96 => "–",
            0x97 => "—",
            0x98 => "˜",
            0x99 => "™",
            0x9A => "š",
            0x9B => "›",
            0x9C => "œ",
            0x9E => "ž",
            0x9F => "Ÿ",
            _ => ((char)b).ToString(),
        },
        _ => ((char)b).ToString(),
    };

    // ---------- canonical reconstruction ----------

    private sealed record ChainNode(string T, int I, JsonObject? A)
    {
        public static ChainNode? FromJson(JsonNode? n)
        {
            if (n is not JsonObject o) return null;
            var t = o["t"]?.GetValue<string>();
            if (t is null) return null;
            var i = o["i"]?.GetValue<int>() ?? -1;
            return new ChainNode(t, i, o["a"] as JsonObject);
        }
    }

    private sealed record Entry(List<ChainNode> Chain, string MetaPayload, List<Inline> Items);

    private static readonly HashSet<string> ContainerTypes = new(StringComparer.Ordinal)
        { "bulletList", "orderedList", "taskList", "blockquote", "table", "tableRow", "tableHeader", "tableCell" };

    private static CanonicalDocument BuildCanonical(List<Para> paras)
    {
        var entries = new List<Entry>();
        foreach (var para in paras)
        {
            string? payload = null;
            List<ChainNode>? chain = null;
            foreach (var item in para.Items)
            {
                if (item is InlineField f && f.Url.StartsWith(RtfWriter.MetaPrefix, StringComparison.Ordinal))
                {
                    var b64 = f.Url[RtfWriter.MetaPrefix.Length..];
                    try
                    {
                        var json = RtfWriter.MetaDecode(b64);
                        var arr = JsonNode.Parse(json) as JsonArray;
                        if (arr is not null)
                        {
                            var nodes = arr.Select(ChainNode.FromJson).Where(c => c is not null).Cast<ChainNode>().ToList();
                            if (nodes.Count > 0)
                            {
                                payload ??= b64;
                                chain ??= nodes;
                            }
                        }
                    }
                    catch (JsonException) { /* malformed meta: treat as normal field */ }
                }
            }
            entries.Add(new Entry(chain ?? new List<ChainNode>(), payload ?? "", para.Items));
        }

        var root = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["type"] = "doc",
            ["content"] = new JsonArray(),
        };
        var map = new Dictionary<string, JsonObject>();

        foreach (var e in entries)
        {
            if (e.Chain.Count == 0)
            {
                // No metadata: preserve as a plain paragraph at top level.
                var content = BuildInline(e.Items, e.MetaPayload, isCodeBlock: false);
                ((JsonArray)root["content"]!).Add(new JsonObject { ["type"] = "paragraph", ["content"] = content });
                continue;
            }

            var self = e.Chain[^1];
            var ancestors = e.Chain.Take(e.Chain.Count - 1).ToList();
            var parent = EnsurePath(root, ancestors, map);
            var parentContent = ParentContent(parent);

            var node = new JsonObject { ["type"] = self.T };
            if (self.A is { } a && CleanAttrs(a) is { Count: > 0 } clean)
                node["attrs"] = clean;

            if (self.I >= 0)
                PlaceAt(parentContent, self.I, node);
            else
                parentContent.Add(node);

            switch (self.T)
            {
                case "paragraph":
                case "heading":
                case "listItem":
                case "taskItem":
                    {
                        var content = BuildInline(e.Items, e.MetaPayload, isCodeBlock: false);
                        if (content.Count > 0) node["content"] = content;
                        break;
                    }
                case "codeBlock":
                    {
                        var content = BuildInline(e.Items, e.MetaPayload, isCodeBlock: true);
                        if (content.Count > 0) node["content"] = content;
                        break;
                    }
                case "noteLink":
                    {
                        // Content lives inside the meta field's fldrslt.
                        var field = e.Items.OfType<InlineField>()
                            .FirstOrDefault(f => f.Url.StartsWith(RtfWriter.MetaPrefix, StringComparison.Ordinal)
                                && MetaChainLastIsNoteLink(f));
                        if (field is not null)
                        {
                            var content = BuildInline(field.Children, "", isCodeBlock: false);
                            if (content.Count > 0) node["content"] = content;
                        }
                        break;
                    }
                case "hardBreak":
                    break; // leaf
                default:
                    if (ContainerTypes.Contains(self.T))
                    {
                        node["content"] = new JsonArray();
                    }
                    // Leaf types: attrs only.
                    break;
            }
        }

        return CanonicalDocument.Parse(root.ToJsonString());
    }

    private static bool MetaChainLastIsNoteLink(InlineField f)
    {
        if (!f.Url.StartsWith(RtfWriter.MetaPrefix, StringComparison.Ordinal)) return false;
        try
        {
            var arr = JsonNode.Parse(RtfWriter.MetaDecode(f.Url[RtfWriter.MetaPrefix.Length..])) as JsonArray;
            return arr is { Count: > 0 }
                && arr[arr.Count - 1] is JsonObject last
                && last["t"]?.GetValue<string>() == "noteLink";
        }
        catch { return false; }
    }

    private static string PathKey(List<ChainNode> chain, int upto)
    {
        var sb = new StringBuilder();
        for (var i = 0; i <= upto && i < chain.Count; i++)
            sb.Append(chain[i].T).Append(':').Append(chain[i].I).Append('/');
        return sb.ToString();
    }

    private static JsonObject EnsurePath(JsonObject root, List<ChainNode> ancestors, Dictionary<string, JsonObject> map)
    {
        JsonObject current = root;
        for (var k = 0; k < ancestors.Count; k++)
        {
            var key = PathKey(ancestors, k);
            if (map.TryGetValue(key, out var existing)) { current = existing; continue; }
            var a = ancestors[k];
            var node = new JsonObject { ["type"] = a.T };
            if (a.A is { } attrs && CleanAttrs(attrs) is { Count: > 0 } cleanAttrs)
                node["attrs"] = cleanAttrs;
            node["content"] = new JsonArray();
            var content = ParentContent(current);
            if (a.I >= 0) PlaceAt(content, a.I, node); else content.Add(node);
            map[key] = node;
            current = node;
        }
        return current;
    }

    private static JsonArray ParentContent(JsonObject node)
    {
        if (node["content"] is JsonArray arr) return arr;
        var created = new JsonArray();
        node["content"] = created;
        return created;
    }

    private static void PlaceAt(JsonArray content, int index, JsonObject node)
    {
        while (content.Count <= index) content.Add(new JsonObject { ["type"] = "paragraph" });
        content[index] = node;
    }

    private static JsonArray BuildInline(List<Inline> items, string selfMetaPayload, bool isCodeBlock)
    {
        var result = new JsonArray();
        foreach (var item in items)
        {
            switch (item)
            {
                case InlineBreak:
                    result.Add(new JsonObject { ["type"] = "hardBreak" });
                    break;
                case InlineField f when f.Url.StartsWith(RtfWriter.CodePrefix, StringComparison.Ordinal):
                    {
                        // Code-mark channel: children get the code mark.
                        var children = BuildInline(f.Children, "", isCodeBlock);
                        AddMarkToTexts(children, new JsonObject { ["type"] = "code" });
                        foreach (var child in children) result.Add(child?.DeepClone());
                        break;
                    }
                case InlineField f when f.Url.StartsWith(RtfWriter.MetaPrefix, StringComparison.Ordinal):
                    {
                        // Self-meta field → skip. Other meta fields → inline node.
                        var b64 = f.Url[RtfWriter.MetaPrefix.Length..];
                        if (b64 == selfMetaPayload) break;
                        if (TryDecodeMetaChain(f, out var chain) && chain.Count > 0 && chain[^1].T == "noteLink")
                        {
                            var nl = new JsonObject { ["type"] = "noteLink" };
                            if (chain[^1].A is { } na && CleanAttrs(na) is { Count: > 0 } nAttrs)
                                nl["attrs"] = nAttrs;
                            var children = BuildInline(f.Children, "", isCodeBlock: false);
                            if (children.Count > 0) nl["content"] = children;
                            result.Add(nl);
                        }
                        break;
                    }
                case InlineField f:
                    {
                        // Real hyperlink: wrap children text with a link mark.
                        var children = BuildInline(f.Children, "", isCodeBlock);
                        foreach (var child in children)
                        {
                            if (child is not JsonObject co || co["type"]?.GetValue<string>() != "text")
                            {
                                result.Add(child?.DeepClone());
                                continue;
                            }
                            var clone = (JsonObject)co.DeepClone()!;
                            var marks = clone["marks"] as JsonArray ?? new JsonArray();
                            var hasLink = marks.OfType<JsonObject>().Any(m => m["type"]?.GetValue<string>() == "link");
                            if (!hasLink)
                                marks.Add(new JsonObject { ["type"] = "link", ["attrs"] = new JsonObject { ["href"] = f.Url } });
                            SortMarks(marks);
                            clone["marks"] = marks;
                            result.Add(clone);
                        }
                        break;
                    }
                case InlineRun run:
                    {
                        var text = run.Text;
                        if (text.Length == 0) break;
                        var marks = BuildMarks(run.Marks, isCodeBlock);
                        if (result.Count > 0 && result[^1] is JsonObject prev
                            && prev["type"]?.GetValue<string>() == "text"
                            && JsonNode.DeepEquals(prev["marks"] ?? new JsonArray(), marks))
                        {
                            prev["text"] = prev["text"]!.GetValue<string>() + text;
                            break;
                        }
                        var node = new JsonObject { ["type"] = "text", ["text"] = text };
                        if (marks.Count > 0) node["marks"] = marks;
                        result.Add(node);
                        break;
                    }
            }
        }
        return result;
    }

    private static bool TryDecodeMetaChain(InlineField f, out List<ChainNode> chain)
    {
        chain = new List<ChainNode>();
        if (!f.Url.StartsWith(RtfWriter.MetaPrefix, StringComparison.Ordinal)) return false;
        try
        {
            var arr = JsonNode.Parse(RtfWriter.MetaDecode(f.Url[RtfWriter.MetaPrefix.Length..])) as JsonArray;
            if (arr is null) return false;
            foreach (var n in arr)
                if (ChainNode.FromJson(n) is { } c) chain.Add(c);
            return chain.Count > 0;
        }
        catch { return false; }
    }

    // The writer stores the visual list marker ("• ", "1. ", "- [x] ") in
    // attrs["pre"] so it survives the editor; strip it on the way back.
    private static JsonObject CleanAttrs(JsonObject attrs)
    {
        var clone = attrs.DeepClone() as JsonObject ?? new JsonObject();
        clone.Remove("pre");
        return clone;
    }

    private static void AddMarkToTexts(JsonArray nodes, JsonObject mark)
    {
        foreach (var node in nodes)
        {
            if (node is not JsonObject o || o["type"]?.GetValue<string>() != "text") continue;
            var marks = o["marks"] as JsonArray ?? new JsonArray();
            var has = marks.OfType<JsonObject>().Any(m => m["type"]?.GetValue<string>() == mark["type"]?.GetValue<string>());
            if (!has) marks.Add(mark.DeepClone());
            SortMarks(marks);
            o["marks"] = marks;
        }
    }

    private static readonly string[] MarkOrder = { "bold", "italic", "underline", "strike", "code", "link" };

    private static void SortMarks(JsonArray marks)
    {
        var sorted = marks.OfType<JsonObject>()
            .OrderBy(m => Array.IndexOf(MarkOrder, m["type"]?.GetValue<string>() ?? ""))
            .ToList();
        marks.Clear();
        foreach (var m in sorted) marks.Add(m);
    }

    private static JsonArray BuildMarks(Marks m, bool isCodeBlock)
    {
        var marks = new JsonArray();
        if (m.Bold) marks.Add(new JsonObject { ["type"] = "bold" });
        if (m.Italic) marks.Add(new JsonObject { ["type"] = "italic" });
        if (m.Underline) marks.Add(new JsonObject { ["type"] = "underline" });
        if (m.Strike) marks.Add(new JsonObject { ["type"] = "strike" });
        if (m.Code && !isCodeBlock) marks.Add(new JsonObject { ["type"] = "code" });
        SortMarks(marks);
        return marks;
    }
}
