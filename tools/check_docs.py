#!/usr/bin/env python3
"""Checks backlog dependencies, schemas and contracts. Needs pyyaml and jsonschema."""
import json, pathlib, re, sqlite3, sys, yaml
try:
    import jsonschema
except ImportError:
    jsonschema = None
root = pathlib.Path(__file__).resolve().parent.parent
text = (root / "docs/backlog.md").read_text(encoding="utf-8")
order, deps, ms = {}, {}, -1
for block in re.split(r"^(?=## |### )", text, flags=re.M):
    if block.startswith("## "): ms += 1
    m = re.match(r"### (\S+)", block)
    if m:
        order[m[1]] = ms
        deps[m[1]] = re.findall(r"[A-Z]+-\d+", re.search(r"Depends: (.*?) · Status", block)[1])
errors = []
def visit(k, path):
    if k in path: errors.append("cycle " + " > ".join(path + [k])); return
    for d in deps.get(k, []): visit(d, path + [k])
for k, ds in deps.items():
    errors += [f"{k}: unknown {d}" for d in ds if d not in order]
    errors += [f"{k}: depends on later milestone item {d}" for d in ds if order.get(d, 0) > order[k]]
    visit(k, [])
for sql in (root / "db").glob("*.sql"): sqlite3.connect(":memory:").executescript(sql.read_text(encoding="utf-8"))
schema = json.loads((root / "schemas/document.v1.json").read_text())
if jsonschema: jsonschema.Draft202012Validator.check_schema(schema)
else: print("Note: jsonschema not installed; schema only parsed")
api = yaml.safe_load((root / "api/openapi.yaml").read_text())
for ref in re.findall(r"#/components/schemas/(\w+)", json.dumps(api)):
    if ref not in api["components"]["schemas"]: errors.append("openapi: missing schema " + ref)
print("\n".join(errors) or f"OK: {len(deps)} backlog items, SQL, schema and API checks passed")
sys.exit(bool(errors))
