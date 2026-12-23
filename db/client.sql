-- Client vault, schema 1. Lives inside the encrypted database. IDs are UUIDv7 text; times are UTC RFC 3339.
PRAGMA foreign_keys = ON;
CREATE TABLE meta (key TEXT PRIMARY KEY, value BLOB NOT NULL);
CREATE TABLE device_key (device_id TEXT PRIMARY KEY, sign_private BLOB NOT NULL, kx_private BLOB NOT NULL);
CREATE TABLE roster (idx INTEGER PRIMARY KEY, entry BLOB NOT NULL, hash BLOB NOT NULL UNIQUE);
CREATE TABLE epoch_key (epoch INTEGER PRIMARY KEY, key BLOB NOT NULL);
CREATE TABLE notebook (id TEXT PRIMARY KEY, parent_id TEXT REFERENCES notebook(id), order_key TEXT NOT NULL, title TEXT NOT NULL,
  sensitivity INTEGER NOT NULL DEFAULT 0, lamport INTEGER NOT NULL, updated_by TEXT NOT NULL, deleted INTEGER NOT NULL DEFAULT 0);
CREATE TABLE note (id TEXT PRIMARY KEY, created_at TEXT NOT NULL);
CREATE TABLE revision (id TEXT PRIMARY KEY, note_id TEXT NOT NULL REFERENCES note(id), device_id TEXT NOT NULL, created_at TEXT NOT NULL,
  notebook_id TEXT NOT NULL REFERENCES notebook(id), parent_note_id TEXT REFERENCES note(id), order_key TEXT NOT NULL,
  title TEXT NOT NULL, document TEXT, plain_text TEXT, schema_version INTEGER NOT NULL, content_hash BLOB NOT NULL,
  sensitivity INTEGER NOT NULL DEFAULT 0, deleted INTEGER NOT NULL DEFAULT 0, purged INTEGER NOT NULL DEFAULT 0);
CREATE TABLE revision_parent (revision_id TEXT NOT NULL REFERENCES revision(id), parent_id TEXT NOT NULL, PRIMARY KEY (revision_id, parent_id));
CREATE TABLE note_head (note_id TEXT NOT NULL REFERENCES note(id), revision_id TEXT NOT NULL REFERENCES revision(id), PRIMARY KEY (note_id, revision_id));
CREATE TABLE tag (id TEXT PRIMARY KEY, name TEXT NOT NULL, lamport INTEGER NOT NULL, updated_by TEXT NOT NULL, deleted INTEGER NOT NULL DEFAULT 0);
CREATE TABLE revision_tag (revision_id TEXT NOT NULL REFERENCES revision(id), tag_id TEXT NOT NULL REFERENCES tag(id), PRIMARY KEY (revision_id, tag_id));
CREATE TABLE attachment (id TEXT PRIMARY KEY, file_name TEXT NOT NULL, media_type TEXT NOT NULL, size INTEGER NOT NULL,
  sha256 BLOB NOT NULL, wrapped_key BLOB NOT NULL, chunk_count INTEGER NOT NULL, available INTEGER NOT NULL DEFAULT 0);
CREATE TABLE revision_attachment (revision_id TEXT NOT NULL REFERENCES revision(id), attachment_id TEXT NOT NULL REFERENCES attachment(id), PRIMARY KEY (revision_id, attachment_id));
CREATE TABLE favourite (note_id TEXT PRIMARY KEY REFERENCES note(id));
CREATE TABLE outbox (item_id TEXT PRIMARY KEY, sender_seq INTEGER NOT NULL UNIQUE, kind TEXT NOT NULL, payload BLOB NOT NULL, uploaded_at TEXT, completed_at TEXT);
CREATE TABLE applied (item_id TEXT PRIMARY KEY, sender_id TEXT NOT NULL, sender_seq INTEGER NOT NULL, applied_at TEXT NOT NULL, UNIQUE (sender_id, sender_seq));
CREATE TABLE sync_state (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE peer_status (device_id TEXT PRIMARY KEY, last_sync_at TEXT NOT NULL, unsent INTEGER NOT NULL);
CREATE TABLE purge (id TEXT PRIMARY KEY, target_id TEXT NOT NULL, issued_by TEXT NOT NULL, confirmed_by TEXT NOT NULL DEFAULT '[]');
CREATE VIRTUAL TABLE note_fts USING fts5(note_id UNINDEXED, title, body, tags);
