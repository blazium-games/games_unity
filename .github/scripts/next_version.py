"""Print the version the next release should have.

The version declared in package.json wins when it is newer than every release tag. Otherwise the
newest tag's patch number goes up by one, so a merge that does not touch the declared version still
gets a release. A commit that already has a release tag keeps that version, so a second run of the
same workflow does not release it again. A commit older than a release is refused.
For a new minor or major version, change package.json.
"""

import json
import re
import subprocess
from pathlib import Path


def parse(text):
    match = re.fullmatch(r"(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)", text, re.ASCII)
    return tuple(int(part) for part in match.groups()) if match else None


def released(tags):
    return [v for v in (parse(tag[1:]) for tag in tags if tag.startswith("v")) if v]


def next_version(declared, tags, head_tags):
    want = parse(declared)
    if want is None:
        raise SystemExit(f"declared version is not MAJOR.MINOR.PATCH: {declared!r}")
    here = released(head_tags)
    if here:
        version = max(here)
    else:
        newest = max(released(tags), default=None)
        if newest is None or want > newest:
            version = want
        else:
            version = (newest[0], newest[1], newest[2] + 1)
    return ".".join(str(part) for part in version)


def git_tags(*args):
    return subprocess.run(["git", "tag", *args], check=True, capture_output=True, text=True).stdout.split()


if __name__ == "__main__":
    declared = json.loads(Path("package.json").read_text(encoding="utf-8"))["version"]
    head = git_tags("--points-at", "HEAD")
    later = released(git_tags("--no-merged", "HEAD"))
    if later and not released(head):
        raise SystemExit("a release exists that this commit does not contain; run the workflow for the newest commit")
    print(next_version(declared, git_tags("--list"), head))
