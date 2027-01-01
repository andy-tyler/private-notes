using PrivateNotes.Poc04.Documents.Canonical;

namespace PrivateNotes.Poc04.Documents.Editor;

/// <summary>
/// Editor adapter contract from docs/design/documents-and-import.md:
/// editors are adapters behind IEditorAdapter; editor types never reach
/// persistence or sync. Spike scope covers load/save; change events and
/// commands are deferred to the production adapter.
/// </summary>
public interface IEditorAdapter
{
    Task LoadAsync(CanonicalDocument document);
    Task<CanonicalDocument> SaveAsync();
}
