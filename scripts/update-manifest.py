#!/usr/bin/env python3
"""Helper for reading plugin build.yaml metadata, generating meta.json, and updating the shared manifest.json."""

import argparse
import json
import os
import sys


def parse_build_yaml(path: str) -> dict:
    """Minimal stdlib parser for Jellyfin plugin build.yaml files."""
    data: dict = {}
    current_key: str | None = None
    multiline_mode: str | None = None
    multiline_lines: list[str] = []
    list_items: list[str] = []

    def flush():
        nonlocal current_key, multiline_mode, multiline_lines, list_items
        if current_key is None:
            return
        if multiline_mode == "folded":
            data[current_key] = " ".join(line.strip() for line in multiline_lines if line.strip())
        elif multiline_mode == "list":
            data[current_key] = list(list_items)
        current_key = None
        multiline_mode = None
        multiline_lines = []
        list_items = []

    with open(path, "r", encoding="utf-8") as f:
        for raw_line in f:
            line = raw_line.rstrip("\r\n")
            stripped = line.strip()
            if not stripped or stripped == "---" or stripped.startswith("#"):
                continue

            if multiline_mode == "folded" and (line.startswith(" ") or line.startswith("\t")):
                multiline_lines.append(stripped)
                continue

            if multiline_mode == "list" and stripped.startswith("- "):
                item = stripped[2:].strip().strip('"').strip("'")
                list_items.append(item)
                continue

            flush()

            if ":" not in line:
                continue

            key, raw_val = line.split(":", 1)
            key = key.strip()
            val = raw_val.strip()

            if val == ">":
                current_key = key
                multiline_mode = "folded"
                multiline_lines = []
            elif val == "":
                current_key = key
                multiline_mode = "list"
                list_items = []
            else:
                data[key] = val.strip('"').strip("'")

    flush()
    return data


def normalize_version(raw_version: str) -> str:
    clean = raw_version.strip().lstrip("vV")
    parts = [p for p in clean.split(".") if p != ""]
    while len(parts) < 4:
        parts.append("0")
    return ".".join(parts[:4])


def cmd_write_meta(args: argparse.Namespace) -> None:
    cfg = parse_build_yaml(args.build_yaml)
    version = normalize_version(args.version or cfg.get("version", "1.0.0.0"))
    changelog = args.changelog if args.changelog else cfg.get("changelog", "")
    owner = args.owner if args.owner else cfg.get("owner", "fxndxs")

    meta = {
        "category": cfg.get("category", "General"),
        "changelog": changelog,
        "description": cfg["description"],
        "guid": cfg["guid"],
        "name": cfg["name"],
        "overview": cfg["overview"],
        "owner": owner,
        "targetAbi": cfg["targetAbi"],
        "timestamp": args.timestamp,
        "version": version,
        "status": "Active",
        "autoUpdate": bool(args.auto_update),
        "assemblies": cfg.get("artifacts", [f"Jellyfin.Plugin.{cfg['name']}.dll"]),
    }
    if cfg.get("imagePath"):
        meta["imagePath"] = cfg["imagePath"]

    with open(args.output, "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)
        f.write("\n")


def cmd_update_manifest(args: argparse.Namespace) -> None:
    cfg = parse_build_yaml(args.build_yaml)
    version = normalize_version(args.version or cfg.get("version", "1.0.0.0"))
    changelog = args.changelog if args.changelog else cfg.get("changelog", "")
    owner = args.owner if args.owner else cfg.get("owner", "fxndxs")

    if os.path.exists(args.manifest):
        with open(args.manifest, "r", encoding="utf-8") as f:
            manifest = json.load(f)
    else:
        manifest = []

    plugin_guid = cfg["guid"]
    entry = next((p for p in manifest if p.get("guid") == plugin_guid), None)
    if entry is None:
        entry = {
            "guid": plugin_guid,
            "name": cfg["name"],
            "description": cfg["description"],
            "overview": cfg["overview"],
            "owner": owner,
            "category": cfg.get("category", "General"),
            "versions": [],
        }
        manifest.append(entry)
    else:
        entry["name"] = cfg["name"]
        entry["description"] = cfg["description"]
        entry["overview"] = cfg["overview"]
        entry["owner"] = owner
        entry["category"] = cfg.get("category", "General")

    if cfg.get("imageUrl"):
        entry["imageUrl"] = cfg["imageUrl"]

    new_version = {
        "version": version,
        "changelog": changelog,
        "targetAbi": cfg["targetAbi"],
        "sourceUrl": args.source_url,
        "checksum": args.checksum,
        "timestamp": args.timestamp,
    }

    versions = [v for v in entry.get("versions", []) if v.get("version") != version]
    versions.insert(0, new_version)
    entry["versions"] = versions

    with open(args.manifest, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")


def cmd_read_field(args: argparse.Namespace) -> None:
    cfg = parse_build_yaml(args.build_yaml)
    val = cfg.get(args.field, "")
    if isinstance(val, list):
        print("\n".join(val))
    else:
        print(val)


def main() -> int:
    parser = argparse.ArgumentParser(description="SchildiPlugins manifest and metadata helper")
    sub = parser.add_subparsers(dest="command", required=True)

    p_meta = sub.add_parser("write-meta")
    p_meta.add_argument("--build-yaml", required=True)
    p_meta.add_argument("--output", required=True)
    p_meta.add_argument("--version", default="")
    p_meta.add_argument("--timestamp", required=True)
    p_meta.add_argument("--changelog", default="")
    p_meta.add_argument("--owner", default="")
    p_meta.add_argument("--auto-update", action="store_true")
    p_meta.set_defaults(func=cmd_write_meta)

    p_manifest = sub.add_parser("update-manifest")
    p_manifest.add_argument("--manifest", required=True)
    p_manifest.add_argument("--build-yaml", required=True)
    p_manifest.add_argument("--version", required=True)
    p_manifest.add_argument("--timestamp", required=True)
    p_manifest.add_argument("--changelog", default="")
    p_manifest.add_argument("--checksum", required=True)
    p_manifest.add_argument("--source-url", required=True)
    p_manifest.add_argument("--owner", default="")
    p_manifest.set_defaults(func=cmd_update_manifest)

    p_read = sub.add_parser("read-field")
    p_read.add_argument("--build-yaml", required=True)
    p_read.add_argument("--field", required=True)
    p_read.set_defaults(func=cmd_read_field)

    args = parser.parse_args()
    args.func(args)
    return 0


if __name__ == "__main__":
    sys.exit(main())
