#!/usr/bin/env python3
"""
Minimal season data sync & validation script for Diablo4Companion (zh-CN).

Responsibilities:
1. (--sync-upstream) Pulls the latest Diablo IV game data JSONs (Affixes, Aspects,
   Uniques, Sigils, Runes in zhCN & enUS) from upstream josdemmers/Diablo4Companion.
2. Validates BossLootTables.json & CuratedBuilds.json against the latest Uniques/Aspects
   catalogs so broken/removed season IDs never ship to clients.
3. Auto-adds any newly introduced Mythic Uniques (MagicType == 4) to the Duriel/Andariel
   boss pools in BossLootTables.json and optionally bumps the JSON "version" tag.
4. Writes a concise Markdown summary for automated GitHub Pull Requests.

Pure Python standard library (zero pip dependencies).
"""

from __future__ import annotations

import argparse
import json
import pathlib
import sys
import urllib.error
import urllib.request
from datetime import datetime, timezone

UPSTREAM_RAW_BASE = "https://raw.githubusercontent.com/josdemmers/Diablo4Companion/main/D4Companion/Data"
UPSTREAM_FILES = [
    "Affixes.zhCN.json",
    "Affixes.enUS.json",
    "Aspects.zhCN.json",
    "Aspects.enUS.json",
    "Uniques.zhCN.json",
    "Uniques.enUS.json",
    "Sigils.zhCN.json",
    "Sigils.enUS.json",
    "Runes.zhCN.json",
    "Runes.enUS.json",
]


def load_json(path: pathlib.Path):
    with path.open("r", encoding="utf-8") as f:
        return json.load(f)


def write_json(path: pathlib.Path, obj) -> None:
    text = json.dumps(obj, ensure_ascii=False, indent=2) + "\n"
    path.write_text(text, encoding="utf-8", newline="\n")


def sync_upstream_files(data_dir: pathlib.Path, timeout: int = 25) -> list[str]:
    updated: list[str] = []
    for filename in UPSTREAM_FILES:
        url = f"{UPSTREAM_RAW_BASE}/{filename}"
        req = urllib.request.Request(url, headers={"User-Agent": "Diablo4Companion-SeasonSync/1.0"})
        try:
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                raw_bytes = resp.read()
            # Validate JSON before touching local file
            json.loads(raw_bytes.decode("utf-8"))
        except (urllib.error.URLError, TimeoutError, UnicodeDecodeError, json.JSONDecodeError) as exc:
            print(f"[WARN] Skipping upstream {filename}: {exc}", file=sys.stderr)
            continue

        dest = data_dir / filename
        old_bytes = dest.read_bytes() if dest.exists() else b""
        if old_bytes.replace(b"\r\n", b"\n") != raw_bytes.replace(b"\r\n", b"\n"):
            dest.write_bytes(raw_bytes)
            updated.append(filename)
            print(f"[UPDATED] {filename}")
    return updated


def validate_and_update_boss_tables(
    data_dir: pathlib.Path,
    uniques_by_id: dict[str, dict],
    season_version: str | None,
) -> tuple[bool, list[str], list[str]]:
    path = data_dir / "BossLootTables.json"
    doc = load_json(path)
    changed = False
    added_mythics: list[str] = []
    warnings: list[str] = []

    bosses = doc.get("bosses", [])
    existing_ids: set[str] = set()

    for boss in bosses:
        items = boss.get("items", [])
        clean_items: list[str] = []
        for item_id in items:
            if item_id not in uniques_by_id:
                warnings.append(f"Boss `{boss.get('chinese') or boss.get('english')}` references unknown Unique `{item_id}`")
            clean_items.append(item_id)
            existing_ids.add(item_id)
        boss["items"] = clean_items

    # Ensure every Mythic Unique (MagicType == 4) appears in Duriel & Andariel pools
    mythic_ids = sorted(
        uid for uid, item in uniques_by_id.items() if item.get("MagicType") == 4
    )
    missing_mythics = [uid for uid in mythic_ids if uid not in existing_ids]
    if missing_mythics:
        for boss in bosses:
            if (boss.get("english") or "").lower() in ("duriel", "andariel"):
                for mid in missing_mythics:
                    if mid not in boss["items"]:
                        boss["items"].append(mid)
        added_mythics.extend(missing_mythics)
        changed = True

    if season_version and doc.get("version") != season_version:
        doc["version"] = season_version
        changed = True

    if changed:
        write_json(path, doc)

    return changed, added_mythics, warnings


def validate_and_update_curated_builds(
    data_dir: pathlib.Path,
    uniques_by_id: dict[str, dict],
    aspects_by_id: dict[str, dict],
    season_version: str | None,
) -> tuple[bool, list[str]]:
    path = data_dir / "CuratedBuilds.json"
    doc = load_json(path)
    changed = False
    warnings: list[str] = []

    for build in doc.get("builds", []):
        bid = build.get("id", "<unknown>")
        for uid in build.get("coreUniques", []):
            if uid not in uniques_by_id:
                warnings.append(f"Curated build `{bid}` references unknown Unique `{uid}`")
        for aspect in build.get("coreAspects", []):
            aid = aspect.get("id", "")
            if aid not in aspects_by_id:
                warnings.append(f"Curated build `{bid}` references unknown Aspect `{aid}`")

    if season_version and doc.get("version") != season_version:
        doc["version"] = season_version
        changed = True

    if changed:
        write_json(path, doc)

    return changed, warnings


def main() -> int:
    parser = argparse.ArgumentParser(description="Sync & validate Diablo4Companion zh-CN season data.")
    parser.add_argument("--data-dir", default="D4Companion/Data", help="Path to D4Companion/Data directory")
    parser.add_argument("--sync-upstream", action="store_true", help="Fetch latest game data JSONs from upstream")
    parser.add_argument("--season-version", default="", help="Optional version tag to stamp (e.g. s17-v1)")
    parser.add_argument("--summary-file", default="", help="Optional path to write Markdown PR summary")
    parser.add_argument("--strict", action="store_true", help="Exit non-zero if any unknown ID warnings exist")
    args = parser.parse_args()

    data_dir = pathlib.Path(args.data_dir)
    if not data_dir.is_dir():
        print(f"[ERROR] Data directory not found: {data_dir}", file=sys.stderr)
        return 2

    upstream_updated: list[str] = []
    if args.sync_upstream:
        upstream_updated = sync_upstream_files(data_dir)

    uniques_list = load_json(data_dir / "Uniques.zhCN.json")
    aspects_list = load_json(data_dir / "Aspects.zhCN.json")
    uniques_by_id = {u["IdName"]: u for u in uniques_list if u.get("IdName")}
    aspects_by_id = {a["IdName"]: a for a in aspects_list if a.get("IdName")}

    season_ver = args.season_version.strip() or None
    boss_changed, added_mythics, boss_warnings = validate_and_update_boss_tables(
        data_dir, uniques_by_id, season_ver
    )
    curated_changed, curated_warnings = validate_and_update_curated_builds(
        data_dir, uniques_by_id, aspects_by_id, season_ver
    )

    all_warnings = boss_warnings + curated_warnings
    now_str = datetime.now(timezone.utc).strftime("%Y-%m-%d %H:%M UTC")
    summary_lines = [
        f"## 赛季数据自动同步报告 ({now_str})",
        "",
        f"- 简中暗金库总数：`{len(uniques_by_id)}` | 威能库总数：`{len(aspects_by_id)}`",
        f"- 上游游戏数据更新：{', '.join(upstream_updated) if upstream_updated else '无变化'}",
        f"- `BossLootTables.json` 更新：{'是' if boss_changed else '否'}"
        + (f"（自动补齐神话暗金：{', '.join(added_mythics)}）" if added_mythics else ""),
        f"- `CuratedBuilds.json` 更新：{'是' if curated_changed else '否'}",
        f"- 校验告警数：`{len(all_warnings)}`",
    ]
    if all_warnings:
        summary_lines.append("")
        summary_lines.append("### 需人工确认的过期 ID")
        summary_lines.extend(f"- {w}" for w in all_warnings)

    summary_text = "\n".join(summary_lines) + "\n"
    print(summary_text)

    if args.summary_file:
        pathlib.Path(args.summary_file).write_text(summary_text, encoding="utf-8")

    if args.strict and all_warnings:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
