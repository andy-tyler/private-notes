# POC-07 — Prove sync when the sender is offline — RESULT

Status: **Pass**.
Date: 2026-12-27 (owner-executed on real devices; recorded by agent from
owner report).

## What was done (owner)

Using the POC-09 service container (POC-10 image) on a temporary reachable
host over TLS: the desktop/laptop uploaded an encrypted change and was
shut down (or slept); the Android phone on **mobile data** fetched,
verified and decrypted the item. Owner observed the full flow on real
hardware.

## Outcome

- Offline sender → online recipient sync proven end-to-end on real
  devices over TLS against the containerized service.
- Service storage held ciphertext only (POC-09 no-plaintext tests cover
  this at the storage layer).

## Evidence

Owner observation on real devices, 2026-12-27. This file records the
manual result required by `docs/tasks/M0.md`.
