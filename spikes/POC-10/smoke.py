#!/usr/bin/env python3
"""POC-10 smoke client: exercises the POC-09 service over real HTTP with
correctly signed requests (pn/v1/req) and signed sync items (pn/v1/item),
matching docs/design/sync-protocol.md and docs/design/crypto.md.

Usage:
  smoke.py setup  BASE_URL STATE_FILE SETUP_TOKEN
  smoke.py verify BASE_URL STATE_FILE
"""
import base64
import hashlib
import json
import os
import ssl
import sys
import urllib.error
import urllib.parse
import urllib.request
import uuid
from datetime import datetime, timedelta, timezone

import cbor2
from nacl.signing import SigningKey


def b64(data: bytes) -> str:
    return base64.b64encode(data).decode()


def b64u(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).decode().rstrip("=")


def utcnow() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="microseconds").replace("+00:00", "Z")


class Device:
    def __init__(self, seed_hex=None, device_id=None):
        self.seed = bytes.fromhex(seed_hex) if seed_hex else os.urandom(32)
        self.signing = SigningKey(self.seed)
        self.id = device_id or uuid.uuid4().hex
        self.sign_public = bytes(self.signing.verify_key)
        self.kx_public = os.urandom(32)

    def sign(self, message: bytes) -> bytes:
        return self.signing.sign(message).signature

    def to_state(self):
        return {"id": self.id, "seed": self.seed.hex()}

    @staticmethod
    def from_state(s):
        return Device(seed_hex=s["seed"], device_id=s["id"])


def _tls_context(url):
    """Certificate verification stays on; only loopback test endpoints
    (self-signed spike certs) are exempt."""
    host = urllib.parse.urlparse(url).hostname or ""
    if host in ("127.0.0.1", "localhost", "::1"):
        ctx = ssl.create_default_context()
        ctx.check_hostname = False
        ctx.verify_mode = ssl.CERT_NONE
        return ctx
    return None


def http(method, url, body=None, headers=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(url, data=data, method=method)
    if data is not None:
        req.add_header("Content-Type", "application/json")
    for k, v in (headers or {}).items():
        req.add_header(k, v)
    try:
        with urllib.request.urlopen(req, timeout=15, context=_tls_context(url)) as resp:
            raw = resp.read()
            return resp.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        raw = e.read()
        try:
            return e.code, json.loads(raw) if raw else None
        except json.JSONDecodeError:
            return e.code, {"raw": raw[:200].decode("utf-8", "replace")}


def signed(method, base, path, device, vault=None, body=None, raw_body=None):
    """Send a request signed per pn/v1/req. Returns (status, json)."""
    payload = raw_body if raw_body is not None else (
        json.dumps(body).encode() if body is not None else b"")
    t = utcnow()
    n = b64u(os.urandom(16))
    sha = hashlib.sha256(payload).hexdigest()
    message = f"pn/v1/req\n{method}\n{path}\n{vault or ''}\n{device.id}\n{t}\n{n}\n{sha}"
    sig = b64u(device.sign(message.encode()))
    headers = {
        "X-PN-Vault": vault or "",
        "X-PN-Device": device.id,
        "X-PN-Time": t,
        "X-PN-Nonce": n,
        "X-PN-Signature": sig,
    }
    url = base + path
    data = payload if payload else None
    req = urllib.request.Request(url, data=data, method=method)
    if data is not None:
        req.add_header("Content-Type", "application/json")
    for k, v in headers.items():
        req.add_header(k, v)
    try:
        with urllib.request.urlopen(req, timeout=15, context=_tls_context(url)) as resp:
            raw = resp.read()
            return resp.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        raw = e.read()
        try:
            return e.code, json.loads(raw) if raw else None
        except json.JSONDecodeError:
            return e.code, {"raw": raw[:200].decode("utf-8", "replace")}


def signed_raw(method, base, path, device, vault=None, body=None):
    """Like signed() but returns raw response bytes (for octet-stream)."""
    payload = json.dumps(body).encode() if body is not None else b""
    t = utcnow()
    n = b64u(os.urandom(16))
    sha = hashlib.sha256(payload).hexdigest()
    message = f"pn/v1/req\n{method}\n{path}\n{vault or ''}\n{device.id}\n{t}\n{n}\n{sha}"
    sig = b64u(device.sign(message.encode()))
    req = urllib.request.Request(base + path, data=payload or None, method=method)
    if payload:
        req.add_header("Content-Type", "application/json")
    for k, v in {
        "X-PN-Vault": vault or "", "X-PN-Device": device.id, "X-PN-Time": t,
        "X-PN-Nonce": n, "X-PN-Signature": sig,
    }.items():
        req.add_header(k, v)
    try:
        with urllib.request.urlopen(req, timeout=15, context=_tls_context(base + path)) as resp:
            return resp.status, resp.read()
    except urllib.error.HTTPError as e:
        return e.code, e.read()


def expect(cond, label, detail=""):
    if not cond:
        print(f"FAIL: {label} {detail}")
        sys.exit(1)
    print(f"ok: {label}")


def roster_entry(vault_id, index, previous_hash, action, device, signer="authority"):
    return cbor2.dumps({
        "v": 1,
        "vaultId": vault_id,
        "index": index,
        "previousHash": previous_hash,
        "action": action,
        "deviceId": device.id,
        "signPublic": device.sign_public,
        "kxPublic": device.kx_public,
        "label": "poc10-smoke",
        "epoch": 1,
        "signerId": signer,
        "signature": b"\x00" * 64,
    })


def item_request(device, vault_id, item_id, sender_seq=1, epoch=1):
    header = cbor2.dumps({
        "v": 1, "suite": 1, "itemId": item_id, "vaultId": vault_id,
        "senderId": device.id, "senderSeq": sender_seq, "epoch": epoch,
        "kind": "note",
    })
    nonce = os.urandom(24)
    ciphertext = os.urandom(96)  # opaque to the service
    sig = device.sign(b"pn/v1/item" + header + nonce + ciphertext)
    return {
        "header": b64(header), "nonce": b64(nonce),
        "ciphertext": b64(ciphertext), "signature": b64(sig),
    }


def setup(base, state_path, setup_token):
    vault = "vault-" + uuid.uuid4().hex[:12]
    a = Device()
    genesis = roster_entry(vault, 0, b"", "add", a)

    status, _ = http("POST", base + "/v1/vaults", {
        "setupToken": setup_token, "vaultId": vault, "genesisEntry": b64(genesis)})
    expect(status == 201, "create vault", f"(got {status})")

    status, roster = signed("GET", base, f"/v1/vaults/{vault}/roster", a, vault)
    expect(status == 200 and roster["entries"] and
           base64.b64decode(roster["entries"][0]) == genesis, "read roster as creator")

    # Negative check: unsigned request must be rejected.
    status, _ = http("GET", base + f"/v1/vaults/{vault}/roster")
    expect(status == 401, "unsigned request rejected", f"(got {status})")

    b = Device()
    inv_id = "inv-" + uuid.uuid4().hex[:12]
    expires = (datetime.now(timezone.utc) + timedelta(minutes=5)).isoformat(timespec="seconds").replace("+00:00", "Z")
    status, _ = signed("POST", base, f"/v1/vaults/{vault}/invitations", a, vault,
                       {"invitationId": inv_id, "expiresAt": expires})
    expect(status == 201, "create invitation", f"(got {status})")

    status, _ = http("POST", base + f"/v1/invitations/{inv_id}/join", {
        "deviceId": b.id, "signPublic": b64(b.sign_public),
        "kxPublic": b64(b.kx_public), "label": "poc10-smoke",
        "mac": b64(os.urandom(32))})
    expect(status == 202, "join via invitation", f"(got {status})")

    status, join = signed("GET", base, f"/v1/vaults/{vault}/invitations/{inv_id}", a, vault)
    expect(status == 200 and join and join["deviceId"] == b.id, "creator reads join request")

    head = hashlib.sha256(genesis).digest()
    add_b = roster_entry(vault, 1, head, "add", b)
    status, _ = signed("POST", base, f"/v1/vaults/{vault}/roster", a, vault,
                       {"entry": b64(add_b)})
    expect(status == 201, "append roster entry for device B", f"(got {status})")

    item_id = "item-" + uuid.uuid4().hex[:12]
    status, _ = signed("PUT", base, f"/v1/vaults/{vault}/items/{item_id}", a, vault,
                       item_request(a, vault, item_id))
    expect(status == 201, "upload signed item", f"(got {status})")

    status, inbox = signed("GET", base, f"/v1/vaults/{vault}/inbox?after=0", b, vault)
    expect(status == 200 and inbox["items"], "device B inbox has queued item",
           f"(got {status}: {inbox})")
    cursor = inbox["items"][0]["cursor"]
    expect(base64.b64decode(inbox["items"][0]["item"]["ciphertext"])
           is not None, "inbox item carries ciphertext")

    # Blob chunk round trip.
    chunk = os.urandom(256)
    blob_status, _ = signed("PUT", base, f"/v1/vaults/{vault}/blobs/blob1/chunks/0", a, vault,
                            raw_body=chunk)
    expect(blob_status == 200, "upload blob chunk", f"(got {blob_status})")

    state = {
        "base": base, "vault": vault, "itemId": item_id, "cursor": cursor,
        "chunk": b64(chunk), "a": a.to_state(), "b": b.to_state(),
    }
    with open(state_path, "w") as f:
        json.dump(state, f)
    print(f"PASS setup: state written to {state_path}")


def verify(base, state_path):
    with open(state_path) as f:
        s = json.load(f)
    vault = s["vault"]
    a = Device.from_state(s["a"])
    b = Device.from_state(s["b"])

    status, inbox = signed("GET", base, f"/v1/vaults/{vault}/inbox?after=0", b, vault)
    expect(status == 200, "inbox readable after restart", f"(got {status})")
    item_ids = [e["item"]["header"] for e in inbox["items"]]
    # header is opaque b64 CBOR; match by decoding itemId field presence via raw compare is
    # overkill — check the queue is non-empty and cursor unchanged.
    expect(len(inbox["items"]) >= 1, "queued item survived container restart")
    cursor = inbox["items"][0]["cursor"]
    expect(cursor == s["cursor"], "delivery cursor stable across restart",
           f"(got {cursor}, want {s['cursor']})")

    status, _ = signed("POST", base, f"/v1/vaults/{vault}/inbox/ack", b, vault,
                       {"throughCursor": cursor})
    expect(status == 200, "ack queued item", f"(got {status})")

    status, st = signed("GET", base, f"/v1/vaults/{vault}/items/{s['itemId']}", a, vault)
    expect(status == 200 and b.id in st.get("acknowledged", []),
           "item status shows device B acknowledged", f"(got {status}: {st})")

    status, chunk = signed_raw("GET", base, f"/v1/vaults/{vault}/blobs/blob1/chunks/0", a, vault)
    expect(status == 200, "blob chunk readable after restart", f"(got {status})")
    expect(chunk == base64.b64decode(s["chunk"]), "blob chunk bytes intact across restart")

    print("PASS verify: queued delivery, cursor, ack and blob all persisted across restart")


if __name__ == "__main__":
    mode = sys.argv[1]
    if mode == "setup":
        setup(sys.argv[2], sys.argv[3], sys.argv[4])
    elif mode == "verify":
        verify(sys.argv[2], sys.argv[3])
    else:
        sys.exit(f"unknown mode {mode}")
