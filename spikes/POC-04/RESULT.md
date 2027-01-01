# POC-04 — Canonical document schema prototype — RESULT

Status: **Done — all acceptance criteria shown by automated evidence on this machine.**

Round-trips a representative note between the app-owned versioned model
(`schemas/document.v1.json`) and the POC-03-chosen editor (Uno `RichEditBox`,
D-02) through a real `RichEditBox` instance, and exports Markdown with an
explicit loss report.

## What was built

`spikes/POC-04/` (`PrivateNotes.Poc04.slnx`, SDK `10.0.405`, Uno.Sdk `7.0.22`
pinned in `global.json`):

- `src/PrivateNotes.Poc04.Documents` (net10.0, no UI dependencies):
  - `Canonical/CanonicalDocument.cs` — canonical model mirroring
    `schemas/document.v1.json` (all 19 node types, 6 mark types) backed by
    `JsonNode`, so unknown attributes and `unknown` node `attrs.raw`
    payloads round-trip byte-identical. `Validate()` implements the schema
    plus the attribute rules in `docs/design/documents-and-import.md`
    (heading level 1–4, `taskItem.attrs.checked`, `attachmentId`,
    `noteId`, `unknown.attrs.raw`, link schemes https/http/mailto).
  - `Editor/RtfWriter.cs` + `Editor/RtfReader.cs` — codec between canonical
    JSON and the RTF subset exchanged with `RichEditBox`
    (`IEditorAdapter` boundary per `docs/design/documents-and-import.md`).
  - `Markdown/MarkdownExporter.cs` — GFM export returning a
    `MarkdownResult` with a `Losses` list (path + reason) for every
    construct Markdown cannot represent (FR-15).
- `src/PrivateNotes.Poc04.Harness` (Uno `net10.0-desktop`): drives a real
  `RichEditBox` headless via `UnoPlatformHostBuilder` +
  `Platforms/Desktop/Program.cs`. `roundtrip <fixturesDir> <outDir>` mode
  pushes each fixture canonical → RTF → `SetText(FormatRtf)` →
  `GetText(FormatRtf)` → canonical and writes `roundtrip-report.json` plus
  the engine-normalized `*.editor.rtf` per fixture. Probe mode retained for
  RTF behaviour experiments.
- `tests/PrivateNotes.Poc04.Tests` (xunit): schema validation accept/reject
  cases, unknown-node preservation, pure codec round-trip per fixture,
  Markdown export + loss assertions.
- `fixtures/documents/*.json` — 7 synthetic documents covering every node
  type and every mark, including empty containers, an empty table cell, a
  stray `unknown` node, unicode/emoji/escapes, inline + block `noteLink`,
  `image`/`attachment`, and all list kinds.

## Editor findings that shaped the codec (probe evidence in `fixtures/editor-rtf/`)

RichEditBox's cross-platform interchange is RTF. Probing a real instance
established:

- `\b \i \ul \strike`, `\line`, `\par`, `\cell`/`\row` table structure,
  `\uN?` unicode escapes and `https`/`mailto` HYPERLINK fields survive.
- **Custom fields and `\hidden` text are dropped**; font names are
  substituted (monospace → Consolas); heading sizes normalize
  (32/26/24/22…). Structure RTF cannot express natively therefore cannot
  rely on fields other than hyperlinks or on font/size inspection alone.

## Codec design

- **Metadata channel**: each text-bearing block emits one paragraph
  beginning with an invisible anchor — a ZWSP inside a
  `HYPERLINK "https://pn.invalid/m?<base64url JSON>"` field whose payload
  is the node's ancestor chain (`[{t,i,a},…]`; `i` = index in parent
  `content`, `a` = attrs). The reader rebuilds the tree from chains;
  siblings are placed by index. Containers that would emit no paragraph
  (empty list, empty table/row/cell, empty blockquote) get a
  metadata-only paragraph so indices stay dense.
- **Marks**: bold/italic/underline/strike map to native `\b \i \ul
  \strike`. The `code` mark rides a second metadata channel
  (`https://pn.invalid/c?`) inside a HYPERLINK field because the engine
  substitutes its own monospace font; Consolas/Courier font detection is
  kept only as a backup signal. `link` marks map to real HYPERLINK fields.
- **noteLink**: inline and block-level forms carry their children inside
  the metadata field's `fldrslt`, so link text and marks survive.
- **Leaf/placeholder nodes** (`image`, `attachment`, `horizontalRule`,
  `unknown`, stray items): metadata anchor + visible placeholder text;
  canonical attrs (including `unknown.attrs.raw`) restore exactly.
- The `pre` attr used to carry list markers (`• `, `1. `, `- [x] `) is
  stripped on read-back; it is a rendering hint, not document data.
- This is the spike's stand-in for editor bookmarks/anchors; a production
  adapter would use TOM ranges or an out-of-band channel (see
  `IEditorAdapter`).

## Acceptance criteria → evidence

| Criterion | Status | Evidence |
| --- | --- | --- |
| Round-trip a representative note between the versioned model and the chosen editor | **Pass** | `fixtures/editor-rtf-roundtrip/roundtrip-report.json`: **7/7 fixtures lossless** through a real `RichEditBox` (`JsonNode.DeepEquals` on canonical JSON). Per-fixture engine RTF retained as `*.editor.rtf`. |
| Unknown nodes preserved | **Pass** | `CanonicalTests.Unknown_node_attrs_raw_survives_parse_serialize_byte_identical`; `unknown` fixture round-trips losslessly through codec and editor (raw JSON restored from the metadata anchor). |
| Markdown export reports unsupported formatting | **Pass** | `MarkdownExporter.Export` returns `MarkdownResult.Losses` (path + reason); `MarkdownTests` assert underline, image, attachment, noteLink and unknown losses are reported and GFM output (headings, lists, tables, marks, code) is correct. |
| Schema coverage | **Pass** | All 19 node types and 6 marks appear in `fixtures/documents/`; `Fixtures_validate` runs `Validate()` on each; 14 reject cases cover bad version/type/missing content/top-level text/bad heading level/missing checked/attachmentId/noteId/raw/unknown type/bad link scheme/bad mark. |

## Commands run (real output)

```text
$ dotnet restore PrivateNotes.Poc04.slnx --locked-mode   → Restored (3 projects)
$ dotnet build PrivateNotes.Poc04.slnx -warnaserror      → Build succeeded. 0 Warning(s) 0 Error(s)
$ dotnet test PrivateNotes.Poc04.slnx                    → Passed! Failed: 0, Passed: 36, Total: 36
$ dotnet format PrivateNotes.Poc04.slnx --verify-no-changes --no-restore → exit 0
$ python tools/check_docs.py (repo root)                 → OK: 121 backlog items, SQL, schema and API checks passed
$ PrivateNotes.Poc04.Harness.exe roundtrip fixtures/documents fixtures/editor-rtf-roundtrip
  → roundtrip-report.json: fixtures=7, lossless=7, exit 0
```

## Known limitations (recorded, not hidden)

- **Visual fidelity is approximate**: the engine substitutes fonts
  (Segoe UI / Calibri / Consolas), normalizes heading sizes and list
  markers, and may relayout tables. These are presentation details; the
  canonical document — structure, attrs, marks — is what round-trips
  losslessly.
- **`http` links**: probes showed only `https` and `mailto` HYPERLINK
  fields survive the engine; an `http` link mark may degrade to plain
  text on some engine versions (fixtures exercise `https` only).
- **Orphaned content**: a paragraph with no metadata anchor (e.g. text a
  user types outside the adapter's knowledge) imports as a plain
  `paragraph` node appended at top level.
- **Zero-width space** in user text is stripped on import (it is the
  anchor's invisible payload); fixtures avoid it.
- **code+link combined marks** produce nested HYPERLINK fields; covered
  by construction but not by a dedicated fixture.
- Editor round-trip was verified on **Windows desktop** only; the codec
  itself is platform-neutral RTF, but macOS/Linux/WebAssembly engine
  behaviour is unverified (same caveat class as POC-03's per-platform
  checks).

## Files

- `PrivateNotes.Poc04.slnx`, `global.json`
- `src/PrivateNotes.Poc04.Documents/{Canonical,Editor,Markdown}/`
- `src/PrivateNotes.Poc04.Harness/` (probe + roundtrip modes)
- `tests/PrivateNotes.Poc04.Tests/`
- `fixtures/documents/*.json` (7 canonical fixtures)
- `fixtures/editor-rtf/` (probe corpus + `probe-report.txt`)
- `fixtures/editor-rtf-roundtrip/` (round-trip evidence)
