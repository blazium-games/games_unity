import runpy

next_version = runpy.run_path(".github/scripts/next_version.py")["next_version"]

cases = [
    ("2.3.0", ["v2.0.0"], [], "2.3.0"),
    ("2.3.0", ["v2.0.0", "v2.3.0"], [], "2.3.1"),
    ("2.3.0", ["v2.0.0", "v2.3.0", "v2.3.1"], [], "2.3.2"),
    ("2.3.0", ["v2.3.9", "v2.3.10"], [], "2.3.11"),
    ("2.4.0", ["v2.3.10"], [], "2.4.0"),
    ("2.2.0", ["v2.3.0"], [], "2.3.1"),
    ("2.3.0", ["v2.0.0", "v2.3.0"], ["v2.3.0"], "2.3.0"),
    ("2.3.0", ["templates-4", "v3", "v9.9.9-rc1"], [], "2.3.0"),
    ("2.3.0", [], [], "2.3.0"),
]
for declared, tags, head, want in cases:
    got = next_version(declared, tags, head)
    if got != want:
        raise SystemExit(f"{declared} with {tags} at {head}: {got}, want {want}")
for bad in ("2.3", "2.3.0-rc1", "2.3.0\n", "$(id)"):
    try:
        next_version(bad, [], [])
    except SystemExit:
        continue
    raise SystemExit(f"accepted {bad!r}")
print("version ok")
