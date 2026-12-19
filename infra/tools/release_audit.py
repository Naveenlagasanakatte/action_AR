"""Phase 12 repository release-readiness audit script."""
import glob
import json
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]


def check_tracked_secrets() -> None:
    out = subprocess.check_output(["git", "ls-files"], cwd=ROOT, text=True)
    forbidden = (".env", ".keystore", ".jks", ".pem", ".key", ".p12")
    for line in out.splitlines():
        if line == ".env.example" or line.endswith(".example"):
            continue
        if line.endswith(forbidden):
            raise AssertionError(f"Sensitive file tracked in git: {line}")
    print("[OK] No sensitive files tracked in git")


def check_asmdef_dag() -> None:
    asmdefs = {}
    for p in glob.glob(str(ROOT / "unity-client" / "Assets" / "**" / "*.asmdef"), recursive=True):
        data = json.loads(pathlib.Path(p).read_text(encoding="utf-8"))
        asmdefs[data["name"]] = data.get("references", [])

    visiting, visited = set(), set()

    def dfs(node: str) -> bool:
        if node in visiting:
            return False
        if node in visited:
            return True
        visiting.add(node)
        for dep in asmdefs.get(node, []):
            if not dfs(dep):
                return False
        visiting.remove(node)
        visited.add(node)
        return True

    assert all(dfs(k) for k in asmdefs), "Circular asmdef reference detected"
    assert "LightWars.Net" not in asmdefs.get("LightWars.UI", []), "UI must not reference Net"
    assert "LightWars.Net" not in asmdefs.get("LightWars.Meta", []), "Meta must not reference Net"
    print(f"[OK] {len(asmdefs)} Unity asmdefs acyclic and isolated")


def check_weapon_catalog() -> None:
    cat = json.loads((ROOT / "infra" / "seed" / "weapon_catalog.json").read_text(encoding="utf-8"))
    ids = {w["weaponId"] for w in cat["weapons"]}
    assert {"pistol", "smg", "rocket"}.issubset(ids), f"Missing starter weapons: {ids}"
    print(f"[OK] Weapon catalog verified ({len(ids)} weapons)")


def main() -> int:
    check_tracked_secrets()
    check_asmdef_dag()
    check_weapon_catalog()
    return 0


if __name__ == "__main__":
    sys.exit(main())
