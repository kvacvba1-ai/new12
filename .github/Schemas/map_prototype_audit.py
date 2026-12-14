#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Check entity prototype references in changed map files."""

from __future__ import annotations

import os
import re
import subprocess
import sys
from pathlib import Path


ENTITY_TYPE = re.compile(r"^( *)-\s*type:\s*entity\s*(?:#.*)?$")
ENTITY_ID = re.compile(r"^( *)id:\s*([^\s#]+)")
MAP_PROTO = re.compile(r"^[ \t]*-[ \t]*proto:[ \t]*(.*?)[ \t]*(?:#.*)?$", re.MULTILINE)


def collect_entity_prototypes() -> set[str]:
    result: set[str] = set()

    for path in Path("Resources/Prototypes").rglob("*"):
        if path.suffix not in {".yml", ".yaml"} or not path.is_file():
            continue

        lines = path.read_text(encoding="utf-8-sig").splitlines()
        for index, line in enumerate(lines):
            match = ENTITY_TYPE.match(line)
            if not match:
                continue

            base_indent = len(match.group(1))
            for candidate in lines[index + 1:]:
                if candidate.strip() and not candidate.lstrip().startswith("#"):
                    indent = len(candidate) - len(candidate.lstrip(" "))
                    if indent <= base_indent and re.match(r"^ *-", candidate):
                        break

                    if indent == base_indent + 2:
                        id_match = ENTITY_ID.match(candidate)
                        if id_match and len(id_match.group(1)) == base_indent + 2:
                            result.add(id_match.group(2).strip("\"'"))

    return result


def changed_map_files() -> list[Path]:
    base = os.environ.get("BASE_SHA", "").strip()
    head = os.environ.get("HEAD_SHA", "").strip()

    if not base or not head:
        print("BASE_SHA/HEAD_SHA are not set; auditing all map YAML files.")
        return sorted(Path("Resources/Maps").rglob("*.yml"))

    output = subprocess.check_output(
        ["git", "diff", "--name-only", f"{base}...{head}", "--", "Resources/Maps"],
        text=True,
    )
    changed = [Path(name) for name in output.splitlines() if name.endswith((".yml", ".yaml"))]
    lavaland_roots = (Path("Resources/Maps/Lavaland"), Path("Resources/Maps/_Lavaland"))
    for root in lavaland_roots:
        changed.extend(sorted(root.rglob("*.yml")))
    return list(dict.fromkeys(changed))


def main() -> int:
    maps = [path for path in changed_map_files() if path.is_file()]
    if not maps:
        print("No changed map YAML files to audit.")
        return 0

    available = collect_entity_prototypes()
    failures: list[tuple[str, list[str]]] = []

    for path in maps:
        text = path.read_text(encoding="utf-8-sig")
        referenced = set()
        for match in MAP_PROTO.finditer(text):
            proto = match.group(1).strip().strip("\"'")
            if proto and proto.lower() not in {"null", "~"}:
                referenced.add(proto)

        missing = sorted(referenced - available)
        print(f"{path}: {len(referenced)} unique entity prototypes; {len(missing)} missing.")
        if missing:
            failures.append((str(path), missing))

    if failures:
        for path, missing in failures:
            print(f"\nMissing entity prototypes in {path}:")
            for proto in missing:
                print(f"  - {proto}")
        return 1

    print("All referenced entity prototypes exist in Resources/Prototypes.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
