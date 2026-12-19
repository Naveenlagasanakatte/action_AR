"""Static allocation-hazard scanner for C# methods annotated with [HotPath]."""
from __future__ import annotations

import argparse
import pathlib
import re
import sys
from dataclasses import dataclass
from typing import List

VALUE_TYPES = {
    "Vector2", "Vector3", "Vector4", "Vector2Int", "Vector3Int",
    "Rect", "RectInt", "Pose", "Ray", "Color", "Color32",
    "Quaternion", "Matrix4x4", "HitResult", "ShotFiredEvent",
    "QualitySettingsSnapshot", "ProfilerMarker", "CompassBlip",
    "RaycastHit", "ARPlaneInfo", "XRCpuImage",
    "BatterySaverChangedEvent", "ThermalWarningEvent", "HeatCriticalEvent", "QualityLevelChangedEvent",
}

HAZARD_PATTERNS = [
    ("LINQ", re.compile(r"\.(Where|Select|ToList|ToArray|OrderBy|Any|FirstOrDefault)\s*\(")),
    ("FOREACH", re.compile(r"\bforeach\s*\(")),
    ("STRING_INTERP", re.compile(r'\$"')),
    ("STRING_CONCAT", re.compile(r'"[^"]*"\s*\+|\+\s*"[^"]*"')),
    ("LAMBDA", re.compile(r"=>")),
    ("INSTANTIATE_DESTROY", re.compile(r"\b(Instantiate|Destroy|DestroyImmediate)\s*\(")),
    ("GET_COMPONENT", re.compile(r"\bGetComponent(s)?\s*[<(]")),
    ("CAMERA_MAIN", re.compile(r"\bCamera\.main\b")),
    ("TAG_EQ", re.compile(r"\.tag\s*==|==\s*\"[^\"]+\"")),
]

NEW_PATTERN = re.compile(r"\bnew\s+([A-Z][A-Za-z0-9_<>]*)")


@dataclass
class Finding:
    file: str
    line: int
    kind: str
    snippet: str


def extract_hotpath_blocks(source: str) -> List[tuple[int, str]]:
    lines = source.splitlines()
    blocks: List[tuple[int, str]] = []
    i = 0
    while i < len(lines):
        if "[HotPath]" in lines[i]:
            start_idx = i + 1
            while start_idx < len(lines) and "{" not in lines[start_idx]:
                start_idx += 1
            if start_idx >= len(lines):
                break
            depth = 0
            buf: List[str] = []
            j = start_idx
            while j < len(lines):
                line = lines[j]
                depth += line.count("{") - line.count("}")
                buf.append(line)
                if depth <= 0 and "}" in line:
                    break
                j += 1
            blocks.append((start_idx + 1, "\n".join(buf)))
            i = j + 1
        else:
            i += 1
    return blocks


def scan_source(source: str, filename: str = "<mem>") -> List[Finding]:
    findings: List[Finding] = []
    for base_line, block in extract_hotpath_blocks(source):
        for offset, line in enumerate(block.splitlines()):
            stripped = line.strip()
            if stripped.startswith("//"):
                continue
            lineno = base_line + offset
            for kind, pat in HAZARD_PATTERNS:
                if pat.search(stripped):
                    findings.append(Finding(filename, lineno, kind, stripped))
            for m in NEW_PATTERN.finditer(stripped):
                type_name = m.group(1).split("<")[0]
                if type_name not in VALUE_TYPES:
                    findings.append(Finding(filename, lineno, "NEW_REF", stripped))
    return findings


def scan_directory(root: pathlib.Path) -> List[Finding]:
    all_findings: List[Finding] = []
    for cs in sorted(root.rglob("*.cs")):
        all_findings.extend(scan_source(cs.read_text(encoding="utf-8"), str(cs)))
    return all_findings


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("path", type=pathlib.Path)
    args = parser.parse_args()
    findings = scan_directory(args.path)
    for f in findings:
        print(f"{f.file}:{f.line}: [{f.kind}] {f.snippet}")
    print(f"alloc_scan: {len(findings)} finding(s)")
    return 1 if findings else 0


if __name__ == "__main__":
    raise SystemExit(main())
