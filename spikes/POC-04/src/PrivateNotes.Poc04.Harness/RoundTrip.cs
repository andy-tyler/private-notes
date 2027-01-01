using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using PrivateNotes.Poc04.Documents.Canonical;
using PrivateNotes.Poc04.Documents.Editor;

namespace PrivateNotes.Poc04.Harness;

/// <summary>
/// Round-trip harness: canonical fixture → RtfWriter → real RichEditBox
/// (SetText/GetText FormatRtf) → RtfReader → canonical. Writes the
/// engine-normalized RTF and a machine-readable report per fixture.
/// </summary>
internal static class RoundTrip
{
    public static void Run(string fixturesDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var results = new JsonArray();

        foreach (var fixture in Directory.GetFiles(fixturesDir, "*.json").OrderBy(f => f))
        {
            var name = Path.GetFileNameWithoutExtension(fixture);
            var entry = new JsonObject { ["fixture"] = name };
            try
            {
                var original = CanonicalDocument.Parse(File.ReadAllText(fixture));
                original.ValidateOrThrow();

                var rtfIn = RtfWriter.Write(original);
                var box = new RichEditBox();
                box.Document.SetText(TextSetOptions.FormatRtf, rtfIn);
                box.Document.GetText(TextGetOptions.FormatRtf, out var rtfOut);
                File.WriteAllText(Path.Combine(outDir, $"{name}.editor.rtf"), rtfOut ?? "");

                var back = RtfReader.Read(rtfOut ?? "");
                back.ValidateOrThrow();

                var equal = JsonNode.DeepEquals(original.Root, back.Root);
                entry["lossless"] = equal;
                if (!equal)
                {
                    File.WriteAllText(Path.Combine(outDir, $"{name}.expected.json"), original.ToJson());
                    File.WriteAllText(Path.Combine(outDir, $"{name}.actual.json"), back.ToJson());
                }
            }
            catch (Exception ex)
            {
                entry["error"] = $"{ex.GetType().Name}: {ex.Message}";
            }
            results.Add(entry);
        }

        var report = new JsonObject
        {
            ["fixtures"] = results.Count,
            ["lossless"] = results.OfType<JsonObject>().Count(r => r["lossless"]?.GetValue<bool>() == true),
            ["results"] = results,
        };
        File.WriteAllText(Path.Combine(outDir, "roundtrip-report.json"),
            report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Probe.ExitCode = results.OfType<JsonObject>().All(r => r["lossless"]?.GetValue<bool>() == true) ? 0 : 1;
    }
}
