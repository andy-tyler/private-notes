# Document model and migration

## Canonical document
`schemas/document.v1.json` defines a ProseMirror-style tree, used whichever editor wins POC-03. Editors are adapters behind `IEditorAdapter` (load, save, change events, commands); editor types never reach persistence or sync.

Node attributes: `heading.level` 1–4; `taskItem.checked`; `codeBlock.language`; `image` and `attachment` use `attachmentId`; `noteLink.noteId`; `link.href` limited to `https`, `http`, `mailto`. A node from a newer version is kept as `unknown` with its original JSON in `attrs.raw` and written back unchanged.

## Migration (D-07)
1. The owner imports the OneNote notebooks into Joplin and exports “Markdown + Front Matter”.
2. `Import` reads that folder: folders become notebooks, front matter gives title, dates and tags, resources become attachments, internal links become `noteLink`.
3. A dry run produces a report: counts of notebooks, notes, attachments and tables; broken links; unsupported content.
4. The owner spot-checks against OneNote. Loss inside the Joplin step (for example ink or page layout) is not visible to our report, so compare samples by eye and keep the OneNote originals.

Treat import files as untrusted: no path traversal, no remote fetches, no raw HTML execution, size limits on every file.
Fixtures are synthetic. Never commit or give an agent real notes.
