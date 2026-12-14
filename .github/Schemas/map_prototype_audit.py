#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Check entity and tile prototype references in changed map files."""

from __future__ import annotations

import difflib
import os
import re
import subprocess
import sys
from pathlib import Path


MAP_PROTO = re.compile(r"^[ \t]*-[ \t]*proto:[ \t]*(.*?)[ \t]*(?:#.*)?$", re.MULTILINE)
TILE_REF = re.compile(r"^[ \t]+[0-9]+:[ \t]*([^ \t#]+)")


def collect_prototypes(prototype_type: str) -> set[str]:
    result: set[str] = set()
    type_pattern = re.compile(
        rf"^( *)-[ \t]*type:[ \t]*{re.escape(prototype_type)}[ \t]*(?:#.*)?$"
    )
    id_pattern = re.compile(r"^( *)id:[ \t]*([^ \t#]+)")

    for path in Path("Resources/Prototypes").rglob("*"):
        if path.suffix not in {".yml", ".yaml"} or not path.is_file():
            continue

        lines = path.read_text(encoding="utf-8-sig").splitlines()
        for index, line in enumerate(lines):
            match = type_pattern.match(line)
            if not match:
                continue

            base_indent = len(match.group(1))
            for candidate in lines[index + 1:]:
                if candidate.strip() and not candidate.lstrip().startswith("#"):
                    indent = len(candidate) - len(candidate.lstrip(" "))
                    if indent <= base_indent and re.match(r"^ *-", candidate):
                        break

                    if indent == base_indent + 2:
                        id_match = id_pattern.match(candidate)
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
        ["git", "diff", "--name-only", base, head, "--", "Resources/Maps"],
        text=True,
    )
    changed = [Path(name) for name in output.splitlines() if name.endswith((".yml", ".yaml"))]
    lavaland_roots = (Path("Resources/Maps/Lavaland"), Path("Resources/Maps/_Lavaland"))
    for root in lavaland_roots:
        changed.extend(sorted(root.rglob("*.yml")))
    return list(dict.fromkeys(changed))


def tile_references(text: str) -> set[str]:
    result: set[str] = set()
    in_tilemap = False

    for line in text.splitlines():
        if line == "tilemap:":
            in_tilemap = True
            continue

        if in_tilemap:
            if line and not line.startswith((" ", "\t")):
                break
            match = TILE_REF.match(line)
            if match:
                result.add(match.group(1).strip("\"'"))

    return result


def validate_alias_parents(available_entities: set[str], available_tiles: set[str]) -> list[str]:
    failures: list[str] = []
    alias_files = (
        (Path("Resources/Prototypes/_Goobstation/Entities/MapCompatibility/legacy_maps.yml"), available_entities),
        (Path("Resources/Prototypes/_Goobstation/Tiles/map_compatibility.yml"), available_tiles),
    )

    for path, available in alias_files:
        if not path.exists():
            continue
        for line in path.read_text(encoding="utf-8-sig").splitlines():
            match = re.match(r"^  parent:\\s*([^\\s#]+)", line)
            if match and match.group(1).strip("\\\"'") not in available:
                failures.append(f"{path}: missing parent prototype {match.group(1)}")

    return failures


def main() -> int:
    maps = [path for path in changed_map_files() if path.is_file()]
    if not maps:
        print("No changed map YAML files to audit.")
        return 0

    available_entities = collect_prototypes("entity")
    available_tiles = collect_prototypes("tile")
    parent_failures = validate_alias_parents(available_entities, available_tiles)
    failures: list[tuple[str, str, list[str]]] = []

    for path in maps:
        text = path.read_text(encoding="utf-8-sig")
        entity_refs = {
            match.group(1).strip().strip("\"'")
            for match in MAP_PROTO.finditer(text)
            if match.group(1).strip().strip("\"'") and match.group(1).strip().strip("\"'").lower() not in {"null", "~"}
        }
        tile_refs = tile_references(text)

        missing_entities = sorted(entity_refs - available_entities)
        missing_tiles = sorted(tile_refs - available_tiles)

        print(
            f"{path}: {len(entity_refs)} entity prototypes "
            f"({len(missing_entities)} missing); {len(tile_refs)} tile prototypes "
            f"({len(missing_tiles)} missing)."
        )

        if missing_entities:
            failures.append((str(path), "entity", missing_entities))
        if missing_tiles:
            failures.append((str(path), "tile", missing_tiles))

    if parent_failures:
        print("\\nInvalid compatibility alias parents:")
        for failure in parent_failures:
            print(f"  - {failure}")

    if failures or parent_failures:
        for path, kind, missing in failures:
            print(f"\nMissing {kind} prototypes in {path}:")
            available = available_entities if kind == "entity" else available_tiles
            for proto in missing:
                candidates = difflib.get_close_matches(proto, sorted(available), n=3, cutoff=0.45)
                suggestion = f" -> {', '.join(candidates)}" if candidates else ""
                print(f"  - {proto}{suggestion}")
        return 1

    print("All referenced entity and tile prototypes exist in Resources/Prototypes.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
