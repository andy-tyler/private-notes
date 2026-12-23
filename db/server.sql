-- Sync service, schema 1. Holds routing metadata and ciphertext only.
PRAGMA foreign_keys = ON;
CREATE TABLE vault (id TEXT PRIMARY KEY, created_at TEXT NOT NULL);
CREATE TABLE roster (vault_id TEXT NOT NULL REFERENCES vault(id), idx INTEGER NOT NULL, entry BLOB NOT NULL, hash BLOB NOT NULL, PRIMARY KEY (vault_id, idx));
CREATE TABLE device (vault_id TEXT NOT NULL REFERENCES vault(id), id TEXT NOT NULL, sign_public BLOB NOT NULL, revoked INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (vault_id, id));
CREATE TABLE item (id TEXT PRIMARY KEY, vault_id TEXT NOT NULL REFERENCES vault(id), sender_id TEXT NOT NULL, header BLOB NOT NULL, nonce BLOB NOT NULL, ciphertext BLOB, signature BLOB NOT NULL, expires_at TEXT NOT NULL);
CREATE TABLE delivery (cursor INTEGER PRIMARY KEY AUTOINCREMENT, device_id TEXT NOT NULL, item_id TEXT NOT NULL REFERENCES item(id), acked_at TEXT, UNIQUE (device_id, item_id));
CREATE TABLE invitation (id TEXT PRIMARY KEY, vault_id TEXT NOT NULL REFERENCES vault(id), expires_at TEXT NOT NULL, join_request BLOB);
CREATE TABLE nonce (device_id TEXT NOT NULL, value TEXT NOT NULL, seen_at TEXT NOT NULL, PRIMARY KEY (device_id, value));
