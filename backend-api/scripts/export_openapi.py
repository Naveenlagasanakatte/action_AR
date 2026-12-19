"""Export FastAPI OpenAPI schema to /docs/openapi.json."""
import json
import pathlib
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))
from app.config import Settings
from app.main import create_app


def main() -> int:
    app = create_app(Settings(app_env="development"), init_infra=False)
    spec = app.openapi()
    out = pathlib.Path(__file__).resolve().parents[2] / "docs" / "openapi.json"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(spec, indent=2) + "\n", encoding="utf-8")
    print(f"Exported OpenAPI spec to {out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
