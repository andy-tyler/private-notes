using System;
using System.IO;
using System.Text;
using Microsoft.UI.Xaml.Controls;

namespace PrivateNotes.Poc04.Harness;

/// <summary>
/// Development probe: feeds hand-written RTF through a real RichEditBox and
/// dumps what the engine emits, so the codec can be written against observed
/// behaviour rather than guesses.
/// </summary>
internal static class Probe
{
    public static int ExitCode;

    private static string _outDir = ".";

    public static void Run(string arguments)
    {
        var parts = (arguments ?? "").Trim('"').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 && parts[0] == "roundtrip")
        {
            RoundTrip.Run(parts[1], parts[2]);
            return;
        }
        _outDir = parts.Length > 0 ? parts[0] : ".";
        Directory.CreateDirectory(_outDir);

        var samples = new (string Name, string Rtf)[]
        {
            ("zwsp", @"{\rtf1\ansi a\u8203?b\u200B?c}"),
            ("zwspfield", @"{\rtf1\ansi\pard\plain\ltrpar {\field{\*\fldinst HYPERLINK ""https://pn.invalid/m?e30""}{\fldrslt \u8203?}}visible text\par}"),
            ("zwspfield2", @"{\rtf1\ansi\pard\plain\ltrpar {\field{\*\fldinst HYPERLINK ""https://pn.invalid/m?eyJ0IjoiaGVhZGluZyIsImwiOjJ9""}{\fldrslt \u8203?}}\b\i Heading\par next}"),
            ("indent", @"{\rtf1\ansi\pard\plain\ltrpar\li720 quoted\par\pard\plain\ltrpar\li1440 nested\par}"),
            ("intbl", @"{\rtf1\ansi\trowd\trgaph108\trleft-108\clbrdrt\cellx2000\clbrdrt\cellx4000\cell cell one\cell cell two\cell\row}"),
            ("fsizes", @"{\rtf1\ansi{\fs16 small}{\fs20 normal}{\fs28 big}{\fs32 huge}}"),
            ("cellmarks", @"{\rtf1\ansi\trowd\clbrdrt\cellx2000\cell {\b boldcell}\cell plain\cell\row}"),
        };

        var report = new StringBuilder();
        foreach (var (name, rtf) in samples)
        {
            try
            {
                var box = new RichEditBox();
                box.Document.SetText(Microsoft.UI.Text.TextSetOptions.FormatRtf, rtf);
                box.Document.GetText(Microsoft.UI.Text.TextGetOptions.FormatRtf, out var back);
                File.WriteAllText(Path.Combine(_outDir, $"probe-{name}.rtf"), back ?? "<null>");
                report.AppendLine($"== {name} ==\n{back}\n");
            }
            catch (Exception ex)
            {
                report.AppendLine($"== {name} == EXCEPTION {ex.GetType().Name}: {ex.Message}\n");
            }
        }
        File.WriteAllText(Path.Combine(_outDir, "probe-report.txt"), report.ToString());
        ExitCode = 0;
    }

    public static void WriteResult(object value)
    {
        File.WriteAllText(Path.Combine(_outDir, "probe-result.json"),
            System.Text.Json.JsonSerializer.Serialize(value));
        ExitCode = 1;
    }
}
